using System.Text.Json.Nodes;
using Calibra.Core.Analysis;
using Calibra.Core.Model;
using Calibra.Core.Profiles;
using Calibra.Core.Tags;
using Calibra.Infrastructure.Data;
using Calibra.Infrastructure.Hevy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Calibra.Infrastructure.Services;

/// <summary>One exercise occurrence with everything Calibra worked out about it.</summary>
public sealed record Occurrence(
    OccurrenceKey Key,
    string WorkoutTitle,
    DateTimeOffset Date,
    string TemplateId,
    string ExerciseTitle,
    IReadOnlyList<string> Notes,
    SessionPoint? Point,
    Guid? ProfileId,
    AssignmentSource Source,
    IReadOnlyList<string> UnknownTags,
    string? NoteTag,
    bool PendingWrite);

/// <summary>Everything computed for one user at one data version.</summary>
public sealed class UserAnalysis
{
    public required IReadOnlyList<Occurrence> Occurrences { get; init; }
    public required IReadOnlyDictionary<OccurrenceKey, Occurrence> ByKey { get; init; }
    public required IReadOnlyList<ExerciseProfile> Profiles { get; init; }
    public required IReadOnlyDictionary<string, CachedTemplate> Templates { get; init; }
    public required IReadOnlyDictionary<Guid, FactorResult> Factors { get; init; }
    public required IReadOnlyDictionary<OccurrenceKey, UncertainSession> Uncertain { get; init; }
    public required ReviewDto Review { get; init; }
    public required IReadOnlySet<string> KnownTags { get; init; }
    public required int WorkoutCount { get; init; }

    public string TitleOf(string templateId) =>
        Templates.TryGetValue(templateId, out var t) && t.Title.Length > 0
            ? t.Title
            : Occurrences.FirstOrDefault(o => o.TemplateId == templateId)?.ExerciseTitle ?? templateId;

    public string? EquipmentOf(string templateId) => Templates.TryGetValue(templateId, out var t) ? t.Equipment : null;

    /// <summary>
    /// Exercises whose Hevy equipment is "machine" (Hevy files cable exercises there too).
    /// Only when Hevy gave no exercise data at all (no read-exercise scope) does the title decide.
    /// </summary>
    public bool IsMachine(string templateId)
    {
        if (Templates.Count > 0) return EquipmentOf(templateId) == "machine";
        var title = TitleOf(templateId);
        return title.Contains("(Machine)", StringComparison.OrdinalIgnoreCase)
               || title.Contains("(Cable)", StringComparison.OrdinalIgnoreCase);
    }

    public string? TagOf(Guid? profileId) => profileId is null ? null : Profiles.FirstOrDefault(p => p.Id == profileId)?.Tag;
}

public sealed class AnalysisService(CalibraDbContext db, IMemoryCache cache)
{
    public async Task<UserAnalysis> GetAsync(Guid userId, CancellationToken ct)
    {
        var version = await db.Users.Where(u => u.Id == userId).Select(u => u.DataVersion).FirstAsync(ct);
        var key = $"analysis:{userId}:{version}";
        if (cache.TryGetValue(key, out UserAnalysis? cached) && cached is not null) return cached;

        var analysis = await BuildAsync(userId, ct);
        cache.Set(key, analysis, new MemoryCacheEntryOptions { SlidingExpiration = TimeSpan.FromMinutes(20), Size = 1 });
        return analysis;
    }

