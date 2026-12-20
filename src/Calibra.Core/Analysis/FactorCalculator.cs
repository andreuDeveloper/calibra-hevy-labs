using Calibra.Core.Model;

namespace Calibra.Core.Analysis;

public enum FactorMethod
{
    None = 0,
    /// <summary>Sessions on both machines within the same time window (e.g. alternating machines).</summary>
    Overlap = 1,
    /// <summary>No overlap: last sessions on one machine vs first sessions on the other (e.g. gym change).</summary>
    Adjacent = 2,
}

/// <summary>weight on the profile ≈ base weight × <see cref="Factor"/>.</summary>
public sealed record FactorResult(double? Factor, int SampleSize, Confidence Confidence, FactorMethod Method);

/// <summary>Computes the conversion factor between a machine profile and the base profile (README §9).</summary>
public static class FactorCalculator
{
    public static readonly TimeSpan Window = TimeSpan.FromDays(28);
    private const int AdjacentSessions = 3;

    public static FactorResult Compute(IReadOnlyList<SessionPoint> profile, IReadOnlyList<SessionPoint> baseline)
    {
        if (profile.Count == 0 || baseline.Count == 0)
            return new FactorResult(null, profile.Count, Confidence.None, FactorMethod.None);

        // 1. Overlap: profile sessions with at least one base session within ±window.
        var matchedProfile = new List<double>();
        var matchedBase = new HashSet<OccurrenceKey>();
        foreach (var p in profile)
        {
            var near = baseline.Where(b => (b.Date - p.Date).Duration() <= Window).ToList();
            if (near.Count == 0) continue;
            matchedProfile.Add(p.E1Rm);
            foreach (var b in near) matchedBase.Add(b.Key);
        }

        if (matchedProfile.Count > 0)
        {
            var baseValues = baseline.Where(b => matchedBase.Contains(b.Key)).Select(b => b.E1Rm).ToList();
            var factor = Strength.Median(matchedProfile) / Strength.Median(baseValues);
            var n = matchedProfile.Count;
            var conf = n < 3 ? Confidence.Rough : n < 6 ? Confidence.Fair : Confidence.Solid;
            return new FactorResult(Math.Round(factor, 3), n, conf, FactorMethod.Overlap);
        }

        // 2. Adjacent: compare the sessions closest to the switch between machines.
        var profileSorted = profile.OrderBy(p => p.Date).ToList();
        var baseSorted = baseline.OrderBy(b => b.Date).ToList();
        List<double> pValues, bValues;
        if (profileSorted[0].Date >= baseSorted[^1].Date)
        {
            // Switched from base to profile (e.g. new gym is the profile).
            bValues = baseSorted.TakeLast(AdjacentSessions).Select(b => b.E1Rm).ToList();
            pValues = profileSorted.Take(AdjacentSessions).Select(p => p.E1Rm).ToList();
        }
        else if (profileSorted[^1].Date <= baseSorted[0].Date)
        {
            // Profile came first (e.g. the old gym is the profile).
            pValues = profileSorted.TakeLast(AdjacentSessions).Select(p => p.E1Rm).ToList();
            bValues = baseSorted.Take(AdjacentSessions).Select(b => b.E1Rm).ToList();
        }
        else
        {
            // Interleaved but never within the window: use the closest pairs in time.
            var pairs = profile
                .Select(p => (p, b: baseline.MinBy(b => (b.Date - p.Date).Duration())!))
                .OrderBy(x => (x.b.Date - x.p.Date).Duration())
                .Take(AdjacentSessions)
                .ToList();
            pValues = pairs.Select(x => x.p.E1Rm).ToList();
            bValues = pairs.Select(x => x.b.E1Rm).ToList();
        }

        var adjFactor = Strength.Median(pValues) / Strength.Median(bValues);
        var sample = Math.Min(pValues.Count, bValues.Count);
        // Strength can change around a switch, so adjacent factors are never "solid".
        var adjConf = sample < 3 ? Confidence.Rough : Confidence.Fair;
        return new FactorResult(Math.Round(adjFactor, 3), sample, adjConf, FactorMethod.Adjacent);
    }

    /// <summary>
    /// Converts a weight between two profiles of the same exercise. A null factor means the base profile (factor 1).
    /// </summary>
    public static double Convert(double weightKg, double? fromFactor, double? toFactor)
    {
        var from = fromFactor ?? 1.0;
        var to = toFactor ?? 1.0;
        if (from <= 0) throw new ArgumentOutOfRangeException(nameof(fromFactor));
        return weightKg / from * to;
    }
}
