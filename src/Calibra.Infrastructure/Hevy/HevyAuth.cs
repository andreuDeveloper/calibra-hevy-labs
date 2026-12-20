using System.Collections.Concurrent;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Calibra.Infrastructure.Data;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Calibra.Infrastructure.Hevy;

public sealed class HevyAuthException(string message) : Exception(message);

public sealed record TokenResponse(
    [property: JsonPropertyName("access_token")] string AccessToken,
    [property: JsonPropertyName("token_type")] string? TokenType,
    [property: JsonPropertyName("expires_in")] int ExpiresIn,
    [property: JsonPropertyName("refresh_token")] string RefreshToken,
    [property: JsonPropertyName("user_id")] string? UserId,
    [property: JsonPropertyName("username")] string? Username,
    [property: JsonPropertyName("profile_pic")] string? ProfilePic);

/// <summary>OAuth flow with Hevy (developers.hevy.com/authentication) and token storage.</summary>
public sealed class HevyAuthService(
    IHttpClientFactory httpFactory,
    IOptions<HevyOptions> options,
    IDataProtectionProvider protection,
    IServiceScopeFactory scopes,
    ILogger<HevyAuthService> log)
{
    private static readonly ConcurrentDictionary<Guid, SemaphoreSlim> Locks = new();
    private readonly IDataProtector _protector = protection.CreateProtector("Calibra.HevyTokens.v1");
    private HevyOptions Opt => options.Value;

    public string BuildAuthorizeUrl(string redirectUri, string state) =>
        $"{Opt.AuthorizeUrl}?client_id={Uri.EscapeDataString(Opt.ClientId!)}" +
        $"&redirect_uri={Uri.EscapeDataString(redirectUri)}&state={Uri.EscapeDataString(state)}";

    public async Task<TokenResponse> ExchangeCodeAsync(string code, CancellationToken ct)
    {
        return await PostTokenAsync(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["code"] = code,
            ["client_id"] = Opt.ClientId!,
            ["client_secret"] = Opt.ClientSecret!,
        }, ct);
    }

    public void StoreTokens(AppUser user, TokenResponse t)
    {
        user.AccessToken = _protector.Protect(t.AccessToken);
        user.RefreshToken = _protector.Protect(t.RefreshToken);
        user.AccessTokenExpiresAt = DateTimeOffset.UtcNow.AddSeconds(Math.Max(60, t.ExpiresIn));
    }

    /// <summary>
    /// A valid access token for the user, refreshing it if needed. Refresh tokens are single use,
    /// so refreshes for one user are serialised and the new refresh token is saved before use.
    /// </summary>
    public async Task<string> GetAccessTokenAsync(Guid userId, bool forceRefresh, CancellationToken ct)
    {
        var gate = Locks.GetOrAdd(userId, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(ct);
        try
        {
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<CalibraDbContext>();
            var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct)
                       ?? throw new HevyAuthException("User not found.");
            if (user.AccessToken is null || user.RefreshToken is null)
                throw new HevyAuthException("Hevy is not connected.");

            if (!forceRefresh && user.AccessTokenExpiresAt > DateTimeOffset.UtcNow.AddMinutes(2))
                return _protector.Unprotect(user.AccessToken);

            TokenResponse fresh;
            try
            {
                fresh = await PostTokenAsync(new Dictionary<string, string>
                {
                    ["grant_type"] = "refresh_token",
                    ["refresh_token"] = _protector.Unprotect(user.RefreshToken),
                    ["client_id"] = Opt.ClientId!,
                    ["client_secret"] = Opt.ClientSecret!,
                }, ct);
            }
            catch (HevyAuthException)
            {
                // The refresh token was rejected: the user must sign in again.
                user.AccessToken = null;
                user.RefreshToken = null;
                user.LastSyncError = "Hevy disconnected. Sign in again.";
                await db.SaveChangesAsync(ct);
                throw;
            }

            StoreTokens(user, fresh);
            await db.SaveChangesAsync(ct);
            return fresh.AccessToken;
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<TokenResponse> PostTokenAsync(Dictionary<string, string> form, CancellationToken ct)
    {
        var http = httpFactory.CreateClient("hevy-auth");
        using var resp = await http.PostAsync(Opt.TokenUrl, new FormUrlEncodedContent(form), ct);
        if (!resp.IsSuccessStatusCode)
        {
            var status = (int)resp.StatusCode;
            log.LogWarning("Hevy token request ({Grant}) failed with {Status}", form["grant_type"], status);
            if (status is 400 or 401 or 403)
                throw new HevyAuthException($"Hevy rejected the token request ({status}).");
            throw new HttpRequestException($"Hevy token endpoint returned {status}.");
        }
        return await resp.Content.ReadFromJsonAsync<TokenResponse>(ct)
               ?? throw new HttpRequestException("Empty token response.");
    }
}
