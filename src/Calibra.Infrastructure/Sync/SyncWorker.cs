using Calibra.Infrastructure.Data;
using Calibra.Infrastructure.Hevy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Calibra.Infrastructure.Sync;

/// <summary>
/// Runs queued syncs one at a time (to respect Hevy's shared IP rate limit), schedules a periodic sync
/// of every connected user, and removes demo accounts after a day.
/// </summary>
public sealed class SyncWorker(
    SyncQueue queue, IServiceScopeFactory scopes, IOptions<HevyOptions> options, ILogger<SyncWorker> log) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        Task.WhenAll(ConsumeAsync(stoppingToken), ScheduleAsync(stoppingToken));

    private async Task ConsumeAsync(CancellationToken ct)
    {
        await foreach (var userId in queue.ReadAllAsync(ct))
        {
            try
            {
                using var scope = scopes.CreateScope();
                await scope.ServiceProvider.GetRequiredService<SyncService>().SyncAsync(userId, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log.LogError(ex, "Unexpected sync error for {UserId}", userId);
            }
            finally
            {
                queue.Done(userId);
            }
        }
    }

    private async Task ScheduleAsync(CancellationToken ct)
    {
        // Random offset so this server does not hit Hevy at the same minute as everyone else.
        await Task.Delay(TimeSpan.FromSeconds(Random.Shared.Next(30, 120)), ct);
        while (!ct.IsCancellationRequested)
        {
            try
            {
                using var scope = scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<CalibraDbContext>();

                var connected = await db.Users.Where(u => !u.IsDemo && u.RefreshToken != null).Select(u => u.Id).ToListAsync(ct);
                foreach (var id in connected) queue.Enqueue(id);

                var cutoff = DateTimeOffset.UtcNow.AddDays(-1);
                var oldDemos = (await db.Users.Where(u => u.IsDemo).ToListAsync(ct)).Where(u => u.CreatedAt < cutoff).ToList();
                if (oldDemos.Count > 0)
                {
                    db.Users.RemoveRange(oldDemos);
                    await db.SaveChangesAsync(ct);
                    log.LogInformation("Removed {Count} expired demo accounts", oldDemos.Count);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log.LogError(ex, "Scheduled sync failed");
            }

            var minutes = Math.Max(5, options.Value.SyncIntervalMinutes);
            await Task.Delay(TimeSpan.FromMinutes(minutes) + TimeSpan.FromSeconds(Random.Shared.Next(0, 60)), ct);
        }
    }
}
