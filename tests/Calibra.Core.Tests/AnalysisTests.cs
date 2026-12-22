using Calibra.Core.Analysis;
using Calibra.Core.Demo;
using Calibra.Core.Model;
using Calibra.Core.Profiles;

namespace Calibra.Core.Tests;

internal static class Pts
{
    public static readonly DateTimeOffset T0 = new(2026, 1, 5, 18, 0, 0, TimeSpan.Zero);

    public static SessionPoint P(int dayOffset, double e1Rm, string id = "") =>
        new(new OccurrenceKey(id == "" ? $"w{dayOffset}" : id, 0), T0.AddDays(dayOffset), e1Rm, e1Rm, 1);

    public static List<SessionPoint> Series(params double[] values) =>
        values.Select((v, i) => P(i * 3, v)).ToList();
}

public class StrengthTests
{
    [Fact]
    public void Epley_matches_formula()
    {
        Assert.Equal(40 * (1 + 10 / 30.0), Strength.Epley(40, 10), 6);
        Assert.Equal(100, Strength.Epley(100, 1));
    }

    [Fact]
    public void Best_set_ignores_warmups_and_high_reps()
    {
        var sets = new[]
        {
            new SetData("warmup", 60, 5),
            new SetData("normal", 20, 25),
            new SetData("normal", 40, 10),
            new SetData("failure", 42.5, 6),
            new SetData("normal", null, 10),
        };
        var best = Strength.BestSet(new OccurrenceKey("w", 0), Pts.T0, sets)!;
        Assert.Equal(40, best.TopWeightKg);
        Assert.Equal(10, best.TopReps);
    }

    [Fact]
    public void Best_set_is_null_without_working_sets()
    {
        Assert.Null(Strength.BestSet(new OccurrenceKey("w", 0), Pts.T0, [new SetData("warmup", 20, 10)]));
    }

    [Fact]
    public void Median_even_and_odd()
    {
        Assert.Equal(2, Strength.Median([3.0, 1, 2]));
        Assert.Equal(2.5, Strength.Median([4.0, 1, 2, 3]));
    }
}

public class FactorCalculatorTests
{
    [Fact]
    public void Overlap_factor_from_alternating_machines()
    {
        var baseline = Enumerable.Range(0, 8).Select(i => Pts.P(i * 7, 40)).ToList();
        var profile = Enumerable.Range(0, 8).Select(i => Pts.P(i * 7 + 3, 25)).ToList();
        var r = FactorCalculator.Compute(profile, baseline);
        Assert.Equal(FactorMethod.Overlap, r.Method);
        Assert.Equal(0.625, r.Factor!.Value, 3);
        Assert.Equal(Confidence.Solid, r.Confidence);
    }

    [Fact]
    public void Adjacent_factor_after_gym_change_is_never_solid()
    {
        var baseline = Enumerable.Range(0, 10).Select(i => Pts.P(i * 3, 40)).ToList();
        var profile = Enumerable.Range(0, 10).Select(i => Pts.P(200 + i * 3, 30)).ToList();
        var r = FactorCalculator.Compute(profile, baseline);
        Assert.Equal(FactorMethod.Adjacent, r.Method);
        Assert.Equal(0.75, r.Factor!.Value, 3);
        Assert.Equal(Confidence.Fair, r.Confidence);
    }

    [Fact]
    public void Confidence_rough_with_few_sessions()
    {
        var r = FactorCalculator.Compute([Pts.P(1, 30)], [Pts.P(0, 40), Pts.P(2, 40)]);
        Assert.Equal(Confidence.Rough, r.Confidence);
    }

    [Fact]
    public void No_factor_without_data()
    {
        Assert.Null(FactorCalculator.Compute([], [Pts.P(0, 40)]).Factor);
    }

