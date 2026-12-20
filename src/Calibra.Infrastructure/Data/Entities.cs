using Calibra.Core.Model;

namespace Calibra.Infrastructure.Data;

public class AppUser
{
    public Guid Id { get; set; }
    public string? HevyUserId { get; set; }
    public string Username { get; set; } = "";
    public string? ProfilePic { get; set; }
    public bool IsDemo { get; set; }

    /// <summary>Encrypted with ASP.NET Data Protection.</summary>
    public string? AccessToken { get; set; }
    /// <summary>Encrypted with ASP.NET Data Protection. Single use: replaced on every refresh.</summary>
    public string? RefreshToken { get; set; }
    public DateTimeOffset? AccessTokenExpiresAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? LastSyncAt { get; set; }
    /// <summary>Upper bound of Hevy events already applied, used as "since" for the next sync.</summary>
    public DateTimeOffset? SyncCursor { get; set; }
    public string? LastSyncError { get; set; }
    public bool TemplatesLoaded { get; set; }

    /// <summary>Incremented whenever the user's data changes, to invalidate cached analyses.</summary>
    public long DataVersion { get; set; }
}

/// <summary>A copy of a Hevy workout (raw JSON as returned by the API). Can always be rebuilt from Hevy.</summary>
public class CachedWorkout
{
    public Guid UserId { get; set; }
    public string WorkoutId { get; set; } = "";
    public string Title { get; set; } = "";
    public DateTimeOffset StartTime { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public string Json { get; set; } = "";
}

public class CachedTemplate
{
    public Guid UserId { get; set; }
    public string TemplateId { get; set; } = "";
    public string Title { get; set; } = "";
    public string? Equipment { get; set; }
    public string? Type { get; set; }
}

/// <summary>A machine profile of one exercise: "Triceps Pushdown (Cable)" + "Matrix Versa".</summary>
public class ExerciseProfile
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string TemplateId { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Brand { get; set; }
    public string? Model { get; set; }
    public string Tag { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>Short alternative for a tag: #mtx → matrix.</summary>
public class TagAlias
{
    public Guid UserId { get; set; }
    public string Alias { get; set; } = "";
    public string Tag { get; set; } = "";
}

/// <summary>Which profile was used for an exercise occurrence, when it is not given by a tag.</summary>
public class Assignment
{
    public Guid UserId { get; set; }
    public string WorkoutId { get; set; } = "";
    public int ExerciseIndex { get; set; }
    /// <summary>Null means the base profile.</summary>
    public Guid? ProfileId { get; set; }
    public AssignmentSource Source { get; set; }
    public bool OverridesTag { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>Every note Calibra changed in Hevy, for undo and auditing.</summary>
public class NoteWrite
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string WorkoutId { get; set; } = "";
    public int ExerciseIndex { get; set; }
    public string ExerciseTitle { get; set; } = "";
    public DateTimeOffset WorkoutDate { get; set; }
    /// <summary>JSON array of note contents before the change.</summary>
    public string OriginalNotes { get; set; } = "[]";
    /// <summary>JSON array of note contents after the change.</summary>
    public string NewNotes { get; set; } = "[]";
    public DateTimeOffset WrittenAt { get; set; }
    public DateTimeOffset? RevertedAt { get; set; }
}

/// <summary>A detected change the user dismissed, so it is not suggested again.</summary>
public class DismissedSuggestion
{
    public Guid UserId { get; set; }
    public string Key { get; set; } = "";
    public DateTimeOffset DismissedAt { get; set; }
}