    private async Task<UserAnalysis> BuildAsync(Guid userId, CancellationToken ct)
    {
        var rows = await db.Workouts.AsNoTracking().Where(w => w.UserId == userId).ToListAsync(ct);
        var templates = await db.Templates.AsNoTracking().Where(t => t.UserId == userId).ToDictionaryAsync(t => t.TemplateId, ct);
        var profiles = await db.Profiles.AsNoTracking().Where(p => p.UserId == userId).OrderBy(p => p.CreatedAt).ToListAsync(ct);
        var aliases = await db.Aliases.AsNoTracking().Where(a => a.UserId == userId).ToDictionaryAsync(a => a.Alias, a => a.Tag, ct);
        var assignments = await db.Assignments.AsNoTracking().Where(a => a.UserId == userId).ToListAsync(ct);
        var dismissed = (await db.Dismissed.AsNoTracking().Where(d => d.UserId == userId).Select(d => d.Key).ToListAsync(ct)).ToHashSet();

        var resolver = new ProfileResolver(
            profiles.Select(p => new ProfileInfo(p.Id, p.TemplateId, p.Tag, p.Name)),
            aliases,
            assignments.ToDictionary(
                a => new OccurrenceKey(a.WorkoutId, a.ExerciseIndex),
                a => new StoredAssignment(a.ProfileId, a.Source, a.OverridesTag)));
        var profileTag = profiles.ToDictionary(p => p.Id, p => p.Tag);

        var occurrences = new List<Occurrence>();
        foreach (var row in rows)
        {
            WorkoutData workout;
            try { workout = HevyJson.ToWorkout(JsonNode.Parse(row.Json)!.AsObject()); }
            catch { continue; }

            foreach (var e in workout.Exercises)
            {
                if (string.IsNullOrEmpty(e.TemplateId)) continue;
                var key = new OccurrenceKey(workout.Id, e.Index);
                var point = Strength.BestSet(key, workout.StartTime, e.Sets);
                var res = resolver.Resolve(key, e.TemplateId, e.Notes);
                var noteTag = resolver.NoteTag(e.TemplateId, e.Notes);
                var pending = res.Source is AssignmentSource.Manual or AssignmentSource.Detected
                              && (res.ProfileId is { } pid ? noteTag != profileTag.GetValueOrDefault(pid) : noteTag is not null);
                occurrences.Add(new Occurrence(key, workout.Title, workout.StartTime, e.TemplateId, e.Title, e.Notes,
                    point, res.ProfileId, res.Source, res.UnknownTags, noteTag, pending));
            }
        }
        occurrences.Sort((a, b) => a.Date.CompareTo(b.Date));

        var analysisStub = new UserAnalysis
        {
            Occurrences = occurrences,
            ByKey = occurrences.ToDictionary(o => o.Key),
            Profiles = profiles,
            Templates = templates,
            Factors = new Dictionary<Guid, FactorResult>(),
            Uncertain = new Dictionary<OccurrenceKey, UncertainSession>(),
            Review = new ReviewDto([], [], [], [], []),
            KnownTags = resolver.KnownTags,
            WorkoutCount = rows.Count,
        };

        // Factors and uncertain sessions, per exercise.
        var factors = new Dictionary<Guid, FactorResult>();
        var uncertain = new Dictionary<OccurrenceKey, UncertainSession>();
        foreach (var group in occurrences.Where(o => o.Point is not null).GroupBy(o => o.TemplateId))
        {
            var basePoints = group.Where(o => o.ProfileId is null).Select(o => o.Point!).ToList();
            var templateFactors = new Dictionary<Guid, double>();
            foreach (var p in profiles.Where(p => p.TemplateId == group.Key))
            {
                var pts = group.Where(o => o.ProfileId == p.Id).Select(o => o.Point!).ToList();
                var f = FactorCalculator.Compute(pts, basePoints);
                factors[p.Id] = f;
                if (f.Factor is { } fv) templateFactors[p.Id] = fv;
            }
            foreach (var u in Uncertainty.Find(group.Select(o => (o.Point!, o.ProfileId)).ToList(), templateFactors))
                uncertain[u.Key] = u;
        }

        // Detection on sessions nobody has assigned yet, machine exercises only.
        var series = occurrences
            .Where(o => o.Point is not null && o.Source == AssignmentSource.Base && analysisStub.IsMachine(o.TemplateId))
            .GroupBy(o => o.TemplateId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<SessionPoint>)g.Select(o => o.Point!).ToList());
        var detection = ChangeDetector.Detect(series);

        var byKey = analysisStub.ByKey;
        OccRef Ref(OccurrenceKey k) => new(k.WorkoutId, k.ExerciseIndex, byKey[k].Date);
        StepDto Step(StepChange s) => new(
            $"step:{s.TemplateId}:{s.After[0].WorkoutId}", s.TemplateId, analysisStub.TitleOf(s.TemplateId),
            s.LastBefore, s.FirstAfter, s.LevelBefore, s.LevelAfter, Math.Round(s.Ratio, 3),
            s.Before.Select(Ref).ToList(), s.After.Select(Ref).ToList());

        var gymChanges = detection.GymChanges
            .Select(g => new GymChangeDto($"gym:{g.Date:yyyy-MM-dd}", g.Date, g.Changes.Select(Step).ToList()))
            .Where(g => !dismissed.Contains(g.Key))
            .ToList();
        var inGym = gymChanges.SelectMany(g => g.Steps).Select(s => s.Key).ToHashSet();
        var steps = detection.Steps.Select(Step).Where(s => !inGym.Contains(s.Key) && !dismissed.Contains(s.Key)).ToList();
        var alternations = detection.Alternations
            .Select(a => new AlternationDto($"alt:{a.TemplateId}", a.TemplateId, analysisStub.TitleOf(a.TemplateId),
                a.LowLevel, a.HighLevel, a.Low.Select(Ref).ToList(), a.High.Select(Ref).ToList()))
            .Where(a => !dismissed.Contains(a.Key))
            .ToList();

