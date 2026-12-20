using System.Text.Json.Nodes;
using Calibra.Infrastructure.Hevy;

namespace Calibra.Core.Tests;

/// <summary>The PUT body replaces the whole workout, so everything but the target notes must survive (README §11.1).</summary>
public class HevyJsonTests
{
    private const string Workout = """
    {
      "id": "w1", "title": "Push 🔥", "routine_id": "r1", "description": "Heavy day",
      "start_time": "2026-12-01T18:00:00Z", "end_time": "2026-12-01T19:05:00Z",
      "updated_at": "2026-12-01T19:06:00Z", "created_at": "2026-12-01T19:06:00Z", "media": [],
      "exercises": [
        { "index": 1, "title": "Triceps Pushdown (Cable)", "exercise_template_id": "T2", "superset_id": 0,
          "notes": "Rope", "pinned_notes": [ { "id": "n2", "content": "Rope", "created_at": "x" } ],
          "sets": [
            { "index": 1, "type": "normal", "weight_kg": 25, "reps": 10, "distance_meters": null, "duration_seconds": null, "rpe": 8.5, "custom_metric": null },
            { "index": 0, "type": "warmup", "weight_kg": 15, "reps": 12, "distance_meters": null, "duration_seconds": null, "rpe": null, "custom_metric": null }
          ] },
        { "index": 0, "title": "Bench Press (Barbell)", "exercise_template_id": "T1", "superset_id": null,
          "notes": "Paused", "pinned_notes": [ { "id": "n1", "content": "Paused", "created_at": "x" } ],
          "sets": [ { "index": 0, "type": "normal", "weight_kg": 100, "reps": 5.0, "distance_meters": null, "duration_seconds": null, "rpe": null, "custom_metric": null } ] }
      ]
    }
    """;

    private static JsonObject Parse() => JsonNode.Parse(Workout)!.AsObject();

    [Fact]
    public void Put_body_changes_only_target_notes()
    {
        var body = HevyJson.BuildPutBody(Parse(), 1, ["Rope #matrix"])["workout"]!.AsObject();

        Assert.Equal("Push 🔥", (string?)body["title"]);
        Assert.Equal("Heavy day", (string?)body["description"]);
        Assert.Equal("2026-12-01T18:00:00Z", (string?)body["start_time"]);
        Assert.Equal("2026-12-01T19:05:00Z", (string?)body["end_time"]);

        var exercises = body["exercises"]!.AsArray();
        Assert.Equal(2, exercises.Count);

        // Ordered by index: bench first, untouched.
        var bench = exercises[0]!.AsObject();
        Assert.Equal("T1", (string?)bench["exercise_template_id"]);
        Assert.Null(bench["superset_id"]);
        Assert.Equal("Paused", (string?)bench["pinned_notes"]![0]!["content"]);
        Assert.Equal(5, (int)bench["sets"]![0]!["reps"]!);

        // Target exercise: new notes, same sets in index order, superset kept.
        var pushdown = exercises[1]!.AsObject();
        Assert.Equal(0, (int)pushdown["superset_id"]!);
        Assert.Equal("Rope #matrix", (string?)pushdown["pinned_notes"]![0]!["content"]);
        var sets = pushdown["sets"]!.AsArray();
        Assert.Equal("warmup", (string?)sets[0]!["type"]);
        Assert.Equal(25, (double)sets[1]!["weight_kg"]!);
        Assert.Equal(8.5, (double)sets[1]!["rpe"]!);
        Assert.Null(sets[0]!["index"]);
    }

    [Fact]
    public void Privacy_is_copied_only_when_known()
    {
        var unknown = Parse();
        Assert.True(HevyJson.PrivacyUnknown(unknown));
        Assert.Null(HevyJson.BuildPutBody(unknown, 0, ["x"])["workout"]!["is_private"]);

        var known = Parse();
        known["is_private"] = true;
        Assert.False(HevyJson.PrivacyUnknown(known));
        Assert.True((bool)HevyJson.BuildPutBody(known, 0, ["x"])["workout"]!["is_private"]!);
    }

    [Fact]
    public void Reads_notes_and_sets()
    {
        var w = HevyJson.ToWorkout(Parse());
        var pushdown = w.Exercises.Single(e => e.Index == 1);
        Assert.Equal(["Rope"], pushdown.Notes);
        Assert.Equal(2, pushdown.Sets.Count);
        Assert.False(HevyJson.HasMedia(Parse()));
    }

    [Fact]
    public void Falls_back_to_single_notes_field()
    {
        var e = new JsonObject { ["notes"] = "#matrix" };
        Assert.Equal(["#matrix"], HevyJson.NotesOf(e));
        Assert.Empty(HevyJson.NotesOf(new JsonObject { ["notes"] = "" }));
    }
}
