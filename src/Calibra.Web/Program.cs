using System.Text.Json.Serialization;
using Calibra.Infrastructure.Data;
using Calibra.Infrastructure.Hevy;
using Calibra.Infrastructure.Services;
using Calibra.Infrastructure.Sync;
using Calibra.Web;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;

// ---------- Database ----------
var usePostgres = (config["Database:Provider"] ?? "sqlite").Equals("postgres", StringComparison.OrdinalIgnoreCase);
var connection = config.GetConnectionString("Default") ?? "Data Source=calibra.db";
if (usePostgres) connection = PostgresConnection.Normalize(connection);
builder.Services.AddDbContext<CalibraDbContext>(o =>
{
    if (usePostgres) o.UseNpgsql(connection);
    else o.UseSqlite(connection);
});

// ---------- Data protection (encrypts Hevy tokens and the auth cookie) ----------
// With Postgres the keys live in the database, so hosts without a persistent disk (Render free) keep them
// across restarts. With SQLite they stay in files next to the database.
var dataProtection = builder.Services.AddDataProtection().SetApplicationName("Calibra");
if (usePostgres) dataProtection.PersistKeysToDbContext<CalibraDbContext>();
else dataProtection.PersistKeysToFileSystem(new DirectoryInfo(
    config["DataProtection:KeysPath"] ?? Path.Combine(builder.Environment.ContentRootPath, "keys")));

// ---------- Auth: cookie session; Hevy OAuth is handled by AuthEndpoints ----------
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(o =>
    {
        o.Cookie.Name = "calibra";
        o.Cookie.HttpOnly = true;
        o.Cookie.SameSite = SameSiteMode.Lax;
        o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        o.ExpireTimeSpan = TimeSpan.FromDays(30);
        o.SlidingExpiration = true;
        o.Events.OnRedirectToLogin = ctx => { ctx.Response.StatusCode = 401; return Task.CompletedTask; };
        o.Events.OnRedirectToAccessDenied = ctx => { ctx.Response.StatusCode = 403; return Task.CompletedTask; };
    });
builder.Services.AddAuthorization();

// ---------- Calibra services ----------
builder.Services.Configure<HevyOptions>(config.GetSection(HevyOptions.Section));
builder.Services.AddHttpClient("hevy", c => c.Timeout = TimeSpan.FromSeconds(30));
builder.Services.AddHttpClient("hevy-auth", c => c.Timeout = TimeSpan.FromSeconds(20));
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<RateGate>();
builder.Services.AddSingleton<HevyAuthService>();
builder.Services.AddSingleton<SyncQueue>();
builder.Services.AddScoped<IHevyApiFactory, HevyApiFactory>();
builder.Services.AddScoped<SyncService>();
builder.Services.AddScoped<AnalysisService>();
builder.Services.AddScoped<TagWriteService>();
builder.Services.AddScoped<DemoSeeder>();
builder.Services.AddHostedService<SyncWorker>();

builder.Services.ConfigureHttpJsonOptions(o =>
{
    o.SerializerOptions.Converters.Add(new JsonStringEnumConverter(System.Text.Json.JsonNamingPolicy.CamelCase));
});
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    // Behind a hosting proxy (Railway, Fly.io, Azure...) so redirect URIs use https and the public host.
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost;
    o.KnownIPNetworks.Clear();
    o.KnownProxies.Clear();
});
builder.Services.AddProblemDetails();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<CalibraDbContext>();
    await db.Database.EnsureCreatedAsync();
}

app.UseForwardedHeaders();
if (!app.Environment.IsDevelopment()) app.UseExceptionHandler();
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<CsrfHeaderMiddleware>();

app.MapAuthEndpoints();
app.MapApiEndpoints();
app.MapWebhookEndpoints();

// Angular client-side routes.
app.MapFallbackToFile("index.html");

app.Run();

public partial class Program;
