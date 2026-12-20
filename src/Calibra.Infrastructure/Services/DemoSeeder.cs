using Calibra.Core.Demo;
using Calibra.Infrastructure.Data;
using Calibra.Infrastructure.Hevy;

namespace Calibra.Infrastructure.Services;

/// <summary>Creates a throw-away demo account filled with sample workouts. Removed automatically after a day.</summary>
public sealed class DemoSeeder(CalibraDbContext db)
{
    public async Task<AppUser> CreateAsync(CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var user = new AppUser
        {
            Id = Guid.NewGuid(),
            Username = "demo",
            IsDemo = true,
            CreatedAt = now,
            LastSyncAt = now,
            TemplatesLoaded = true,
        };
        db.Users.Add(user);

        foreach (var t in DemoData.Templates)
            db.Templates.Add(new CachedTemplate { UserId = user.Id, TemplateId = t.Id, Title = t.Title, Equipment = t.Equipment, Type = "weight_reps" });

        foreach (var w in DemoData.Generate(now))
        {
            var json = HevyJson.FromWorkout(w, w.StartTime.AddMinutes(65));
            db.Workouts.Add(new CachedWorkout
            {
                UserId = user.Id,
                WorkoutId = w.Id,
                Title = w.Title,
                StartTime = w.StartTime,
                UpdatedAt = w.UpdatedAt,
                Json = json.ToJsonString(),
            });
        }

        await db.SaveChangesAsync(ct);
        return user;
    }
}
