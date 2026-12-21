using Calibra.Core.Model;

namespace Calibra.Core.Demo;

/// <summary>
/// Sample training history for the demo mode. It tells a story Calibra can untangle:
/// a gym change about four months ago (several machines load differently), two rowing stations
/// used alternately at the new gym, a barbell lift that is unaffected, and a few #brand:matrix tags
/// (one with a typo) written in exercise notes.
/// </summary>
public static class DemoData
{
    public sealed record DemoTemplate(string Id, string Title, string Equipment);

    public static readonly DemoTemplate Bench = new("DEMO-BENCH", "Bench Press (Barbell)", "barbell");
    public static readonly DemoTemplate ChestPress = new("DEMO-CHESTPRESS", "Chest Press (Machine)", "machine");
    public static readonly DemoTemplate Pushdown = new("DEMO-PUSHDOWN", "Triceps Pushdown (Cable)", "machine");
    public static readonly DemoTemplate Lateral = new("DEMO-LATERAL", "Lateral Raise (Machine)", "machine");
    public static readonly DemoTemplate Pulldown = new("DEMO-PULLDOWN", "Lat Pulldown (Cable)", "machine");
    public static readonly DemoTemplate Row = new("DEMO-ROW", "Seated Cable Row - V Grip (Cable)", "machine");
    public static readonly DemoTemplate LegPress = new("DEMO-LEGPRESS", "Leg Press (Machine)", "machine");

    public static IReadOnlyList<DemoTemplate> Templates { get; } =
        [Bench, ChestPress, Pushdown, Lateral, Pulldown, Row, LegPress];

    private sealed record Plan(DemoTemplate Template, double StartE1Rm, double GymBFactor, double Increment);

    public static IReadOnlyList<WorkoutData> Generate(DateTimeOffset now, int seed = 42)
    {
        var rng = new Random(seed);
        var start = now.Date.AddDays(-300);
        var gymChange = now.Date.AddDays(-120);

        var push = new[]
        {
            new Plan(Bench, 80, 1.0, 2.5),
            new Plan(ChestPress, 75, 0.72, 5),
            new Plan(Pushdown, 48, 0.62, 2.5),
            new Plan(Lateral, 30, 1.0, 2.5),
        };
        var pull = new[]
        {
            new Plan(Pulldown, 70, 0.75, 5),
            new Plan(Row, 72, 1.0, 5),
        };
        var legs = new[] { new Plan(LegPress, 170, 1.35, 10) };
        var days = new[] { ("Push Day", push), ("Pull Day", pull), ("Leg Day", legs) };

        var workouts = new List<WorkoutData>();
        var rowToggle = 0;
        var pushdownAtGymB = 0;
        var n = 0;
        for (var day = start; day <= now.Date.AddDays(-1); day = day.AddDays(1))
        {
            // Mon / Wed / Fri, skipping roughly one session in ten.
            if (day.DayOfWeek is not (DayOfWeek.Monday or DayOfWeek.Wednesday or DayOfWeek.Friday)) continue;
            if (rng.NextDouble() < 0.1) continue;

            var (title, plans) = days[n % days.Length];
            n++;
            var startTime = new DateTimeOffset(day.AddHours(18).AddMinutes(rng.Next(0, 50)), TimeSpan.Zero);
            var atGymB = day >= gymChange;
            var weeks = (day - start).TotalDays / 7.0;

            var exercises = new List<ExerciseData>();
            for (var i = 0; i < plans.Length; i++)
            {
                var plan = plans[i];
                var factor = atGymB ? plan.GymBFactor : 1.0;
                var notes = new List<string>();

                if (atGymB && plan.Template == Row)
                {
                    // Two rowing stations at the new gym, used in an irregular alternation.
                    rowToggle++;
                    var useSecond = rowToggle % 3 != 0 ? rowToggle % 2 == 0 : rng.NextDouble() < 0.5;
                    factor = useSecond ? 0.7 : 1.0;
                }

                if (atGymB && plan.Template == Pushdown)
                {
                    pushdownAtGymB++;
                    if (pushdownAtGymB is 2 or 5) notes.Add("New gym, felt the stack is way heavier #brand:matrix");
                    else if (pushdownAtGymB == 8) notes.Add("#brand:matrx");
                    else if (pushdownAtGymB == 11) notes.Add("Rope attachment #brand:matrix");
                }
                else if (rng.NextDouble() < 0.08)
                {
                    notes.Add(rng.NextDouble() < 0.5 ? "Felt strong today" : "Short rest, focus on form");
                }

                var strength = plan.StartE1Rm * (1 + 0.004 * weeks) * (1 + (rng.NextDouble() - 0.5) * 0.05);
                exercises.Add(new ExerciseData(i, plan.Template.Id, plan.Template.Title, notes,
                    BuildSets(strength * factor, plan.Increment, rng)));
            }

            var id = $"demo-{day:yyyyMMdd}";
            workouts.Add(new WorkoutData(id, title, startTime, startTime.AddHours(1), exercises));
        }
        return workouts;
    }

    private static IReadOnlyList<SetData> BuildSets(double e1Rm, double increment, Random rng)
    {
        var sets = new List<SetData>();
        var reps = rng.Next(8, 13);
        var working = Math.Max(increment, Math.Round(e1Rm / (1 + reps / 30.0) / increment) * increment);
        sets.Add(new SetData("warmup", Math.Max(increment, Math.Round(working * 0.5 / increment) * increment), 12));
        for (var s = 0; s < 3; s++)
            sets.Add(new SetData("normal", working, Math.Max(5, reps - s)));
        return sets;
    }
}
