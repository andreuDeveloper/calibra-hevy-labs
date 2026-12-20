using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Calibra.Infrastructure.Data;
using Calibra.Infrastructure.Hevy;
using Calibra.Infrastructure.Sync;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Calibra.Web;

public static class WebhookEndpoints
{
    /// <summary>
    /// Hevy POSTs here when a connected user saves a new workout. The body is signed with HMAC-SHA256
    /// using the client secret. Reply 200 quickly and sync in the background; duplicates are harmless.
    /// </summary>
    public static void MapWebhookEndpoints(this WebApplication app)
    {
        app.MapPost("/webhooks/hevy", async (HttpContext ctx, IOptions<HevyOptions> opt, CalibraDbContext db, SyncQueue queue) =>
        {
            var secret = opt.Value.ClientSecret;
            if (string.IsNullOrEmpty(secret)) return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);

            using var ms = new MemoryStream();
            await ctx.Request.Body.CopyToAsync(ms, ctx.RequestAborted);
            var raw = ms.ToArray();

            var expected = "sha256=" + Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), raw));
            var received = ctx.Request.Headers["Hevy-Signature"].ToString();
            if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(received)))
                return Results.Unauthorized();

            JsonNode? body;
            try { body = JsonNode.Parse(raw); }
            catch { return Results.BadRequest(); }

            var hevyUserId = HevyJson.Str(body?["userId"]);
            if (hevyUserId is not null)
            {
                var userId = await db.Users.Where(u => u.HevyUserId == hevyUserId).Select(u => (Guid?)u.Id).FirstOrDefaultAsync(ctx.RequestAborted);
                if (userId is { } id) queue.Enqueue(id);
            }
            return Results.Ok();
        });
    }
}
