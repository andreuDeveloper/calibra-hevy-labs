using System.Collections.Concurrent;
using System.Net;
using System.Text.Json.Nodes;
using System.Threading.Channels;
using Calibra.Infrastructure.Data;
using Calibra.Infrastructure.Hevy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Calibra.Infrastructure.Sync;

/// <summary>Copies a user's Hevy workouts into the cache: everything on first sync, then only changes (events).</summary>
public sealed class SyncService(CalibraDbContext db, IHevyApiFactory apis, ILogger<SyncService> log)
{
    public async Task SyncAsync(Guid userId, CancellationToken ct)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null || user.IsDemo || user.AccessToken is null) return;

        var api = apis.For(user);
        var started = DateTimeOffset.UtcNow;
        try
        {
            var changed = 0;
            if (user.SyncCursor is null)
            {
                for (var page = 1; ; page++)
                {
                    var result = await api.GetWorkoutsAsync(page, ct);
                    foreach (var w in result.Items) changed += await UpsertAsync(userId, w, ct);
                    await db.SaveChangesAsync(ct);
                    if (page >= result.PageCount || result.Items.Count == 0) break;
                }
            }
            else
            {
                // Overlap a few minutes so nothing saved during the last sync is missed.
                var since = user.SyncCursor.Value.AddMinutes(-5);
                for (var page = 1; ; page++)
                {
                    var events = await api.GetEventsAsync(since, page, ct);
                    foreach (var w in events.Updated) changed += await UpsertAsync(userId, w, ct);
                    foreach (var id in events.Deleted) changed += await DeleteAsync(userId, id, ct);
                    await db.SaveChangesAsync(ct);
                    if (page >= events.PageCount || events.Updated.Count + events.Deleted.Count == 0) break;
                }
            }

            if (!user.TemplatesLoaded || changed > 0) await SyncTemplatesAsync(user, api, ct);

            user.SyncCursor = started;
            user.LastSyncAt = DateTimeOffset.UtcNow;
            user.LastSyncError = null;
            user.DataVersion++;
            await db.SaveChangesAsync(ct);
            log.LogInformation("Synced user {UserId}: {Changed} workout changes", userId, changed);
        }
        catch (HevyAuthException ex)
        {
            log.LogWarning("Sync for {UserId} stopped: {Message}", userId, ex.Message);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogError(ex, "Sync failed for {UserId}", userId);
            db.ChangeTracker.Clear();
            await db.Users.Where(u => u.Id == userId)
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.LastSyncError, "Sync failed. It will be retried."), ct);
        }
    }

    /// <summary>Refreshes one workout from Hevy (used before writing and by webhooks).</summary>
    public async Task<JsonObject> RefreshWorkoutAsync(AppUser user, string workoutId, CancellationToken ct)
    {
        var w = await apis.For(user).GetWorkoutAsync(workoutId, ct);
        await UpsertAsync(user.Id, w, ct);
        await db.SaveChangesAsync(ct);
        return w;
    }

    public async Task<int> UpsertAsync(Guid userId, JsonObject w, CancellationToken ct)
    {
        var id = HevyJson.Str(w["id"]);
        if (string.IsNullOrEmpty(id)) return 0;
        var updatedAt = HevyJson.Date(w["updated_at"]) ?? HevyJson.Date(w["start_time"]) ?? DateTimeOffset.UtcNow;

        var existing = await db.Workouts.FirstOrDefaultAsync(x => x.UserId == userId && x.WorkoutId == id, ct);
        if (existing is null)
        {
            existing = new CachedWorkout { UserId = userId, WorkoutId = id };
            db.Workouts.Add(existing);
        }
        else if (existing.UpdatedAt == updatedAt && existing.Json.Length > 0)
        {
            return 0;
        }

        existing.Title = HevyJson.Str(w["title"]) ?? "";
        existing.StartTime = HevyJson.Date(w["start_time"]) ?? updatedAt;
        existing.UpdatedAt = updatedAt;
        existing.Json = w.ToJsonString();
        return 1;
    }

    private async Task<int> DeleteAsync(Guid userId, string workoutId, CancellationToken ct)
    {
        var n = await db.Workouts.Where(x => x.UserId == userId && x.WorkoutId == workoutId).ExecuteDeleteAsync(ct);
        await db.Assignments.Where(x => x.UserId == userId && x.WorkoutId == workoutId).ExecuteDeleteAsync(ct);
        return n;
    }

    private async Task SyncTemplatesAsync(AppUser user, IHevyApi api, CancellationToken ct)
    {
        try
        {
            var all = new List<JsonObject>();
            for (var page = 1; ; page++)
            {
                var result = await api.GetTemplatesAsync(page, ct);
                all.AddRange(result.Items);
                if (page >= result.PageCount || result.Items.Count == 0) break;
            }
            if (all.Count == 0) return;

            var existing = await db.Templates.Where(t => t.UserId == user.Id).ToDictionaryAsync(t => t.TemplateId, ct);
            foreach (var t in all)
            {
                var id = HevyJson.Str(t["id"]);
                if (id is null) continue;
                if (!existing.TryGetValue(id, out var row))
                {
                    row = new CachedTemplate { UserId = user.Id, TemplateId = id };
                    db.Templates.Add(row);
                    existing[id] = row;
                }
                row.Title = HevyJson.Str(t["title"]) ?? "";
                row.Equipment = HevyJson.Str(t["equipment"]);
                row.Type = HevyJson.Str(t["type"]);
            }
            user.TemplatesLoaded = true;
        }
        catch (HevyApiException ex) when (ex.Status is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized)
        {
            // Without the read-exercise scope Calibra falls back to the titles inside workouts.
            log.LogInformation("Exercise templates not available for {UserId}: {Status}", user.Id, ex.Status);
            user.TemplatesLoaded = true;
        }
    }
}

/// <summary>Users waiting for a sync. Each user is queued at most once at a time.</summary>
public sealed class SyncQueue
{
    private readonly Channel<Guid> _channel = Channel.CreateUnbounded<Guid>();
    private readonly ConcurrentDictionary<Guid, byte> _pending = new();

    public bool Enqueue(Guid userId)
    {
        if (!_pending.TryAdd(userId, 0)) return false;
        _channel.Writer.TryWrite(userId);
        return true;
    }

    public bool IsPending(Guid userId) => _pending.ContainsKey(userId);

    internal IAsyncEnumerable<Guid> ReadAllAsync(CancellationToken ct) => _channel.Reader.ReadAllAsync(ct);

    internal void Done(Guid userId) => _pending.TryRemove(userId, out _);
}
