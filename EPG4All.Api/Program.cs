using System.Threading.RateLimiting;
using EPG4All.Api.Data;
using EPG4All.Api.Endpoints;
using EPG4All.Api.Guides;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
var services = builder.Services;

services.Configure<EpgOptions>(builder.Configuration.GetSection("Epg"));
services.AddSingleton(TimeProvider.System);
services.AddSingleton<GuideStore>();
services.AddHttpClient(nameof(GuideRefreshService));
services.AddHostedService<GuideRefreshService>();

services.AddDbContext<AppDbContext>((provider, options) =>
{
    var configuration = provider.GetRequiredService<IConfiguration>();
    options.UseSqlServer(
        configuration.GetConnectionString("Default")
            ?? throw new InvalidOperationException("Set ConnectionStrings:Default to the MS SQL database."),
        sql => sql
            .EnableRetryOnFailure()
            .UseCompatibilityLevel(configuration.GetValue("Database:CompatibilityLevel", 110)));
});

services.AddDataProtection().SetApplicationName("EPG4All").PersistKeysToDbContext<AppDbContext>();
services.AddIdentityApiEndpoints<User>(options =>
{
    // Length matters more than the mix of characters.
    options.Password.RequiredLength = 8;
    options.Password.RequireDigit = false;
    options.Password.RequireLowercase = false;
    options.Password.RequireUppercase = false;
    options.Password.RequireNonAlphanumeric = false;
}).AddEntityFrameworkStores<AppDbContext>();
services.AddAuthorization();

services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy(AuthEndpoints.RateLimit, context => RateLimitPartition.GetFixedWindowLimiter(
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
}

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseResponseCompression();
// The website, built from EPG4All.Web. It is there only in a published app.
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
app.MapMeEndpoints();
// Addresses such as /kanal are pages of the website, which reads them itself.
app.MapFallback("/api/{**path}", () => TypedResults.NotFound());
app.MapFallbackToFile("index.html", new StaticFileOptions
{
    OnPrepareResponse = file => file.Context.Response.Headers.CacheControl = "no-cache",
});

app.Run();

public partial class Program;
