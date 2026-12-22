using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Calibra.Infrastructure.Data;

public class CalibraDbContext(DbContextOptions<CalibraDbContext> options) : DbContext(options), IDataProtectionKeyContext
{
    /// <summary>Data-protection keys, used when the host has no persistent disk (see Program.cs).</summary>
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();
    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<CachedWorkout> Workouts => Set<CachedWorkout>();
    public DbSet<CachedTemplate> Templates => Set<CachedTemplate>();
    public DbSet<ExerciseProfile> Profiles => Set<ExerciseProfile>();
    public DbSet<TagAlias> Aliases => Set<TagAlias>();
    public DbSet<Assignment> Assignments => Set<Assignment>();
    public DbSet<NoteWrite> NoteWrites => Set<NoteWrite>();
    public DbSet<DismissedSuggestion> Dismissed => Set<DismissedSuggestion>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<AppUser>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.HevyUserId).IsUnique();
            e.Property(x => x.Username).HasMaxLength(200);
        });

        b.Entity<CachedWorkout>(e =>
        {
            e.HasKey(x => new { x.UserId, x.WorkoutId });
            e.HasIndex(x => new { x.UserId, x.StartTime });
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<CachedTemplate>(e =>
        {
            e.HasKey(x => new { x.UserId, x.TemplateId });
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<ExerciseProfile>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.UserId, x.TemplateId, x.Tag }).IsUnique();
            e.Property(x => x.Tag).HasMaxLength(100);
            e.Property(x => x.Name).HasMaxLength(200);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<TagAlias>(e =>
        {
            e.HasKey(x => new { x.UserId, x.Alias });
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Assignment>(e =>
        {
            e.HasKey(x => new { x.UserId, x.WorkoutId, x.ExerciseIndex });
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<NoteWrite>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.UserId, x.WrittenAt });
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<DismissedSuggestion>(e =>
        {
            e.HasKey(x => new { x.UserId, x.Key });
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        // SQLite cannot order or compare DateTimeOffset natively; store as UTC ticks there.
        if (Database.IsSqlite())
        {
            foreach (var entity in b.Model.GetEntityTypes())
            foreach (var prop in entity.GetProperties())
            {
                if (prop.ClrType == typeof(DateTimeOffset))
                    prop.SetValueConverter(new Microsoft.EntityFrameworkCore.Storage.ValueConversion.DateTimeOffsetToBinaryConverter());
                else if (prop.ClrType == typeof(DateTimeOffset?))
                    prop.SetValueConverter(new Microsoft.EntityFrameworkCore.Storage.ValueConversion.DateTimeOffsetToBinaryConverter());
            }
        }
    }

    /// <summary>Postgres timestamptz only takes UTC offsets, and Hevy dates may carry another one.</summary>
    protected override void ConfigureConventions(ModelConfigurationBuilder c)
    {
        if (!Database.IsNpgsql()) return;
        c.Properties<DateTimeOffset>().HaveConversion<UtcDateTimeOffsetConverter>();
    }

    private sealed class UtcDateTimeOffsetConverter()
        : Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<DateTimeOffset, DateTimeOffset>(
            v => v.ToUniversalTime(), v => v);

    public async Task BumpVersionAsync(Guid userId, CancellationToken ct = default) =>
        await Users.Where(u => u.Id == userId)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.DataVersion, u => u.DataVersion + 1), ct);
}
