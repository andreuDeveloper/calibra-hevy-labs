using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using Calibra.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Calibra.Infrastructure.Hevy;

public sealed record Page<T>(int PageCount, IReadOnlyList<T> Items);

public sealed record WorkoutEvents(int PageCount, IReadOnlyList<JsonObject> Updated, IReadOnlyList<string> Deleted);

/// <summary>The Hevy API as one user sees it. Real accounts use <see cref="HevyApiClient"/>, demo accounts <see cref="DemoHevyApi"/>.</summary>
public interface IHevyApi
{
    Task<Page<JsonObject>> GetWorkoutsAsync(int page, CancellationToken ct);
    Task<WorkoutEvents> GetEventsAsync(DateTimeOffset since, int page, CancellationToken ct);
    Task<JsonObject> GetWorkoutAsync(string workoutId, CancellationToken ct);
    Task<JsonObject> PutWorkoutAsync(string workoutId, JsonObject body, CancellationToken ct);
    Task<Page<JsonObject>> GetTemplatesAsync(int page, CancellationToken ct);
}

public interface IHevyApiFactory
{
    IHevyApi For(AppUser user);
}

public sealed class HevyApiFactory(
    IHttpClientFactory http, HevyAuthService auth, RateGate gate, CalibraDbContext db,
    IOptions<HevyOptions> options, ILoggerFactory logs) : IHevyApiFactory
{
    public IHevyApi For(AppUser user) => user.IsDemo
        ? new DemoHevyApi(db, user.Id)
        : new HevyApiClient(http.CreateClient("hevy"), auth, gate, options.Value, user.Id, logs.CreateLogger<HevyApiClient>());
}

/// <summary>
/// Spaces out requests across the whole app. Hevy allows 1,000 requests per 5 minutes per IP address,
/// shared by every user of this server, so stay well below ~3.3 requests per second.
/// </summary>
public sealed class RateGate
{
    private static readonly TimeSpan MinInterval = TimeSpan.FromMilliseconds(350);
    private readonly SemaphoreSlim _lock = new(1, 1);
    private DateTimeOffset _next = DateTimeOffset.MinValue;

    public async Task WaitAsync(CancellationToken ct)
    {
        await _lock.WaitAsync(ct);
        try
        {
            var now = DateTimeOffset.UtcNow;
            if (_next > now) await Task.Delay(_next - now, ct);
            _next = DateTimeOffset.UtcNow + MinInterval;
        }
        finally
        {
            _lock.Release();
        }
    }
}

public sealed class HevyApiException(HttpStatusCode status, string message) : Exception(message)
{
    public HttpStatusCode Status { get; } = status;
}