        var allProfileTags = profiles.Select(p => p.Tag).Distinct().ToList();
        var unknownTags = occurrences
            .Where(o => analysisStub.IsMachine(o.TemplateId) || profiles.Any(p => p.TemplateId == o.TemplateId))
            .SelectMany(o => o.UnknownTags.Select(t => (o, t)))
            .GroupBy(x => (x.o.TemplateId, x.t))
            .Select(g =>
            {
                var (templateId, tag) = g.Key;
                var sameTag = profiles.FirstOrDefault(p => p.Tag == tag && p.TemplateId != templateId);
                var ownTags = profiles.Where(p => p.TemplateId == templateId).Select(p => p.Tag).ToList();
                var closest = TagParser.ClosestMatch(tag, ownTags.Count > 0 ? ownTags : allProfileTags);
                return new UnknownTagDto($"tag:{templateId}:{tag}", templateId, analysisStub.TitleOf(templateId), tag,
                    g.Select(x => Ref(x.o.Key)).ToList(), sameTag?.Name, closest == tag ? null : closest);
            })
            .Where(u => !dismissed.Contains(u.Key))
            .OrderByDescending(u => u.Occurrences.Count)
            .ToList();
        // A rare tag close to a more frequent unknown tag of the same exercise is probably a typo of it (#matrx → #matrix).
        unknownTags = unknownTags.Select(u =>
        {
            if (u.ClosestTag is not null) return u;
            var more = unknownTags.Where(o => o.TemplateId == u.TemplateId && o.Tag != u.Tag && o.Occurrences.Count > u.Occurrences.Count)
                .Select(o => o.Tag);
            return u with { ClosestTag = TagParser.ClosestMatch(u.Tag, more) };
        }).ToList();

        var uncertainDtos = uncertain.Values
            .Select(u =>
            {
                var o = byKey[u.Key];
                return new UncertainDto($"unc:{u.Key}", o.TemplateId, analysisStub.TitleOf(o.TemplateId), u.Key.WorkoutId,
                    u.Key.ExerciseIndex, o.Date, u.E1Rm, u.Expected, o.ProfileId, NameOf(profiles, o.ProfileId),
                    u.SuggestedProfileId, u.SuggestedProfileId is null && o.ProfileId is not null ? "Base" :
                    u.SuggestedProfileId is null ? null : NameOf(profiles, u.SuggestedProfileId));
            })
            .Where(u => analysisStub.IsMachine(u.TemplateId) || profiles.Any(p => p.TemplateId == u.TemplateId))
            .Where(u => !dismissed.Contains(u.Key))
            // Sessions inside a detected change are covered by that suggestion.
            .Where(u => !steps.Concat(gymChanges.SelectMany(g => g.Steps)).Any(s => s.TemplateId == u.TemplateId && s.Before.Concat(s.After).Any(r => r.WorkoutId == u.WorkoutId)))
            .Where(u => !alternations.Any(a => a.TemplateId == u.TemplateId))
            .OrderByDescending(u => u.Date)
            .ToList();

