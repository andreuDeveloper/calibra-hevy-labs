using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Calibra.Core.Model;

namespace Calibra.Infrastructure.Hevy;

/// <summary>
/// Converts between Hevy's workout JSON and Calibra's read model, and builds the PUT body that
/// changes one exercise's notes while copying everything else back unchanged.
/// </summary>
public static class HevyJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    public static WorkoutData ToWorkout(JsonObject w)
    {
        var exercises = new List<ExerciseData>();
        if (w["exercises"] is JsonArray arr)
        {
            var position = 0;
            foreach (var node in arr)
            {
                if (node is not JsonObject e) { position++; continue; }
                var index = e["index"] is JsonValue iv && iv.TryGetValue<double>(out var d) ? (int)d : position;
                var sets = new List<SetData>();
                if (e["sets"] is JsonArray setArr)
                    foreach (var sn in setArr.OfType<JsonObject>())
                        sets.Add(new SetData(Str(sn["type"]) ?? "normal", Num(sn["weight_kg"]), (int?)Num(sn["reps"])));
                exercises.Add(new ExerciseData(index, Str(e["exercise_template_id"]) ?? "", Str(e["title"]) ?? "",
                    NotesOf(e), sets));
                position++;
            }
        }

        return new WorkoutData(
            Str(w["id"]) ?? "",
            Str(w["title"]) ?? "",
            Date(w["start_time"]) ?? DateTimeOffset.MinValue,
            Date(w["updated_at"]) ?? Date(w["start_time"]) ?? DateTimeOffset.MinValue,
            exercises);
    }

    /// <summary>An exercise's notes: the pinned_notes contents, or the deprecated single "notes" string.</summary>
    public static List<string> NotesOf(JsonObject exercise)
    {
        if (exercise["pinned_notes"] is JsonArray pinned)
            return pinned.OfType<JsonObject>().Select(n => Str(n["content"]) ?? "").Where(s => s.Length > 0).ToList();
        var single = Str(exercise["notes"]);
        return string.IsNullOrEmpty(single) ? [] : [single];
    }

    public static JsonObject? ExerciseAt(JsonObject workout, int exerciseIndex)
    {
        if (workout["exercises"] is not JsonArray arr) return null;
        var position = 0;
        foreach (var node in arr)
        {
            if (node is JsonObject e)
            {
                var index = e["index"] is JsonValue iv && iv.TryGetValue<double>(out var d) ? (int)d : position;
                if (index == exerciseIndex) return e;
            }
            position++;
        }
        return null;
    }

    public static bool HasMedia(JsonObject workout) => workout["media"] is JsonArray m && m.Count > 0;

    /// <summary>Hevy's GET does not document is_private. True when the response does not say.</summary>
    public static bool PrivacyUnknown(JsonObject workout) => workout["is_private"] is not JsonValue;

    private static readonly string[] SetFields =
        ["type", "weight_kg", "reps", "distance_meters", "duration_seconds", "custom_metric", "rpe"];

    /// <summary>
    /// Builds the body for PUT /v1/workouts/{id}: the whole workout as it is now, with the notes of
    /// exercise <paramref name="exerciseIndex"/> replaced by <paramref name="newNotes"/>.
    /// Every other exercise keeps its notes, sets and superset exactly as they were.
    /// </summary>
    public static JsonObject BuildPutBody(JsonObject workout, int exerciseIndex, IReadOnlyList<string> newNotes) =>
        BuildPutBody(workout, new Dictionary<int, IReadOnlyList<string>> { [exerciseIndex] = newNotes });

    /// <summary>Same as above for several exercises of one workout at once.</summary>
    public static JsonObject BuildPutBody(JsonObject workout, IReadOnlyDictionary<int, IReadOnlyList<string>> newNotes)
    {
        var exercises = new JsonArray();
        if (workout["exercises"] is JsonArray arr)
        {
            var ordered = arr.OfType<JsonObject>()
                .Select((e, pos) => (e, index: e["index"] is JsonValue iv && iv.TryGetValue<double>(out var d) ? (int)d : pos))
                .OrderBy(x => x.index);
            foreach (var (e, index) in ordered)
            {
                var notes = newNotes.TryGetValue(index, out var replaced) ? replaced : NotesOf(e);
                var sets = new JsonArray();
                if (e["sets"] is JsonArray setArr)
                {
                    var orderedSets = setArr.OfType<JsonObject>()
                        .Select((s, pos) => (s, i: s["index"] is JsonValue sv && sv.TryGetValue<double>(out var sd) ? sd : pos))
                        .OrderBy(x => x.i);
                    foreach (var (s, _) in orderedSets)
                    {
                        var copy = new JsonObject();
                        foreach (var f in SetFields)
                            copy[f] = s[f]?.DeepClone();
                        // reps is an integer in the PUT schema but a number in GET responses.
                        if (Num(s["reps"]) is { } reps) copy["reps"] = (int)Math.Round(reps);
                        sets.Add(copy);
                    }
                }

                var ex = new JsonObject
                {
                    ["exercise_template_id"] = Str(e["exercise_template_id"]),
                    ["superset_id"] = Num(e["superset_id"]) is { } ss ? (int)ss : null,
                    ["pinned_notes"] = new JsonArray(notes.Select(n => (JsonNode)new JsonObject { ["content"] = n }).ToArray()),
                    ["sets"] = sets,
                };
                exercises.Add(ex);
            }
        }

        var body = new JsonObject
        {
            ["title"] = Str(workout["title"]),
            ["description"] = workout["description"]?.DeepClone(),
            ["start_time"] = Str(workout["start_time"]),
            ["end_time"] = Str(workout["end_time"]),
            ["exercises"] = exercises,
        };
        if (workout["is_private"] is JsonValue priv) body["is_private"] = priv.DeepClone();
        return new JsonObject { ["workout"] = body };
    }

    public static string? Str(JsonNode? n) =>
        n is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    public static double? Num(JsonNode? n)
    {
        if (n is not JsonValue v) return null;
        if (v.TryGetValue<double>(out var d)) return d;
        if (v.TryGetValue<string>(out var s) && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) return d;
        return null;
    }

    public static DateTimeOffset? Date(JsonNode? n) =>
        Str(n) is { } s && DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var d) ? d : null;

    /// <summary>Hevy-shaped JSON for a demo workout.</summary>
    public static JsonObject FromWorkout(WorkoutData w, DateTimeOffset end)
    {
        var exercises = new JsonArray();
        foreach (var e in w.Exercises)
        {
            var sets = new JsonArray();
            var i = 0;
            foreach (var s in e.Sets)
                sets.Add(new JsonObject
                {
                    ["index"] = i++, ["type"] = s.Type, ["weight_kg"] = s.WeightKg, ["reps"] = s.Reps,
                    ["distance_meters"] = null, ["duration_seconds"] = null, ["rpe"] = null, ["custom_metric"] = null,
                });
            exercises.Add(new JsonObject
            {
                ["index"] = e.Index,
                ["title"] = e.Title,
                ["notes"] = string.Join("\n", e.Notes),
                ["pinned_notes"] = new JsonArray(e.Notes.Select(n => (JsonNode)new JsonObject
                {
                    ["id"] = Guid.NewGuid().ToString(), ["content"] = n, ["created_at"] = w.StartTime.ToString("O"),
                }).ToArray()),
                ["exercise_template_id"] = e.TemplateId,
                ["superset_id"] = null,
                ["sets"] = sets,
            });
        }
        return new JsonObject
        {
            ["id"] = w.Id,
            ["title"] = w.Title,
            ["routine_id"] = null,
            ["description"] = null,
            ["start_time"] = w.StartTime.ToString("O"),
            ["end_time"] = end.ToString("O"),
            ["updated_at"] = w.UpdatedAt.ToString("O"),
            ["created_at"] = w.StartTime.ToString("O"),
            ["is_private"] = false,
            ["media"] = new JsonArray(),
            ["exercises"] = exercises,
        };
    }
}
