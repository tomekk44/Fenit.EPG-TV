using System.Threading.RateLimiting;
using TeleRadar.Api;
using TeleRadar.Api.Endpoints;
using TeleRadar.Api.Guides;
using TeleRadar.Data;
using TeleRadar.Data.Entities;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration.Json;

var builder = WebApplication.CreateBuilder(args);
var services = builder.Services;

if (builder.Environment.IsDevelopment())
{
    // Holds this computer's database login and password, and is not in git. Goes right after the other appsettings
    // files, so that environment variables and test settings still take precedence.
    var sources = builder.Configuration.Sources;
    var lastJson = sources.OfType<JsonConfigurationSource>().Last();
    var local = new JsonConfigurationSource { Path = "appsettings.Local.json", Optional = true, ReloadOnChange = true };
    sources.Insert(sources.IndexOf(lastJson) + 1, local);
}

services.Configure<EpgOptions>(builder.Configuration.GetSection("Epg"));
services.AddSingleton(TimeProvider.System);
services.AddSingleton<GuideStore>();
services.AddHttpClient(nameof(GuideRefreshService));
services.AddSingleton<GuideRefreshService>();

services.AddDatabase();
services.AddDataProtection().SetApplicationName("TeleRadar").PersistKeysToDbContext<AppDbContext>();
services.AddIdentityApiEndpoints<Account>(options =>
{
    options.Stores.SchemaVersion = IdentitySchemaVersions.Version2;
    // Length matters more than the mix of characters.
    options.Password.RequiredLength = 8;
    options.Password.RequireDigit = false;
    options.Password.RequireLowercase = false;
    options.Password.RequireUppercase = false;
    options.Password.RequireNonAlphanumeric = false;
}).AddEntityFrameworkStores<AppDbContext>();
services.AddGoogleLogin(builder.Configuration);
services.AddAuthorization();

services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy(AuthEndpoints.RateLimit, context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress,
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1) }));
    // A separate limit, so that refreshing the guide does not use up the login attempts.
    options.AddPolicy(GuideEndpoints.RefreshRateLimit, context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress,
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1) }));
});

services.AddProblemDetails();
// In Development, a wrong parameter would otherwise be reported as a server error.
services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = false);
services.ConfigureHttpJsonOptions(options =>
{
    // A missing or null login or password is a bad request.
    options.SerializerOptions.RespectNullableAnnotations = true;
    options.SerializerOptions.RespectRequiredConstructorParameters = true;
});
services.AddResponseCompression(options => options.EnableForHttps = true);

var app = builder.Build();

// Creates or updates the tables. Fine for a single server; several would need a separate step.
await using (var scope = app.Services.CreateAsyncScope())
{
    await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
    if (app.Environment.IsDevelopment()) await TestUser.CreateAsync(scope.ServiceProvider);
}

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseResponseCompression();
// The website, built from TeleRadar.Web. It is there only in a published app.
app.UseDefaultFiles();
app.UseStaticFiles(new StaticFileOptions
{
    // Files in "assets" have a hash of their content in the name. Others, such as index.html, must be checked each time.
    OnPrepareResponse = file => file.Context.Response.Headers.CacheControl =
        file.Context.Request.Path.StartsWithSegments("/assets") ? "public, max-age=31536000, immutable" : "no-cache",
});
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapGuideEndpoints();
app.MapAuthEndpoints();
app.MapGoogleEndpoints();
app.MapMeEndpoints();
// Addresses such as /kanal are pages of the website, which reads them itself.
app.MapFallback("/api/{**path}", () => TypedResults.NotFound());
app.MapFallbackToFile("index.html", new StaticFileOptions
{
    OnPrepareResponse = file => file.Context.Response.Headers.CacheControl = "no-cache",
});

app.Run();

public partial class Program;
