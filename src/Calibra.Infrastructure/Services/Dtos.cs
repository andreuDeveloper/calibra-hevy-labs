using Calibra.Core.Analysis;
using Calibra.Core.Model;

namespace Calibra.Infrastructure.Services;

public sealed record OccRef(string WorkoutId, int ExerciseIndex, DateTimeOffset Date);

public sealed record ProfileSummary(
    Guid? Id,
    string Name,
    string Tag,
    string? Brand,
    string? Model,
    int SessionCount,
    double? Factor,
    Confidence Confidence,
    FactorMethod Method,
    int SampleSize,
    double? BestE1Rm,
    double? BestWeight,
    int? BestWeightReps,
    DateTimeOffset? BestDate,
    double? LastWeight,
    int? LastReps,
    DateTimeOffset? LastDate);

public sealed record ExerciseSummary(
    string TemplateId,
    string Title,
    string? Equipment,
    bool IsMachine,
    int SessionCount,
    DateTimeOffset? LastDate,
    IReadOnlyList<ProfileSummary> Profiles,
    int PendingWrites,
    int ReviewItems);

public sealed record OverviewDto(
    IReadOnlyList<ExerciseSummary> Exercises,
    int WorkoutCount,
    DateTimeOffset? FirstDate,
    DateTimeOffset? LastDate,
    int ReviewCount,
    int PendingWrites);

public sealed record SessionDto(
    string WorkoutId,
    int ExerciseIndex,
    string WorkoutTitle,
    DateTimeOffset Date,
    double? TopWeight,
    int? TopReps,
    double? E1Rm,
    double? BaseEquivalent,
    Guid? ProfileId,
    AssignmentSource Source,
    IReadOnlyList<string> Notes,
    bool Uncertain,
    double? Expected,
    Guid? SuggestedProfileId,
    bool PendingWrite);

public sealed record ExerciseDetail(
    string TemplateId,
    string Title,
    string? Equipment,
    bool IsMachine,
    IReadOnlyList<ProfileSummary> Profiles,
    IReadOnlyList<SessionDto> Sessions);

public sealed record StepDto(
    string Key,
    string TemplateId,
    string ExerciseTitle,
    DateTimeOffset LastBefore,
    DateTimeOffset FirstAfter,
    double LevelBefore,
    double LevelAfter,
    double Ratio,
    IReadOnlyList<OccRef> Before,
    IReadOnlyList<OccRef> After);

public sealed record GymChangeDto(string Key, DateTimeOffset Date, IReadOnlyList<StepDto> Steps);

public sealed record AlternationDto(
    string Key,
    string TemplateId,
    string ExerciseTitle,
    double LowLevel,
    double HighLevel,
    IReadOnlyList<OccRef> Low,
    IReadOnlyList<OccRef> High);

public sealed record UnknownTagDto(
    string Key,
    string TemplateId,
    string ExerciseTitle,
    string Tag,
    IReadOnlyList<OccRef> Occurrences,
    string? SameTagProfileName,
    string? ClosestTag);

public sealed record UncertainDto(
    string Key,
    string TemplateId,
    string ExerciseTitle,
    string WorkoutId,
    int ExerciseIndex,
    DateTimeOffset Date,
    double E1Rm,
    double Expected,
    Guid? CurrentProfileId,
    string CurrentProfileName,
    Guid? SuggestedProfileId,
    string? SuggestedProfileName);

public sealed record ReviewDto(
    IReadOnlyList<GymChangeDto> GymChanges,
    IReadOnlyList<StepDto> Steps,
    IReadOnlyList<AlternationDto> Alternations,
    IReadOnlyList<UnknownTagDto> UnknownTags,
    IReadOnlyList<UncertainDto> Uncertain)
{
    public int Count => GymChanges.Count + Steps.Count + Alternations.Count + UnknownTags.Count + Uncertain.Count;
}

public sealed record WriteItem(string WorkoutId, int ExerciseIndex);

public sealed record WritePreviewItem(
    string WorkoutId,
    int ExerciseIndex,
    DateTimeOffset Date,
    string ExerciseTitle,
    string? TargetTag,
    IReadOnlyList<string> CurrentNotes,
    IReadOnlyList<string> NewNotes,
    string? SkipReason);

public sealed record WritePreview(IReadOnlyList<WritePreviewItem> Items, bool PrivacyUnknown, bool IsDemo);

public sealed record WriteResultItem(string WorkoutId, int ExerciseIndex, string Status, string? Message);

public sealed record NoteWriteDto(
    Guid Id,
    string WorkoutId,
    int ExerciseIndex,
    string ExerciseTitle,
    DateTimeOffset WorkoutDate,
    IReadOnlyList<string> OriginalNotes,
    IReadOnlyList<string> NewNotes,
    DateTimeOffset WrittenAt,
    DateTimeOffset? RevertedAt);
