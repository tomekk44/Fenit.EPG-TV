using EPG4All.Api.Data;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace EPG4All.Api.Endpoints;

public static class AuthEndpoints
{
    public const string RateLimit = "auth";

    public static void MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var auth = app.MapGroup("/api/auth").RequireRateLimiting(RateLimit);

        auth.MapPost("/register", async Task<Results<NoContent, ValidationProblem>> (
            Credentials credentials, UserManager<User> users, TimeProvider clock) =>
        {
            var user = new User { UserName = credentials.Login, CreatedAt = clock.GetUtcNow().UtcDateTime };
            var result = await users.CreateAsync(user, credentials.Password);
            return result.Succeeded
                ? TypedResults.NoContent()
                : TypedResults.ValidationProblem(result.Errors
                    .GroupBy(e => e.Code, e => e.Description)
                    .ToDictionary(g => g.Key, g => g.ToArray()));
        });

        // The mobile app gets a token in the response. The website asks for a cookie, which scripts cannot read.
        auth.MapPost("/login", async Task<Results<EmptyHttpResult, ProblemHttpResult>> (
            Credentials credentials, bool? useCookie, SignInManager<User> signIn) =>
        {
            signIn.AuthenticationScheme = useCookie == true
                ? IdentityConstants.ApplicationScheme
                : IdentityConstants.BearerScheme;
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
            RefreshRequest request, SignInManager<User> signIn, IOptionsMonitor<BearerTokenOptions> tokenOptions,
            TimeProvider clock) =>
        {
            var ticket = tokenOptions.Get(IdentityConstants.BearerScheme).RefreshTokenProtector.Unprotect(request.RefreshToken);
            if (ticket?.Properties.ExpiresUtc is not { } expires || clock.GetUtcNow() >= expires
                || await signIn.ValidateSecurityStampAsync(ticket.Principal) is not { } user)
            {
                return TypedResults.Unauthorized();
            }

            return TypedResults.SignIn(await signIn.CreateUserPrincipalAsync(user),
                authenticationScheme: IdentityConstants.BearerScheme);
        });

        // Ends a cookie login. The mobile app just forgets its token.
        auth.MapPost("/logout", () =>
            TypedResults.SignOut(authenticationSchemes: [IdentityConstants.ApplicationScheme]));
    }
}

public sealed record Credentials(string Login, string Password);

public sealed record RefreshRequest(string RefreshToken);
