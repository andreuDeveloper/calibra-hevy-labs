using Calibra.Core.Model;

namespace Calibra.Core.Analysis;

public static class Strength
{
    public const int MaxRepsForEstimate = 15;

    /// <summary>Epley estimated one-rep max: weight × (1 + reps / 30).</summary>
    public static double Epley(double weightKg, int reps) =>
        reps <= 1 ? weightKg : weightKg * (1 + reps / 30.0);

    /// <summary>
    /// The best working set of an exercise occurrence, ignoring warm-ups, sets without weight
    /// and sets above <see cref="MaxRepsForEstimate"/> reps. Returns null if there is none.
    /// </summary>
    public static SessionPoint? BestSet(OccurrenceKey key, DateTimeOffset date, IEnumerable<SetData> sets)
    {
        SessionPoint? best = null;
        foreach (var s in sets)
        {
            if (string.Equals(s.Type, "warmup", StringComparison.OrdinalIgnoreCase)) continue;
            if (s.WeightKg is not { } w || w <= 0) continue;
            if (s.Reps is not { } r || r <= 0 || r > MaxRepsForEstimate) continue;

            var e1 = Epley(w, r);
            if (best is null || e1 > best.E1Rm)
                best = new SessionPoint(key, date, Math.Round(e1, 2), w, r);
        }
        return best;
    }

    public static double Median(IReadOnlyList<double> values)
    {
        if (values.Count == 0) throw new ArgumentException("No values", nameof(values));
        var sorted = values.OrderBy(v => v).ToArray();
        var mid = sorted.Length / 2;
        return sorted.Length % 2 == 1 ? sorted[mid] : (sorted[mid - 1] + sorted[mid]) / 2.0;
    }

    public static double Median(IEnumerable<double> values) => Median(values.ToList());

    /// <summary>Rounds to the nearest increment (default 0.5 kg).</summary>
    public static double RoundTo(double value, double increment = 0.5) =>
        Math.Round(value / increment, MidpointRounding.AwayFromZero) * increment;
}
