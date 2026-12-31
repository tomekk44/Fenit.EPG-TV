using TeleRadar.Data.Entities;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace TeleRadar.Api.Endpoints;

public static class AuthEndpoints
{
    public const string RateLimit = "auth";

    public static void MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var auth = app.MapGroup("/api/auth").RequireRateLimiting(RateLimit);

        auth.MapPost("/register", async Task<Results<NoContent, ValidationProblem>> (
            Credentials credentials, UserManager<Account> accounts, TimeProvider clock) =>
        {
            var result = await RegisterAsync(accounts, credentials, clock);
            return result.Succeeded
                ? TypedResults.NoContent()
                : TypedResults.ValidationProblem(result.Errors
                    .GroupBy(e => e.Code, e => e.Description)
                    .ToDictionary(g => g.Key, g => g.ToArray()));
        });

        // The mobile app gets a token in the response. The website asks for a cookie, which scripts cannot read.
        auth.MapPost("/login", async Task<Results<EmptyHttpResult, ProblemHttpResult>> (
            Credentials credentials, bool? useCookie, SignInManager<Account> signIn) =>
        {
            signIn.AuthenticationScheme = SchemeFor(useCookie);
            var result = await signIn.PasswordSignInAsync(
                credentials.Login, credentials.Password, isPersistent: true, lockoutOnFailure: true);
            // On success, signing in has already written the token or the cookie.
            return result.Succeeded
                ? TypedResults.Empty
                : TypedResults.Problem(result.IsLockedOut
                    ? "Too many failed attempts. Try again in a few minutes."
                    : "Wrong login or password.", statusCode: 401);
        });

        auth.MapPost("/refresh", async Task<Results<SignInHttpResult, UnauthorizedHttpResult>> (
            RefreshRequest request, SignInManager<Account> signIn, IOptionsMonitor<BearerTokenOptions> tokenOptions,
            TimeProvider clock) =>
        {
            var ticket = tokenOptions.Get(IdentityConstants.BearerScheme).RefreshTokenProtector.Unprotect(request.RefreshToken);
            if (ticket?.Properties.ExpiresUtc is not { } expires || clock.GetUtcNow() >= expires
                || await signIn.ValidateSecurityStampAsync(ticket.Principal) is not { } account)
            {
                return TypedResults.Unauthorized();
            }

            return TypedResults.SignIn(await signIn.CreateUserPrincipalAsync(account),
                authenticationScheme: IdentityConstants.BearerScheme);
        });

        // Ends a cookie login. The mobile app just forgets its token.
        auth.MapPost("/logout", () =>
            TypedResults.SignOut(authenticationSchemes: [IdentityConstants.ApplicationScheme]));
    }

    public static Task<IdentityResult> RegisterAsync(
        UserManager<Account> accounts, Credentials credentials, TimeProvider clock)
    {
        var account = new Account
        {
            UserName = credentials.Login,
            User = new User { CreatedAt = clock.GetUtcNow().UtcDateTime },
        };
        return accounts.CreateAsync(account, credentials.Password);
    }

    public static string SchemeFor(bool? useCookie) =>
        useCookie == true ? IdentityConstants.ApplicationScheme : IdentityConstants.BearerScheme;
}

public sealed record Credentials(string Login, string Password);

public sealed record RefreshRequest(string RefreshToken);
