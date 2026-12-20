namespace Calibra.Core.Model;

/// <summary>A workout as Calibra needs it for analysis. Hevy is the source of truth; this is a read model.</summary>
public sealed record WorkoutData(
    string Id,
    string Title,
    DateTimeOffset StartTime,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<ExerciseData> Exercises);

/// <summary>One exercise inside a workout. <see cref="Index"/> is its position in the workout.</summary>
public sealed record ExerciseData(
    int Index,
    string TemplateId,
    string Title,
    IReadOnlyList<string> Notes,
    IReadOnlyList<SetData> Sets);

public sealed record SetData(string Type, double? WeightKg, int? Reps);

/// <summary>Identifies one exercise occurrence: exercise <c>ExerciseIndex</c> of workout <c>WorkoutId</c>.</summary>
public readonly record struct OccurrenceKey(string WorkoutId, int ExerciseIndex)
{
    public override string ToString() => $"{WorkoutId}:{ExerciseIndex}";
}

/// <summary>Best working-set numbers of one exercise occurrence.</summary>
public sealed record SessionPoint(
    OccurrenceKey Key,
    DateTimeOffset Date,
    double E1Rm,
    double TopWeightKg,
    int TopReps);

public enum AssignmentSource
{
    Base = 0,
    Tag = 1,
    Manual = 2,
    Detected = 3,
}

public enum Confidence
{
    None = 0,
    Rough = 1,
    Fair = 2,
    Solid = 3,
}
