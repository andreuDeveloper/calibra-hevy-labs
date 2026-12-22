using Calibra.Core.Analysis;
using Calibra.Core.Model;
using Calibra.Core.Tags;
using Calibra.Infrastructure.Data;
using Calibra.Infrastructure.Hevy;
using Calibra.Infrastructure.Services;
using Calibra.Infrastructure.Sync;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Calibra.Web;

public sealed record CreateProfileRequest(string? Name, string? Brand, string? Model, string? Tag);
public sealed record UpdateProfileRequest(string? Name, string? Brand, string? Model, string? Tag);
public sealed record AssignRequest(IReadOnlyList<WriteItem> Items, Guid? ProfileId);
public sealed record DismissRequest(string Key);
public sealed record AliasRequest(string Alias, string Tag);
public sealed record WriteRequest(IReadOnlyList<WriteItem>? Items, bool All, bool AcknowledgePrivacy);

public static class ApiEndpoints
{
    /// <summary>Common brands to suggest when creating a profile. Users can type any other.</summary>
    public static readonly string[] Brands =
    [
        "Matrix", "Hammer Strength", "Life Fitness", "Technogym", "Cybex", "Precor", "Star Trac", "Nautilus",
        "Panatta", "Gym80", "Eleiko", "Prime Fitness", "Hoist", "BH Fitness", "Atlantis", "Arsenal Strength",
        "Watson", "Rogue", "Keiser", "Body-Solid", "Freemotion", "Impulse", "Johnson", "Pure Kraft", "Nautilus Inspiration",
    ];

