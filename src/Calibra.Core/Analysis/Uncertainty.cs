using Calibra.Core.Model;

namespace Calibra.Core.Analysis;

public sealed record UncertainSession(OccurrenceKey Key, double E1Rm, double Expected, Guid? SuggestedProfileId);

/// <summary>Flags sessions whose weight is far from what is normal for the profile they were assigned to.</summary>
public static class Uncertainty
{
    public const double Threshold = 0.20;
    public static readonly TimeSpan Window = TimeSpan.FromDays(56);
    private const double NeighbourTolerance = 0.10;
    private const int SparsePeers = 4;

    /// <param name="sessions">All sessions of one exercise with their resolved profile (null = base).</param>
    /// <param name="factors">Factor of each profile relative to base (base itself is 1).</param>
    public static IReadOnlyList<UncertainSession> Find(
        IReadOnlyList<(SessionPoint Point, Guid? ProfileId)> sessions,
        IReadOnlyDictionary<Guid, double> factors)
    {
        var result = new List<UncertainSession>();
        foreach (var (point, profileId) in sessions)
        {
            var same = sessions
                .Where(s => s.ProfileId == profileId && s.Point.Key != point.Key)
                .Select(s => s.Point)
                .ToList();

            // A weight the previous or next session repeats is a new level (progress, or a change the
            // change detector handles), not a one-off.
            var previous = same.Where(s => s.Date < point.Date).MaxBy(s => s.Date);
            var next = same.Where(s => s.Date > point.Date).MinBy(s => s.Date);
            if (Agrees(point, previous) || Agrees(point, next)) continue;

            // Compare with the sessions around it; after a long break, with the closest ones in time.
            var peers = same.Where(s => (s.Date - point.Date).Duration() <= Window).Select(s => s.E1Rm).ToList();
            if (peers.Count < 3)
                peers = same.OrderBy(s => (s.Date - point.Date).Duration()).Take(SparsePeers).Select(s => s.E1Rm).ToList();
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

    private static bool Agrees(SessionPoint point, SessionPoint? neighbour) =>
        neighbour is not null && Math.Abs(point.E1Rm / neighbour.E1Rm - 1) <= NeighbourTolerance;
}