    [Fact]
    public void Converts_between_profiles()
    {
        // 40 kg on base → 25 kg on a 0.625 machine; 25 kg there → 40 on base.
        Assert.Equal(25, FactorCalculator.Convert(40, null, 0.625), 6);
        Assert.Equal(40, FactorCalculator.Convert(25, 0.625, null), 6);
        Assert.Equal(30, FactorCalculator.Convert(25, 0.625, 0.75), 6);
    }
}

public class ChangeDetectorTests
{
    [Fact]
    public void Detects_lasting_drop()
    {
        var s = Pts.Series(40, 41, 40, 42, 41, 25, 26, 25, 26, 27);
        var steps = ChangeDetector.DetectSteps("t", s);
        var step = Assert.Single(steps);
        Assert.Equal(s[5].Date, step.FirstAfter);
        Assert.Equal(5, step.After.Count);
        Assert.True(step.Ratio < 0.7);
    }

    [Fact]
    public void Ignores_single_bad_day()
    {
        var s = Pts.Series(40, 41, 40, 42, 25, 42, 43, 42, 43);
        Assert.Empty(ChangeDetector.DetectSteps("t", s));
    }

    [Fact]
    public void Ignores_steady_progress()
    {
        var s = Enumerable.Range(0, 30).Select(i => 40 + i * 0.8).ToArray();
        Assert.Empty(ChangeDetector.DetectSteps("t", Pts.Series(s)));
    }

    [Fact]
    public void Detects_alternation()
    {
        var s = Pts.Series(40, 28, 41, 27, 28, 41, 40, 28, 42, 29);
        var alt = ChangeDetector.DetectAlternation("t", s);
        Assert.NotNull(alt);
        Assert.Equal(5, alt!.Low.Count);
        Assert.Equal(5, alt.High.Count);
    }

    [Fact]
    public void Single_step_is_not_alternation()
    {
        var s = Pts.Series(40, 41, 40, 42, 41, 25, 26, 25, 26, 27);
        Assert.Null(ChangeDetector.DetectAlternation("t", s));
    }

    [Fact]
    public void Groups_changes_on_same_dates_as_gym_change()
    {
        var a = ChangeDetector.DetectSteps("a", Pts.Series(40, 41, 40, 42, 41, 25, 26, 25, 26));
        var b = ChangeDetector.DetectSteps("b", Pts.Series(100, 101, 102, 100, 101, 140, 141, 142, 140));
        var gyms = ChangeDetector.GroupGymChanges([.. a, .. b]);
        var gym = Assert.Single(gyms);
        Assert.Equal(2, gym.Changes.Count);
    }

    [Fact]
    public void Demo_data_tells_the_expected_story()
    {
        var workouts = DemoData.Generate(new DateTimeOffset(2026, 12, 19, 12, 0, 0, TimeSpan.Zero));
        var series = workouts
            .SelectMany(w => w.Exercises.Select(e => (e.TemplateId, Point: Strength.BestSet(new OccurrenceKey(w.Id, e.Index), w.StartTime, e.Sets))))
            .Where(x => x.Point is not null)
            .GroupBy(x => x.TemplateId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<SessionPoint>)g.Select(x => x.Point!).ToList());

        var result = ChangeDetector.Detect(series);

        var changed = result.Steps.Select(s => s.TemplateId).ToHashSet();
        Assert.Contains(DemoData.Pushdown.Id, changed);
        Assert.Contains(DemoData.ChestPress.Id, changed);
        Assert.Contains(DemoData.Pulldown.Id, changed);
        Assert.Contains(DemoData.LegPress.Id, changed);
        Assert.DoesNotContain(DemoData.Bench.Id, changed);
        Assert.DoesNotContain(DemoData.Lateral.Id, changed);
        Assert.Contains(result.GymChanges, g => g.Changes.Count >= 4);
        Assert.Contains(result.Alternations, a => a.TemplateId == DemoData.Row.Id);
    }
}

public class ProfileResolverTests
{
    private static readonly Guid Matrix = Guid.NewGuid();
    private static readonly Guid Hammer = Guid.NewGuid();

