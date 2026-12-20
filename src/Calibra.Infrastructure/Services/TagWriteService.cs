using System.Text.Json;
using System.Text.Json.Nodes;
using Calibra.Core.Tags;
using Calibra.Infrastructure.Data;
using Calibra.Infrastructure.Hevy;
using Calibra.Infrastructure.Sync;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Calibra.Infrastructure.Services;

/// <summary>
/// Writes confirmed machine tags into Hevy exercise notes, following the safe write rules (README §11.1):
/// only after confirmation, fresh read right before writing, only the notes change, idempotent,
/// logged before writing so it can be undone.
/// </summary>
public sealed class TagWriteService(
    CalibraDbContext db,
    AnalysisService analysis,
    IHevyApiFactory apis,
    SyncService sync,
    ILogger<TagWriteService> log)
{
    public const string SkipMedia = "This workout has photos or videos. Hevy's update endpoint has no field for them, so Calibra does not touch it.";
    public const string SkipChanged = "The workout changed in Hevy since the last sync. Sync and try again.";

    public async Task<IReadOnlyList<WriteItem>> PendingAsync(Guid userId, CancellationToken ct)
    {
        var a = await analysis.GetAsync(userId, ct);
        return a.Occurrences.Where(o => o.PendingWrite).Select(o => new WriteItem(o.Key.WorkoutId, o.Key.ExerciseIndex)).ToList();
    }

    /// <summary>What would change, computed from the cached copy (nothing is sent to Hevy).</summary>
    public async Task<WritePreview> PreviewAsync(AppUser user, IReadOnlyList<WriteItem> items, CancellationToken ct)
    {
        var a = await analysis.GetAsync(user.Id, ct);
        var workoutIds = items.Select(i => i.WorkoutId).Distinct().ToList();
        var cached = await db.Workouts.AsNoTracking()
            .Where(w => w.UserId == user.Id && workoutIds.Contains(w.WorkoutId))
            .ToDictionaryAsync(w => w.WorkoutId, w => JsonNode.Parse(w.Json)!.AsObject(), ct);

        var result = new List<WritePreviewItem>();
        var privacyUnknown = false;
        foreach (var item in items.Distinct())
        {
            if (!a.ByKey.TryGetValue(new(item.WorkoutId, item.ExerciseIndex), out var occ)) continue;
            if (!cached.TryGetValue(item.WorkoutId, out var w)) continue;

            var target = a.TagOf(occ.ProfileId);
            var edit = NoteTagEditor.Apply(occ.Notes, target, a.KnownTags);
            string? skip = null;
            if (!edit.Changed) skip = "Already up to date.";
            else if (HevyJson.HasMedia(w)) skip = SkipMedia;
            else if (HevyJson.PrivacyUnknown(w)) privacyUnknown = true;

            result.Add(new WritePreviewItem(item.WorkoutId, item.ExerciseIndex, occ.Date, occ.ExerciseTitle, target,
                occ.Notes, edit.Notes, skip));
        }
        return new WritePreview(result.OrderByDescending(r => r.Date).ToList(), privacyUnknown, user.IsDemo);
    }

    public async Task<IReadOnlyList<WriteResultItem>> ApplyAsync(
        AppUser user, IReadOnlyList<WriteItem> items, bool acknowledgePrivacy, CancellationToken ct)
    {
        var a = await analysis.GetAsync(user.Id, ct);
        var api = apis.For(user);
        var results = new List<WriteResultItem>();

        foreach (var group in items.Distinct().GroupBy(i => i.WorkoutId))
        {
            var workoutId = group.Key;
            var wanted = group.Select(i => a.ByKey.GetValueOrDefault(new(i.WorkoutId, i.ExerciseIndex))).ToList();
            if (wanted.Any(o => o is null))
            {
                results.AddRange(group.Select(i => new WriteResultItem(i.WorkoutId, i.ExerciseIndex, "skipped", "Unknown exercise.")));
                continue;
            }

            try
            {
                // Rule 2: fresh read right before writing.
                var fresh = await api.GetWorkoutAsync(workoutId, ct);
                if (HevyJson.HasMedia(fresh))
                {
                    results.AddRange(group.Select(i => new WriteResultItem(workoutId, i.ExerciseIndex, "skipped", SkipMedia)));
                    continue;
                }
                if (HevyJson.PrivacyUnknown(fresh) && !acknowledgePrivacy)
                {
                    results.AddRange(group.Select(i => new WriteResultItem(workoutId, i.ExerciseIndex, "skipped",
                        "Confirm the privacy notice to write this workout.")));
                    continue;
                }

                var changes = new Dictionary<int, IReadOnlyList<string>>();
                var logs = new List<NoteWrite>();
                foreach (var occ in wanted!)
                {
                    var exercise = HevyJson.ExerciseAt(fresh, occ!.Key.ExerciseIndex);
                    if (exercise is null || HevyJson.Str(exercise["exercise_template_id"]) != occ.TemplateId)
                    {
                        results.Add(new WriteResultItem(workoutId, occ.Key.ExerciseIndex, "skipped", SkipChanged));
                        continue;
                    }

                    var current = HevyJson.NotesOf(exercise);
                    var edit = NoteTagEditor.Apply(current, a.TagOf(occ.ProfileId), a.KnownTags);
                    if (!edit.Changed)
                    {
                        results.Add(new WriteResultItem(workoutId, occ.Key.ExerciseIndex, "unchanged", "Already up to date."));
                        continue;
                    }
                    changes[occ.Key.ExerciseIndex] = edit.Notes;
                    logs.Add(new NoteWrite
                    {
                        Id = Guid.NewGuid(),
                        UserId = user.Id,
                        WorkoutId = workoutId,
                        ExerciseIndex = occ.Key.ExerciseIndex,
                        ExerciseTitle = occ.ExerciseTitle,
                        WorkoutDate = occ.Date,
                        OriginalNotes = JsonSerializer.Serialize(current),
                        NewNotes = JsonSerializer.Serialize(edit.Notes),
                        WrittenAt = DateTimeOffset.UtcNow,
                    });
                }
                if (changes.Count == 0) continue;

                // Rule 5: log before writing.
                db.NoteWrites.AddRange(logs);
                await db.SaveChangesAsync(ct);

                var body = HevyJson.BuildPutBody(fresh, changes);
                JsonObject saved;
                try
                {
                    saved = await api.PutWorkoutAsync(workoutId, body, ct);
                }
                catch
                {
                    db.NoteWrites.RemoveRange(logs);
                    await db.SaveChangesAsync(CancellationToken.None);
                    throw;
                }

                var warning = CheckRoundTrip(fresh, saved, changes);
                if (warning is not null) log.LogWarning("Round trip check for workout {WorkoutId}: {Warning}", workoutId, warning);

                await sync.UpsertAsync(user.Id, saved, ct);
                // The tag is now in Hevy, so the note decides; the manual override is no longer needed.
                var indexes = changes.Keys.ToList();
                await db.Assignments
                    .Where(x => x.UserId == user.Id && x.WorkoutId == workoutId && indexes.Contains(x.ExerciseIndex))
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.OverridesTag, false), ct);
                user.DataVersion++;
                await db.SaveChangesAsync(ct);

                results.AddRange(changes.Keys.Select(i => new WriteResultItem(workoutId, i, "written", warning)));
            }
            catch (HevyAuthException ex)
            {
                results.AddRange(group.Select(i => new WriteResultItem(workoutId, i.ExerciseIndex, "error", ex.Message)));
                break;
            }
            catch (Exception ex) when (ex is HevyApiException or HttpRequestException)
            {
                log.LogWarning(ex, "Writing tags to workout {WorkoutId} failed", workoutId);
                results.AddRange(group.Select(i => new WriteResultItem(workoutId, i.ExerciseIndex, "error", ex.Message)));
            }
        }
        return results;
    }

    public async Task<WriteResultItem> UndoAsync(AppUser user, Guid noteWriteId, CancellationToken ct)
    {
        var entry = await db.NoteWrites.FirstOrDefaultAsync(n => n.Id == noteWriteId && n.UserId == user.Id, ct)
                    ?? throw new KeyNotFoundException();
        if (entry.RevertedAt is not null)
            return new WriteResultItem(entry.WorkoutId, entry.ExerciseIndex, "unchanged", "Already undone.");

        var api = apis.For(user);
        var fresh = await api.GetWorkoutAsync(entry.WorkoutId, ct);
        var exercise = HevyJson.ExerciseAt(fresh, entry.ExerciseIndex);
        var expected = JsonSerializer.Deserialize<List<string>>(entry.NewNotes) ?? [];
        if (exercise is null || !HevyJson.NotesOf(exercise).SequenceEqual(expected))
            return new WriteResultItem(entry.WorkoutId, entry.ExerciseIndex, "skipped",
                "The note was edited in Hevy after Calibra wrote it, so Calibra will not overwrite it.");
        if (HevyJson.HasMedia(fresh))
            return new WriteResultItem(entry.WorkoutId, entry.ExerciseIndex, "skipped", SkipMedia);

        var original = JsonSerializer.Deserialize<List<string>>(entry.OriginalNotes) ?? [];
        var saved = await api.PutWorkoutAsync(entry.WorkoutId, HevyJson.BuildPutBody(fresh, entry.ExerciseIndex, original), ct);
        await sync.UpsertAsync(user.Id, saved, ct);
        entry.RevertedAt = DateTimeOffset.UtcNow;
        user.DataVersion++;
        await db.SaveChangesAsync(ct);
        return new WriteResultItem(entry.WorkoutId, entry.ExerciseIndex, "written", null);
    }

    public async Task<IReadOnlyList<NoteWriteDto>> HistoryAsync(Guid userId, CancellationToken ct)
    {
        var rows = await db.NoteWrites.AsNoTracking().Where(n => n.UserId == userId).ToListAsync(ct);
        return rows.OrderByDescending(n => n.WrittenAt).Take(200).Select(n => new NoteWriteDto(
            n.Id, n.WorkoutId, n.ExerciseIndex, n.ExerciseTitle, n.WorkoutDate,
            JsonSerializer.Deserialize<List<string>>(n.OriginalNotes) ?? [],
            JsonSerializer.Deserialize<List<string>>(n.NewNotes) ?? [],
            n.WrittenAt, n.RevertedAt)).ToList();
    }

    /// <summary>Rule 6 at runtime: everything but the notes we changed must come back identical.</summary>
    private static string? CheckRoundTrip(JsonObject before, JsonObject after, IReadOnlyDictionary<int, IReadOnlyList<string>> changes)
    {
        var b = HevyJson.ToWorkout(before);
        var a = HevyJson.ToWorkout(after);
        if (a.Exercises.Count != b.Exercises.Count) return "Exercise count changed.";
        foreach (var (eb, ea) in b.Exercises.OrderBy(e => e.Index).Zip(a.Exercises.OrderBy(e => e.Index)))
        {
            if (eb.TemplateId != ea.TemplateId || eb.Sets.Count != ea.Sets.Count) return "Exercises or sets differ.";
            if (!eb.Sets.SequenceEqual(ea.Sets)) return "Set values differ.";
            var expectedNotes = changes.TryGetValue(eb.Index, out var n) ? n : eb.Notes;
            if (!ea.Notes.SequenceEqual(expectedNotes)) return "Notes differ from what was sent.";
        }
        return null;
    }
}
