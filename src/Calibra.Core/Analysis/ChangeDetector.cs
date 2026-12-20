using Calibra.Core.Model;

namespace Calibra.Core.Analysis;

/// <summary>A sudden, lasting jump in an exercise's e1RM: probably a different machine (README §10).</summary>
public sealed record StepChange(
    string TemplateId,
    DateTimeOffset LastBefore,
    DateTimeOffset FirstAfter,
    double LevelBefore,
    double LevelAfter,
    IReadOnlyList<OccurrenceKey> Before,
    IReadOnlyList<OccurrenceKey> After)
{
    public double Ratio => LevelAfter / LevelBefore;
}

/// <summary>An exercise that alternates between two weight levels: probably two machines in the same gym.</summary>
public sealed record Alternation(
    string TemplateId,
    double LowLevel,
    double HighLevel,
    IReadOnlyList<OccurrenceKey> Low,
    IReadOnlyList<OccurrenceKey> High);

/// <summary>Several exercises jumping around the same date: probably a gym change.</summary>
public sealed record GymChange(DateTimeOffset Date, IReadOnlyList<StepChange> Changes);

public sealed record DetectionResult(
    IReadOnlyList<StepChange> Steps,
    IReadOnlyList<Alternation> Alternations,
    IReadOnlyList<GymChange> GymChanges);

public static class ChangeDetector
{
    public const double JumpThreshold = 0.20;       // ≥20 % versus the recent median
    public const int MinSessions = 6;
    private const int LookBack = 4;
    private const int Confirm = 3;                   // the new level must hold for this many sessions
    public static readonly TimeSpan GymChangeTolerance = TimeSpan.FromDays(10);

    /// <param name="series">Per exercise template, the base-profile sessions (not yet assigned to a machine).</param>
    public static DetectionResult Detect(IReadOnlyDictionary<string, IReadOnlyList<SessionPoint>> series)
    {
        var steps = new List<StepChange>();
        var alternations = new List<Alternation>();

        foreach (var (templateId, points) in series)
        {
            var sorted = points.OrderBy(p => p.Date).ToList();
            if (sorted.Count < MinSessions) continue;

            var alt = DetectAlternation(templateId, sorted);
            if (alt is not null)
            {
                alternations.Add(alt);
                continue;
            }
            steps.AddRange(DetectSteps(templateId, sorted));
        }

        return new DetectionResult(steps, alternations, GroupGymChanges(steps));
    }

    public static IReadOnlyList<StepChange> DetectSteps(string templateId, IReadOnlyList<SessionPoint> sorted)
    {
        var result = new List<StepChange>();
        var segmentStart = 0;
        var i = 3;
        while (i <= sorted.Count - Confirm)
        {
            var from = Math.Max(segmentStart, i - LookBack);
            if (i - from < 3) { i++; continue; }

            var before = Strength.Median(sorted.Skip(from).Take(i - from).Select(p => p.E1Rm));
            var next = sorted.Skip(i).Take(Confirm).Select(p => p.E1Rm).ToList();
            var after = Strength.Median(next);
            var ratio = after / before;
            var previous = sorted[i - 1].E1Rm;
            var immediate = sorted[i].E1Rm / previous;

            var drop = ratio <= 1 - JumpThreshold
                       && immediate <= 1 - JumpThreshold * 0.75
                       && next.All(v => v < before * (1 - JumpThreshold * 0.5));
            var rise = ratio >= 1 + JumpThreshold
                       && immediate >= 1 + JumpThreshold * 0.75
                       && next.All(v => v > before * (1 + JumpThreshold * 0.5));

            if (drop || rise)
            {
                // The segment after the change lasts until the next change (or the end).
                result.Add(new StepChange(
                    templateId,
                    sorted[i - 1].Date,
                    sorted[i].Date,
                    Math.Round(before, 2),
                    Math.Round(after, 2),
                    sorted.Take(i).Skip(segmentStart).Select(p => p.Key).ToList(),
                    sorted.Skip(i).Select(p => p.Key).ToList()));
                segmentStart = i;
                i += Confirm;
                continue;
            }
            i++;
        }

        // Trim each change's "after" to the sessions before the following change.
        for (var k = 0; k < result.Count - 1; k++)
        {
            var nextFirst = result[k + 1].After[0];
            var cut = result[k].After.TakeWhile(x => x != nextFirst).ToList();
            result[k] = result[k] with { After = cut };
        }
        return result;
    }

    public static Alternation? DetectAlternation(string templateId, IReadOnlyList<SessionPoint> sorted)
    {
        var values = sorted.Select(p => Math.Log(p.E1Rm)).ToArray();
        // 1-D two-means, initialised with min and max.
        double lo = values.Min(), hi = values.Max();
        if (hi - lo < Math.Log(1 + JumpThreshold)) return null;
        var labels = new bool[values.Length]; // true = high
        for (var iter = 0; iter < 20; iter++)
        {
            for (var k = 0; k < values.Length; k++)
                labels[k] = Math.Abs(values[k] - hi) < Math.Abs(values[k] - lo);
            var highs = values.Where((_, k) => labels[k]).ToList();
            var lows = values.Where((_, k) => !labels[k]).ToList();
            if (highs.Count == 0 || lows.Count == 0) return null;
            lo = lows.Average();
            hi = highs.Average();
        }

        var lowPoints = sorted.Where((_, k) => !labels[k]).ToList();
        var highPoints = sorted.Where((_, k) => labels[k]).ToList();
        if (lowPoints.Count < 3 || highPoints.Count < 3) return null;

        var lowLevel = Strength.Median(lowPoints.Select(p => p.E1Rm));
        var highLevel = Strength.Median(highPoints.Select(p => p.E1Rm));
        if (highLevel / lowLevel < 1 + JumpThreshold) return null;

        // Must switch back and forth, not just a single step (that is a StepChange).
        var switches = 0;
        for (var k = 1; k < labels.Length; k++) if (labels[k] != labels[k - 1]) switches++;
        if (switches < 4) return null;

        // Each level must be tight compared with the gap between them.
        if (Spread(lowPoints) > 0.12 || Spread(highPoints) > 0.12) return null;

        return new Alternation(
            templateId,
            Math.Round(lowLevel, 2),
            Math.Round(highLevel, 2),
            lowPoints.Select(p => p.Key).ToList(),
            highPoints.Select(p => p.Key).ToList());
    }

    private static double Spread(IReadOnlyList<SessionPoint> points)
    {
        var mean = points.Average(p => p.E1Rm);
        var sd = Math.Sqrt(points.Average(p => Math.Pow(p.E1Rm - mean, 2)));
        return sd / mean;
    }

    /// <summary>Groups step changes from different exercises whose first new session falls within a few days.</summary>
    public static IReadOnlyList<GymChange> GroupGymChanges(IReadOnlyList<StepChange> steps)
    {
        var result = new List<GymChange>();
        var remaining = steps.OrderBy(s => s.FirstAfter).ToList();
        while (remaining.Count > 0)
        {
            var anchor = remaining[0];
            var group = remaining
                .Where(s => s.FirstAfter - anchor.FirstAfter <= GymChangeTolerance)
                .GroupBy(s => s.TemplateId).Select(g => g.First())
                .ToList();
            if (group.Count >= 2)
            {
                result.Add(new GymChange(anchor.FirstAfter, group));
                remaining.RemoveAll(group.Contains);
            }
            else
            {
                remaining.RemoveAt(0);
            }
        }
        return result;
    }
}