    public static void MapApiEndpoints(this WebApplication app)
    {
        app.MapGet("/api/me", async (HttpContext ctx, CalibraDbContext db, SyncQueue queue, IOptions<HevyOptions> opt) =>
        {
            var user = await ctx.CurrentAsync(db);
            if (user is null)
                return Results.Ok(new { authenticated = false, hevyConfigured = opt.Value.IsConfigured });
            var syncing = queue.IsPending(user.Id);
            // While a sync runs, how many workouts are already stored: the first import shows it as progress.
            int? imported = syncing ? await db.Workouts.CountAsync(w => w.UserId == user.Id, ctx.RequestAborted) : null;
            return Results.Ok(new
            {
                authenticated = true,
                hevyConfigured = opt.Value.IsConfigured,
                username = user.Username,
                profilePic = user.ProfilePic,
                isDemo = user.IsDemo,
                connected = user.IsDemo || user.RefreshToken is not null,
                lastSyncAt = user.LastSyncAt,
                syncing,
                importedWorkouts = imported,
                syncError = user.LastSyncError,
            });
        });

        var api = app.MapGroup("/api").RequireAuthorization();

        api.MapPost("/sync", async (HttpContext ctx, CalibraDbContext db, SyncQueue queue) =>
        {
            var user = await ctx.CurrentAsync(db);
            if (user is null) return Results.Unauthorized();
            if (!user.IsDemo) queue.Enqueue(user.Id);
            return Results.Accepted();
        });

        api.MapGet("/overview", async (HttpContext ctx, AnalysisService analysis) =>
        {
            var a = await analysis.GetAsync(ctx.User.UserId()!.Value, ctx.RequestAborted);
            return Results.Ok(analysis.Overview(a));
        });

        api.MapGet("/exercises/{templateId}", async (string templateId, HttpContext ctx, AnalysisService analysis) =>
        {
            var a = await analysis.GetAsync(ctx.User.UserId()!.Value, ctx.RequestAborted);
            var detail = analysis.Detail(a, templateId);
            return detail is null ? Results.NotFound() : Results.Ok(detail);
        });

        api.MapGet("/review", async (HttpContext ctx, AnalysisService analysis) =>
        {
            var a = await analysis.GetAsync(ctx.User.UserId()!.Value, ctx.RequestAborted);
            return Results.Ok(a.Review);
        });

        api.MapPost("/review/dismiss", async (DismissRequest req, HttpContext ctx, CalibraDbContext db) =>
        {
            var userId = ctx.User.UserId()!.Value;
            if (!await db.Dismissed.AnyAsync(d => d.UserId == userId && d.Key == req.Key))
            {
                db.Dismissed.Add(new DismissedSuggestion { UserId = userId, Key = req.Key, DismissedAt = DateTimeOffset.UtcNow });
                await db.SaveChangesAsync();
                await db.BumpVersionAsync(userId);
            }
            return Results.Ok();
        });

        // ---------- Profiles ----------

        api.MapGet("/profiles", async (HttpContext ctx, AnalysisService analysis) =>
        {
            var a = await analysis.GetAsync(ctx.User.UserId()!.Value, ctx.RequestAborted);
            var profiles = a.Profiles.Select(p =>
            {
                a.Factors.TryGetValue(p.Id, out var f);
                return new
                {
                    p.Id, p.Name, p.Brand, p.Model, p.Tag, p.TemplateId,
                    exerciseTitle = a.TitleOf(p.TemplateId),
                    sessionCount = a.Occurrences.Count(o => o.ProfileId == p.Id),
                    factor = f?.Factor,
                    confidence = f?.Confidence ?? Confidence.None,
                };
            });
            return Results.Ok(new { profiles, brands = Brands });
        });

        api.MapPost("/exercises/{templateId}/profiles", async (string templateId, CreateProfileRequest req, HttpContext ctx, CalibraDbContext db) =>
        {
            var userId = ctx.User.UserId()!.Value;
            var name = (req.Name ?? string.Join(' ', new[] { req.Brand, req.Model }.Where(s => !string.IsNullOrWhiteSpace(s)))).Trim();
            var tag = TagParser.Normalize(string.IsNullOrWhiteSpace(req.Tag) ? TagParser.Suggest(req.Brand, req.Model) : req.Tag);
            if (tag.Length == 0) tag = TagParser.Normalize(name);
            if (name.Length == 0 || tag.Length == 0) return Results.BadRequest(new { error = "Give the profile a name or a tag." });
            if (name.Length > 100 || tag.Length > 60) return Results.BadRequest(new { error = "Name or tag too long." });

            var existing = await db.Profiles.FirstOrDefaultAsync(p => p.UserId == userId && p.TemplateId == templateId && p.Tag == tag);
            if (existing is not null) return Results.Ok(existing);
            if (await db.Aliases.AnyAsync(a => a.UserId == userId && a.Alias == tag))
                return Results.BadRequest(new { error = $"#{tag} is already an alias." });

            var profile = new ExerciseProfile
            {
                Id = Guid.NewGuid(), UserId = userId, TemplateId = templateId, Name = name,
                Brand = Clean(req.Brand), Model = Clean(req.Model), Tag = tag, CreatedAt = DateTimeOffset.UtcNow,
            };
            db.Profiles.Add(profile);
            await db.SaveChangesAsync();
            await db.BumpVersionAsync(userId);
            return Results.Ok(profile);
        });

        api.MapPut("/profiles/{id:guid}", async (Guid id, UpdateProfileRequest req, HttpContext ctx, CalibraDbContext db) =>
        {
            var userId = ctx.User.UserId()!.Value;
            var p = await db.Profiles.FirstOrDefaultAsync(x => x.Id == id && x.UserId == userId);
            if (p is null) return Results.NotFound();
            if (!string.IsNullOrWhiteSpace(req.Name)) p.Name = req.Name.Trim();
            p.Brand = Clean(req.Brand) ?? p.Brand;
            p.Model = Clean(req.Model) ?? p.Model;
            if (!string.IsNullOrWhiteSpace(req.Tag))
            {
                var tag = TagParser.Normalize(req.Tag);
                if (tag != p.Tag)
                {
                    if (await db.Profiles.AnyAsync(x => x.UserId == userId && x.TemplateId == p.TemplateId && x.Tag == tag))
                        return Results.BadRequest(new { error = $"#{tag} is already used for this exercise." });
                    // Keep notes already written with the old tag working.
                    if (!await db.Aliases.AnyAsync(a => a.UserId == userId && a.Alias == p.Tag))
                        db.Aliases.Add(new TagAlias { UserId = userId, Alias = p.Tag, Tag = tag });
                    p.Tag = tag;
                }
            }
            await db.SaveChangesAsync();
            await db.BumpVersionAsync(userId);
            return Results.Ok(p);
        });

        api.MapDelete("/profiles/{id:guid}", async (Guid id, HttpContext ctx, CalibraDbContext db) =>
        {
            var userId = ctx.User.UserId()!.Value;
            var p = await db.Profiles.FirstOrDefaultAsync(x => x.Id == id && x.UserId == userId);
            if (p is null) return Results.NotFound();
            await db.Assignments.Where(a => a.UserId == userId && a.ProfileId == id).ExecuteDeleteAsync();
            db.Profiles.Remove(p);
            await db.SaveChangesAsync();
            await db.BumpVersionAsync(userId);
            return Results.Ok();
        });

        // ---------- Assignments ----------

        api.MapPost("/assignments", async (AssignRequest req, HttpContext ctx, CalibraDbContext db, AnalysisService analysis) =>
        {
            var userId = ctx.User.UserId()!.Value;
            var a = await analysis.GetAsync(userId, ctx.RequestAborted);
            string? targetTag = null;
            if (req.ProfileId is { } pid)
            {
                var profile = a.Profiles.FirstOrDefault(p => p.Id == pid);
                if (profile is null) return Results.NotFound();
                targetTag = profile.Tag;
            }

            var keys = req.Items.Select(i => (i.WorkoutId, i.ExerciseIndex)).ToHashSet();
            var workoutIds = keys.Select(k => k.WorkoutId).Distinct().ToList();
            var existing = (await db.Assignments.Where(x => x.UserId == userId && workoutIds.Contains(x.WorkoutId)).ToListAsync())
                .Where(x => keys.Contains((x.WorkoutId, x.ExerciseIndex)))
                .ToDictionary(x => (x.WorkoutId, x.ExerciseIndex));

            var changed = new List<WriteItem>();
            foreach (var item in req.Items.Distinct())
            {
                if (!a.ByKey.TryGetValue(new OccurrenceKey(item.WorkoutId, item.ExerciseIndex), out var occ)) continue;
                if (req.ProfileId is not null && a.Profiles.First(p => p.Id == req.ProfileId).TemplateId != occ.TemplateId) continue;

                if (!existing.TryGetValue((item.WorkoutId, item.ExerciseIndex), out var row))
                {
                    row = new Assignment { UserId = userId, WorkoutId = item.WorkoutId, ExerciseIndex = item.ExerciseIndex };
                    db.Assignments.Add(row);
                }
                row.ProfileId = req.ProfileId;
                row.Source = AssignmentSource.Manual;
                row.CreatedAt = DateTimeOffset.UtcNow;
                // A note tag normally wins; an explicit reassignment wins until the new tag is written to Hevy.
                row.OverridesTag = occ.NoteTag is not null && occ.NoteTag != targetTag;
                if (occ.NoteTag != targetTag) changed.Add(item);
            }
            await db.SaveChangesAsync();
            await db.BumpVersionAsync(userId);
            // These items need their note updated in Hevy; the client offers to write them.
            return Results.Ok(new { needsWrite = changed });
        });

        // ---------- Aliases ----------

        api.MapGet("/aliases", async (HttpContext ctx, CalibraDbContext db) =>
        {
            var userId = ctx.User.UserId()!.Value;
            return Results.Ok(await db.Aliases.Where(a => a.UserId == userId).OrderBy(a => a.Alias).Select(a => new { a.Alias, a.Tag }).ToListAsync());
        });

        api.MapPost("/aliases", async (AliasRequest req, HttpContext ctx, CalibraDbContext db) =>
        {
            var userId = ctx.User.UserId()!.Value;
            var alias = TagParser.Normalize(req.Alias);
            var tag = TagParser.Normalize(req.Tag);
            if (alias.Length == 0 || tag.Length == 0 || alias == tag) return Results.BadRequest(new { error = "Invalid alias." });
            if (await db.Profiles.AnyAsync(p => p.UserId == userId && p.Tag == alias))
                return Results.BadRequest(new { error = $"#{alias} is already a profile tag." });
            var row = await db.Aliases.FirstOrDefaultAsync(a => a.UserId == userId && a.Alias == alias);
            if (row is null) db.Aliases.Add(new TagAlias { UserId = userId, Alias = alias, Tag = tag });
            else row.Tag = tag;
            await db.SaveChangesAsync();
            await db.BumpVersionAsync(userId);
            return Results.Ok(new { alias, tag });
        });

        api.MapDelete("/aliases/{alias}", async (string alias, HttpContext ctx, CalibraDbContext db) =>
        {
            var userId = ctx.User.UserId()!.Value;
            await db.Aliases.Where(a => a.UserId == userId && a.Alias == alias).ExecuteDeleteAsync();
            await db.BumpVersionAsync(userId);
            return Results.Ok();
        });

        // ---------- Converter ----------

        api.MapGet("/convert", async (string templateId, Guid? from, Guid? to, double weight, HttpContext ctx, AnalysisService analysis) =>
        {
            var a = await analysis.GetAsync(ctx.User.UserId()!.Value, ctx.RequestAborted);
            FactorResult? Factor(Guid? id) => id is { } g ? a.Factors.GetValueOrDefault(g) : null;
            var f = Factor(from);
            var t = Factor(to);
            if ((from is not null && f?.Factor is null) || (to is not null && t?.Factor is null))
                return Results.Ok(new { weight = (double?)null, reason = "Not enough data yet to compare these machines." });

            var result = FactorCalculator.Convert(weight, f?.Factor, t?.Factor);
            var confidence = new[] { from is null ? Confidence.Solid : f!.Confidence, to is null ? Confidence.Solid : t!.Confidence }.Min();
            return Results.Ok(new { weight = (double?)Strength.RoundTo(result, 0.5), exact = Math.Round(result, 2), confidence, reason = (string?)null });
        });

        // ---------- Writing tags to Hevy ----------

        api.MapPost("/writes/preview", async (WriteRequest req, HttpContext ctx, CalibraDbContext db, TagWriteService writer) =>
        {
            var user = await ctx.CurrentAsync(db);
            if (user is null) return Results.Unauthorized();
            var items = req.All ? await writer.PendingAsync(user.Id, ctx.RequestAborted) : req.Items ?? [];
            return Results.Ok(await writer.PreviewAsync(user, items, ctx.RequestAborted));
        });

        api.MapPost("/writes/apply", async (WriteRequest req, HttpContext ctx, CalibraDbContext db, TagWriteService writer) =>
        {
            var user = await ctx.CurrentAsync(db);
            if (user is null) return Results.Unauthorized();
            if (req.Items is null || req.Items.Count == 0) return Results.BadRequest(new { error = "Nothing to write." });
            if (req.Items.Count > 200) return Results.BadRequest(new { error = "Write at most 200 exercises at a time." });
            var results = await writer.ApplyAsync(user, req.Items, req.AcknowledgePrivacy, ctx.RequestAborted);
            return Results.Ok(results);
        });

        api.MapGet("/writes", async (HttpContext ctx, TagWriteService writer) =>
            Results.Ok(await writer.HistoryAsync(ctx.User.UserId()!.Value, ctx.RequestAborted)));

        api.MapPost("/writes/{id:guid}/undo", async (Guid id, HttpContext ctx, CalibraDbContext db, TagWriteService writer) =>
        {
            var user = await ctx.CurrentAsync(db);
            if (user is null) return Results.Unauthorized();
            try { return Results.Ok(await writer.UndoAsync(user, id, ctx.RequestAborted)); }
            catch (KeyNotFoundException) { return Results.NotFound(); }
            catch (Exception ex) when (ex is HevyApiException or HevyAuthException or HttpRequestException)
            {
                return Results.Ok(new WriteResultItem("", 0, "error", ex.Message));
            }
        });
    }

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
