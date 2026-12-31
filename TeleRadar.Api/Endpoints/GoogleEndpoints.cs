using System.Security.Claims;
using TeleRadar.Data.Entities;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;

namespace TeleRadar.Api.Endpoints;

/// <summary>
/// Signing in on the website with a Google account. The first time, it also creates the account here. Needs
/// <c>Google:ClientId</c> and <c>Google:ClientSecret</c> in the settings.
/// </summary>
public static class GoogleEndpoints
{
    // "~" is the folder that the app is published in, such as /TeleRadarApi.
    private const string FailedPage = "~/logowanie?blad=google";
    private const string NotSetUpPage = "~/logowanie?blad=google-brak";
    private const string FinishPath = "/api/auth/google/finish";

    public static void AddGoogleLogin(this IServiceCollection services, IConfiguration configuration)
    {
        var clientId = configuration["Google:ClientId"];
        var clientSecret = configuration["Google:ClientSecret"];
        if (string.IsNullOrWhiteSpace(clientId) || string.IsNullOrWhiteSpace(clientSecret)) return;

        services.AddAuthentication().AddGoogle(options =>
        {
            options.ClientId = clientId;
            options.ClientSecret = clientSecret;
            options.SignInScheme = IdentityConstants.ExternalScheme;
            // This address must also be registered in Google Cloud Console.
            options.CallbackPath = "/api/auth/google/callback";
            // The defaults need HTTPS, which there is none of during development.
            options.CorrelationCookie.SameSite = SameSiteMode.Lax;
            options.CorrelationCookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
            // For example, the person cancelled.
            options.Events.OnRemoteFailure = context =>
            {
                context.Response.Redirect(context.Request.PathBase + FailedPage[1..]);
                context.HandleResponse();
                return Task.CompletedTask;
            };
        });
    }

    public static void MapGoogleEndpoints(this IEndpointRouteBuilder app)
    {
        var google = app.MapGroup("/api/auth/google").RequireRateLimiting(AuthEndpoints.RateLimit);

        google.MapGet("/", async Task<Results<ChallengeHttpResult, RedirectHttpResult>> (
            HttpContext http, SignInManager<Account> signIn, IAuthenticationSchemeProvider schemes) =>
        {
            const string scheme = GoogleDefaults.AuthenticationScheme;
            if (await schemes.GetSchemeAsync(scheme) is null) return TypedResults.Redirect(NotSetUpPage);

            var properties = signIn.ConfigureExternalAuthenticationProperties(scheme, http.Request.PathBase + FinishPath);
            // Lets people choose the account each time, instead of taking the last one.
            properties.SetParameter("prompt", "select_account");
            return TypedResults.Challenge(properties, [scheme]);
        });

        // Google's answer is already checked here, and waits in a short-lived cookie.
        google.MapGet("/finish", async (
            HttpContext http, SignInManager<Account> signIn, UserManager<Account> accounts, TimeProvider clock) =>
        {
            var info = await signIn.GetExternalLoginInfoAsync();
            await http.SignOutAsync(IdentityConstants.ExternalScheme);
            if (info is null) return TypedResults.Redirect(FailedPage);

            var account = await accounts.FindByLoginAsync(info.LoginProvider, info.ProviderKey)
                ?? await CreateAsync(accounts, info, clock);
            if (account is null) return TypedResults.Redirect(FailedPage);

            signIn.AuthenticationScheme = IdentityConstants.ApplicationScheme;
            await signIn.SignInAsync(account, isPersistent: true);
            return TypedResults.Redirect("~/");
        });
    }

    private static async Task<Account?> CreateAsync(UserManager<Account> accounts, ExternalLoginInfo info, TimeProvider clock)
    {
        // An account with this login may exist already. It is not joined with the Google one, because anyone could have
        // registered it with somebody else's address.
        var email = info.Principal.FindFirstValue(ClaimTypes.Email);
        foreach (var login in new[] { email, $"google-{Guid.NewGuid():N}"[..15] })
        {
            if (login is null) continue;
            var account = new Account { UserName = login, User = new User { CreatedAt = clock.GetUtcNow().UtcDateTime } };
            if (!(await accounts.CreateAsync(account)).Succeeded) continue;
            return (await accounts.AddLoginAsync(account, info)).Succeeded ? account : null;
        }
        return null;
    }
}
