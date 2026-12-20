using System.Security.Claims;
using System.Security.Cryptography;
using Calibra.Infrastructure.Data;
using Calibra.Infrastructure.Hevy;
using Calibra.Infrastructure.Services;
using Calibra.Infrastructure.Sync;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Calibra.Web;

public static class AuthEndpoints
{
    private const string StateCookie = "calibra_oauth_state";

    public static void MapAuthEndpoints(this WebApplication app)
    {
        // Step 1: send the user to Hevy with a random state stored in a protected, short-lived cookie.
        app.MapGet("/auth/login", (HttpContext ctx, HevyAuthService auth, IOptions<HevyOptions> opt, IDataProtectionProvider dp) =>
        {
            if (!opt.Value.IsConfigured) return Results.Redirect("/?error=not_configured");

            var state = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
            ctx.Response.Cookies.Append(StateCookie, dp.CreateProtector("oauth-state").Protect(state), new CookieOptions
            {
                HttpOnly = true,
                SameSite = SameSiteMode.Lax,
                Secure = ctx.Request.IsHttps,
                MaxAge = TimeSpan.FromMinutes(10),
            });
            return Results.Redirect(auth.BuildAuthorizeUrl(RedirectUri(ctx, opt.Value), state));
        });

        // Step 2: Hevy sends the user back with a one-time code; exchange it on the server.
        app.MapGet("/auth/callback", async (
            HttpContext ctx, string? code, string? state, string? error,
            HevyAuthService auth, CalibraDbContext db, SyncQueue queue, IDataProtectionProvider dp,
            ILogger<HevyAuthService> log) =>
        {
            var stored = ctx.Request.Cookies[StateCookie];
            ctx.Response.Cookies.Delete(StateCookie);

            if (error is not null) return Results.Redirect("/?error=" + Uri.EscapeDataString(error));
            if (string.IsNullOrEmpty(code) || string.IsNullOrEmpty(state) || stored is null)
                return Results.Redirect("/?error=invalid_request");

            string expected;
            try { expected = dp.CreateProtector("oauth-state").Unprotect(stored); }
            catch { return Results.Redirect("/?error=invalid_state"); }
            if (!CryptographicOperations.FixedTimeEquals(System.Text.Encoding.UTF8.GetBytes(expected), System.Text.Encoding.UTF8.GetBytes(state)))
                return Results.Redirect("/?error=invalid_state");

            TokenResponse tokens;
            try { tokens = await auth.ExchangeCodeAsync(code, ctx.RequestAborted); }
            catch (Exception ex) when (ex is HevyAuthException or HttpRequestException)
            {
                log.LogWarning(ex, "Code exchange failed");
                return Results.Redirect("/?error=token_exchange");
            }

            var hevyId = tokens.UserId ?? throw new InvalidOperationException("Token response without user_id.");
            var user = await db.Users.FirstOrDefaultAsync(u => u.HevyUserId == hevyId, ctx.RequestAborted);
            if (user is null)
            {
                user = new AppUser { Id = Guid.NewGuid(), HevyUserId = hevyId, CreatedAt = DateTimeOffset.UtcNow };
                db.Users.Add(user);
            }
            user.Username = tokens.Username ?? user.Username;
            user.ProfilePic = tokens.ProfilePic;
            user.LastSyncError = null;
            auth.StoreTokens(user, tokens);
            await db.SaveChangesAsync(ctx.RequestAborted);

            await SignInAsync(ctx, user);
            queue.Enqueue(user.Id);
            return Results.Redirect("/");
        });

        app.MapPost("/api/demo", async (HttpContext ctx, DemoSeeder seeder) =>
        {
            var user = await seeder.CreateAsync(ctx.RequestAborted);
            await SignInAsync(ctx, user);
            return Results.Ok();
        });

        app.MapPost("/api/logout", async (HttpContext ctx) =>
        {
            await ctx.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return Results.Ok();
        });

        // Disconnect Hevy and delete everything Calibra stored about the user.
        app.MapDelete("/api/account", async (HttpContext ctx, CalibraDbContext db) =>
        {
            var user = await ctx.CurrentAsync(db);
            if (user is not null)
            {
                db.Users.Remove(user);
                await db.SaveChangesAsync(ctx.RequestAborted);
            }
            await ctx.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return Results.Ok();
        }).RequireAuthorization();
    }

    private static string RedirectUri(HttpContext ctx, HevyOptions opt) =>
        !string.IsNullOrWhiteSpace(opt.RedirectUri)
            ? opt.RedirectUri!
            : $"{ctx.Request.Scheme}://{ctx.Request.Host}/auth/callback";

    private static Task SignInAsync(HttpContext ctx, AppUser user)
    {
        var identity = new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()), new Claim(ClaimTypes.Name, user.Username)],
            CookieAuthenticationDefaults.AuthenticationScheme);
        return ctx.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity));
    }
}