public sealed class HevyApiClient(
    HttpClient http, HevyAuthService auth, RateGate gate, HevyOptions options, Guid userId, ILogger log) : IHevyApi
{
    public async Task<Page<JsonObject>> GetWorkoutsAsync(int page, CancellationToken ct)
    {
        var json = await SendAsync(HttpMethod.Get, $"/v1/workouts?page={page}&pageSize=10", null, ct);
        return new Page<JsonObject>(PageCount(json), Objects(json?["workouts"]));
    }

    public async Task<WorkoutEvents> GetEventsAsync(DateTimeOffset since, int page, CancellationToken ct)
    {
        var s = Uri.EscapeDataString(since.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture));
        var json = await SendAsync(HttpMethod.Get, $"/v1/workouts/events?page={page}&pageSize=10&since={s}", null, ct);
        var updated = new List<JsonObject>();
        var deleted = new List<string>();
        foreach (var ev in Objects(json?["events"]))
        {
            var type = HevyJson.Str(ev["type"]);
            if (type == "updated" && ev["workout"] is JsonObject w) updated.Add(w);
            else if (type == "deleted" && HevyJson.Str(ev["id"]) is { } id) deleted.Add(id);
        }
        return new WorkoutEvents(PageCount(json), updated, deleted);
    }

    public async Task<JsonObject> GetWorkoutAsync(string workoutId, CancellationToken ct)
    {
        var json = await SendAsync(HttpMethod.Get, $"/v1/workouts/{Uri.EscapeDataString(workoutId)}", null, ct);
        return Unwrap(json) ?? throw new HevyApiException(HttpStatusCode.NotFound, "Workout not found.");
    }

    public async Task<JsonObject> PutWorkoutAsync(string workoutId, JsonObject body, CancellationToken ct)
    {
        var json = await SendAsync(HttpMethod.Put, $"/v1/workouts/{Uri.EscapeDataString(workoutId)}", body, ct);
        // Some Hevy responses wrap the workout ({"workout": ...} or {"workout": [ ... ]}); accept all shapes.
        return Unwrap(json) ?? await GetWorkoutAsync(workoutId, ct);
    }

    public async Task<Page<JsonObject>> GetTemplatesAsync(int page, CancellationToken ct)
    {
        var json = await SendAsync(HttpMethod.Get, $"/v1/exercise_templates?page={page}&pageSize=100", null, ct);
        return new Page<JsonObject>(PageCount(json), Objects(json?["exercise_templates"]));
    }

    private static JsonObject? Unwrap(JsonNode? json) => json switch
    {
        JsonObject o when o["workout"] is JsonObject w => w,
        JsonObject o when o["workout"] is JsonArray a && a.FirstOrDefault() is JsonObject w => w,
        JsonObject o when o["id"] is not null => o,
        _ => null,
    };

    private static int PageCount(JsonNode? json) =>
        json?["page_count"] is JsonValue v && v.TryGetValue<int>(out var n) ? n : 1;

    private static List<JsonObject> Objects(JsonNode? n) =>
        n is JsonArray a ? a.OfType<JsonObject>().Select(o => (JsonObject)o.DeepClone()).ToList() : [];

    private async Task<JsonNode?> SendAsync(HttpMethod method, string path, JsonObject? body, CancellationToken ct)
    {
        var refreshed = false;
        for (var attempt = 0; ; attempt++)
        {
            await gate.WaitAsync(ct);
            var token = await auth.GetAccessTokenAsync(userId, forceRefresh: false, ct);
            using var req = new HttpRequestMessage(method, options.ApiBaseUrl.TrimEnd('/') + path);
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            if (body is not null)
                req.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");

            using var resp = await http.SendAsync(req, ct);
            if (resp.IsSuccessStatusCode)
            {
                var text = await resp.Content.ReadAsStringAsync(ct);
                return string.IsNullOrWhiteSpace(text) ? null : JsonNode.Parse(text);
            }

            if (resp.StatusCode == HttpStatusCode.Unauthorized && !refreshed)
            {
                refreshed = true;
                await auth.GetAccessTokenAsync(userId, forceRefresh: true, ct);
                continue;
            }

            if (resp.StatusCode == HttpStatusCode.TooManyRequests && attempt < 3)
            {
                // No Retry-After header: wait for the fixed window to move on.
                log.LogWarning("Hevy rate limit hit on {Path}; waiting before retry {Attempt}", path, attempt + 1);
                await Task.Delay(TimeSpan.FromSeconds(30 * (attempt + 1)), ct);
                continue;
            }

            if ((int)resp.StatusCode >= 500 && attempt < 2)
            {
                await Task.Delay(TimeSpan.FromSeconds(2 * (attempt + 1)), ct);
                continue;
            }

            var error = await resp.Content.ReadAsStringAsync(ct);
            throw new HevyApiException(resp.StatusCode,
                $"Hevy {method} {path.Split('?')[0]} returned {(int)resp.StatusCode}: {Truncate(error, 300)}");
        }
    }

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max] + "…";
}

/// <summary>
/// The demo account's "Hevy": the sample workouts stored in Calibra's cache. Writes change that copy,
/// so the whole tag-writing flow can be tried without a Hevy account.
/// </summary>
public sealed class DemoHevyApi(CalibraDbContext db, Guid userId) : IHevyApi
{
    public Task<Page<JsonObject>> GetWorkoutsAsync(int page, CancellationToken ct) =>
        Task.FromResult(new Page<JsonObject>(1, []));

    public Task<WorkoutEvents> GetEventsAsync(DateTimeOffset since, int page, CancellationToken ct) =>
        Task.FromResult(new WorkoutEvents(1, [], []));

    public Task<Page<JsonObject>> GetTemplatesAsync(int page, CancellationToken ct) =>
        Task.FromResult(new Page<JsonObject>(1, []));

    public async Task<JsonObject> GetWorkoutAsync(string workoutId, CancellationToken ct)
    {
        var w = await db.Workouts.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == userId && x.WorkoutId == workoutId, ct)
                ?? throw new HevyApiException(HttpStatusCode.NotFound, "Workout not found.");
        return JsonNode.Parse(w.Json)!.AsObject();
    }

    public async Task<JsonObject> PutWorkoutAsync(string workoutId, JsonObject body, CancellationToken ct)
    {
        var current = await GetWorkoutAsync(workoutId, ct);
        var input = body["workout"]!.AsObject();
        var inputExercises = input["exercises"]!.AsArray().OfType<JsonObject>().ToList();
        var exercises = current["exercises"]!.AsArray().OfType<JsonObject>().OrderBy(e => HevyJson.Num(e["index"])).ToList();
        if (inputExercises.Count != exercises.Count)
            throw new HevyApiException(HttpStatusCode.BadRequest, "Exercise count mismatch.");

        for (var i = 0; i < exercises.Count; i++)
        {
            var notes = inputExercises[i]["pinned_notes"]!.AsArray().OfType<JsonObject>()
                .Select(n => HevyJson.Str(n["content"]) ?? "").ToList();
            exercises[i]["pinned_notes"] = new JsonArray(notes.Select(n => (JsonNode)new JsonObject
            {
                ["id"] = Guid.NewGuid().ToString(), ["content"] = n, ["created_at"] = DateTimeOffset.UtcNow.ToString("O"),
            }).ToArray());
            exercises[i]["notes"] = string.Join("\n", notes);
        }
        current["updated_at"] = DateTimeOffset.UtcNow.ToString("O");
        return current;
    }
}