    private static ProfileResolver Resolver(Dictionary<OccurrenceKey, StoredAssignment>? manual = null) =>
        new(
            [new ProfileInfo(Matrix, "T1", "matrix", "Matrix"), new ProfileInfo(Hammer, "T1", "hammer", "Hammer")],
            new Dictionary<string, string> { ["mtx"] = "matrix" },
            manual ?? []);

    [Fact]
    public void Tag_wins_over_manual()
    {
        var key = new OccurrenceKey("w", 0);
        var r = Resolver(new() { [key] = new StoredAssignment(Hammer, AssignmentSource.Manual) }).Resolve(key, "T1", ["#brand:matrix"]);
        Assert.Equal(Matrix, r.ProfileId);
        Assert.Equal(AssignmentSource.Tag, r.Source);
    }

    [Fact]
    public void Override_wins_over_tag_until_written()
    {
        var key = new OccurrenceKey("w", 0);
        var r = Resolver(new() { [key] = new StoredAssignment(Hammer, AssignmentSource.Manual, OverridesTag: true) })
            .Resolve(key, "T1", ["#brand:matrix"]);
        Assert.Equal(Hammer, r.ProfileId);
    }

    [Fact]
    public void Alias_resolves()
    {
        var r = Resolver().Resolve(new OccurrenceKey("w", 0), "T1", ["#brand:mtx"]);
        Assert.Equal(Matrix, r.ProfileId);
    }

    [Fact]
    public void Manual_used_without_tag()
    {
        var key = new OccurrenceKey("w", 0);
        var r = Resolver(new() { [key] = new StoredAssignment(Hammer, AssignmentSource.Manual) }).Resolve(key, "T1", ["felt good"]);
        Assert.Equal(Hammer, r.ProfileId);
    }

    [Fact]
    public void Unknown_tags_reported_and_base_used()
    {
        var r = Resolver().Resolve(new OccurrenceKey("w", 0), "T1", ["#pr #brand:technogym"]);
        Assert.Null(r.ProfileId);
        Assert.Equal(AssignmentSource.Base, r.Source);
        Assert.Equal(["technogym"], r.UnknownTags);
    }

    [Fact]
    public void Tag_of_other_exercise_does_not_match()
    {
        var r = Resolver().Resolve(new OccurrenceKey("w", 0), "T2", ["#brand:matrix"]);
        Assert.Null(r.ProfileId);
    }
}

public class UncertaintyTests
{
    [Fact]
    public void Flags_outlier_and_suggests_profile()
    {
        var p = Guid.NewGuid();
        var sessions = new List<(SessionPoint, Guid?)>
        {
            (Pts.P(0, 40), null), (Pts.P(3, 41), null), (Pts.P(6, 40), null), (Pts.P(9, 25), null), (Pts.P(12, 41), null),
        };
        var r = Uncertainty.Find(sessions, new Dictionary<Guid, double> { [p] = 0.62 });
        var u = Assert.Single(r);
        Assert.Equal(25, u.E1Rm);
        Assert.Equal(p, u.SuggestedProfileId);
    }

    [Fact]
    public void Progress_held_next_session_is_not_flagged_but_an_old_isolated_session_is()
    {
        // One session in January on another machine, then months of training that ends with a step up.
        var days = new[] { 0, 238, 245, 251, 259, 266, 273, 281, 288, 325, 332, 339, 346 };
        var e1Rm = new[] { 32.25, 67.5, 67.5, 77, 70, 77, 77, 84.5, 63, 78.75, 78.75, 94.5, 96.75 };
        var sessions = days.Select((d, i) => (Pts.P(d, e1Rm[i], i.ToString()), (Guid?)null)).ToList();

        var u = Assert.Single(Uncertainty.Find(sessions, new Dictionary<Guid, double>()));
        Assert.Equal(32.25, u.E1Rm);
    }
}
