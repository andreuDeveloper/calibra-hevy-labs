using Calibra.Core.Model;

namespace Calibra.Core.Analysis;

public sealed record UncertainSession(OccurrenceKey Key, double E1Rm, double Expected, Guid? SuggestedProfileId);

/// <summary>Flags sessions whose weight is far from what is normal for the profile they were assigned to.</summary>
public static class Uncertainty
{
    public const double Threshold = 0.20;
    public static readonly TimeSpan Window = TimeSpan.FromDays(56);

    /// <param name="sessions">All sessions of one exercise with their resolved profile (null = base).</param>
    /// <param name="factors">Factor of each profile relative to base (base itself is 1).</param>
    public static IReadOnlyList<UncertainSession> Find(
        IReadOnlyList<(SessionPoint Point, Guid? ProfileId)> sessions,
        IReadOnlyDictionary<Guid, double> factors)
    {
        var result = new List<UncertainSession>();
        foreach (var (point, profileId) in sessions)
        {
            var peers = sessions
                .Where(s => s.ProfileId == profileId && s.Point.Key != point.Key
                            && (s.Point.Date - point.Date).Duration() <= Window)
                .Select(s => s.Point.E1Rm)
                .ToList();
            if (peers.Count < 3) continue;

            var expected = Strength.Median(peers);
            if (Math.Abs(point.E1Rm / expected - 1) <= Threshold) continue;

            // Which profile would explain this weight best?
            var ownFactor = profileId is { } id && factors.TryGetValue(id, out var f) ? f : 1.0;
            var baseExpected = expected / ownFactor;
            Guid? suggested = null;
            var bestError = Math.Abs(point.E1Rm / expected - 1);
            var candidates = factors.Select(kv => ((Guid?)kv.Key, kv.Value)).Append((null, 1.0));
            foreach (var (candidate, factor) in candidates)
            {
                if (candidate == profileId) continue;
                var err = Math.Abs(point.E1Rm / (baseExpected * factor) - 1);
                if (err < bestError && err <= Threshold)
                {
                    bestError = err;
                    suggested = candidate;
                }
            }
            result.Add(new UncertainSession(point.Key, point.E1Rm, Math.Round(expected, 2), suggested));
        }
        return result;
    }
}
