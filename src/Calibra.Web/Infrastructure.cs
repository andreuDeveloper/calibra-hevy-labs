using System.Security.Claims;
using Calibra.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Calibra.Web;

/// <summary>
/// Simple CSRF defence for the JSON API: state-changing /api requests must carry a custom header,
/// which a cross-site form or image cannot send. The session cookie is also SameSite=Lax.
/// </summary>
public sealed class CsrfHeaderMiddleware(RequestDelegate next)
{
    public const string Header = "X-Calibra";

    public Task InvokeAsync(HttpContext ctx)
    {
        var method = ctx.Request.Method;
        var safe = HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method);
        if (!safe && ctx.Request.Path.StartsWithSegments("/api") && !ctx.Request.Headers.ContainsKey(Header))
        {
            ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
            return ctx.Response.WriteAsync("Missing X-Calibra header.");
        }
        return next(ctx);
    }
}

public static class UserExtensions
{
    public static Guid? UserId(this ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    /// <summary>The signed-in user, or null if the cookie points to a user that no longer exists (e.g. expired demo).</summary>
    public static async Task<AppUser?> CurrentAsync(this HttpContext ctx, CalibraDbContext db)
    {
        var id = ctx.User.UserId();
        if (id is null) return null;
        return await db.Users.FirstOrDefaultAsync(u => u.Id == id, ctx.RequestAborted);
    }
}
