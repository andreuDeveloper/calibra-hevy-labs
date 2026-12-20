namespace Calibra.Infrastructure.Hevy;

public class HevyOptions
{
    public const string Section = "Hevy";

    /// <summary>OAuth client ID from developers.hevy.com/apps.</summary>
    public string? ClientId { get; set; }

    /// <summary>OAuth client secret. Keep it in user-secrets or an environment variable, never in the repo.</summary>
    public string? ClientSecret { get; set; }

    /// <summary>Optional fixed redirect URI. When empty it is built from the request: {scheme}://{host}/auth/callback.</summary>
    public string? RedirectUri { get; set; }

    public string AuthorizeUrl { get; set; } = "https://hevy.com/oauth/authorize";
    public string TokenUrl { get; set; } = "https://hevy.com/api/token";
    public string ApiBaseUrl { get; set; } = "https://api.hevyapp.com";

    /// <summary>Minutes between scheduled syncs of every connected user (webhooks cover new workouts in between).</summary>
    public int SyncIntervalMinutes { get; set; } = 30;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(ClientId) && !string.IsNullOrWhiteSpace(ClientSecret);
}