        return new UserAnalysis
        {
            Occurrences = occurrences,
            ByKey = byKey,
            Profiles = profiles,
            Templates = templates,
            Factors = factors,
            Uncertain = uncertain,
            Review = new ReviewDto(gymChanges, steps, alternations, unknownTags, uncertainDtos),
            KnownTags = resolver.KnownTags,
            WorkoutCount = rows.Count,
        };
    }

    private static string NameOf(IReadOnlyList<ExerciseProfile> profiles, Guid? id) =>
        id is null ? "Base" : profiles.FirstOrDefault(p => p.Id == id)?.Name ?? "?";

    // ---------- Views ----------

    public OverviewDto Overview(UserAnalysis a)
    {
        var reviewByTemplate = ReviewCountByTemplate(a.Review);
        var exercises = a.Occurrences
            .Where(o => o.Point is not null)
            .GroupBy(o => o.TemplateId)
            .Where(g => a.IsMachine(g.Key) || a.Profiles.Any(p => p.TemplateId == g.Key))
            .Select(g => new ExerciseSummary(
                g.Key, a.TitleOf(g.Key), a.EquipmentOf(g.Key), a.IsMachine(g.Key), g.Count(), g.Max(o => o.Date),
                ProfileSummaries(a, g.Key), g.Count(o => o.PendingWrite),
                reviewByTemplate.GetValueOrDefault(g.Key)))
            .OrderByDescending(e => e.IsMachine)
            .ThenByDescending(e => e.Profiles.Count)
            .ThenByDescending(e => e.ReviewItems)
            .ThenByDescending(e => e.SessionCount)
            .ToList();

        return new OverviewDto(
            exercises,
            a.WorkoutCount,
            a.Occurrences.Count > 0 ? a.Occurrences[0].Date : null,
            a.Occurrences.Count > 0 ? a.Occurrences[^1].Date : null,
            a.Review.Count,
            a.Occurrences.Count(o => o.PendingWrite));
    }

    public ExerciseDetail? Detail(UserAnalysis a, string templateId)
    {
        var occ = a.Occurrences.Where(o => o.TemplateId == templateId).ToList();
        if (occ.Count == 0) return null;

        var sessions = occ
            .OrderByDescending(o => o.Date)
            .Select(o =>
            {
                a.Uncertain.TryGetValue(o.Key, out var u);
                double? baseEq = null;
                if (o.Point is not null)
                {
                    if (o.ProfileId is null) baseEq = o.Point.E1Rm;
                    else if (a.Factors.TryGetValue(o.ProfileId.Value, out var f) && f.Factor is { } fv && fv > 0)
                        baseEq = Math.Round(o.Point.E1Rm / fv, 2);
                }
                return new SessionDto(o.Key.WorkoutId, o.Key.ExerciseIndex, o.WorkoutTitle, o.Date,
                    o.Point?.TopWeightKg, o.Point?.TopReps, o.Point?.E1Rm, baseEq, o.ProfileId, o.Source, o.Notes,
                    u is not null, u?.Expected, u?.SuggestedProfileId, o.PendingWrite);
            })
            .ToList();

        return new ExerciseDetail(templateId, a.TitleOf(templateId), a.EquipmentOf(templateId), a.IsMachine(templateId),
            ProfileSummaries(a, templateId), sessions);
    }

    public IReadOnlyList<ProfileSummary> ProfileSummaries(UserAnalysis a, string templateId)
    {
        var occ = a.Occurrences.Where(o => o.TemplateId == templateId && o.Point is not null).ToList();
        var list = new List<ProfileSummary> { Summary(null, "Base", "", null, null, occ.Where(o => o.ProfileId is null).ToList(), null) };
        foreach (var p in a.Profiles.Where(p => p.TemplateId == templateId))
        {
            a.Factors.TryGetValue(p.Id, out var f);
            list.Add(Summary(p.Id, p.Name, p.Tag, p.Brand, p.Model, occ.Where(o => o.ProfileId == p.Id).ToList(), f));
        }
        return list;
    }

    private static ProfileSummary Summary(Guid? id, string name, string tag, string? brand, string? model,
        List<Occurrence> occ, FactorResult? factor)
    {
        var bestE1 = occ.MaxBy(o => o.Point!.E1Rm);
        var heaviest = occ.OrderByDescending(o => o.Point!.TopWeightKg).ThenByDescending(o => o.Point!.TopReps).FirstOrDefault();
        var last = occ.MaxBy(o => o.Date);
        return new ProfileSummary(id, name, tag, brand, model, occ.Count,
            id is null ? 1.0 : factor?.Factor,
            id is null ? Confidence.Solid : factor?.Confidence ?? Confidence.None,
            factor?.Method ?? FactorMethod.None,
            factor?.SampleSize ?? 0,
            bestE1?.Point!.E1Rm, heaviest?.Point!.TopWeightKg, heaviest?.Point!.TopReps, heaviest?.Date,
            last?.Point!.TopWeightKg, last?.Point!.TopReps, last?.Date);
    }

    private static Dictionary<string, int> ReviewCountByTemplate(ReviewDto r)
    {
        var d = new Dictionary<string, int>();
        void Add(string t) => d[t] = d.GetValueOrDefault(t) + 1;
        foreach (var g in r.GymChanges) foreach (var s in g.Steps) Add(s.TemplateId);
        foreach (var s in r.Steps) Add(s.TemplateId);
        foreach (var x in r.Alternations) Add(x.TemplateId);
        foreach (var x in r.UnknownTags) Add(x.TemplateId);
        foreach (var x in r.Uncertain) Add(x.TemplateId);
        return d;
    }
}
