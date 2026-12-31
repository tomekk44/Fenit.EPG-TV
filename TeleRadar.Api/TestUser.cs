using TeleRadar.Api.Endpoints;
using TeleRadar.Data.Entities;
using Microsoft.AspNetCore.Identity;

namespace TeleRadar.Api;

/// <summary>An account for trying the app out on a developer's computer.</summary>
public static class TestUser
{
    /// <summary>
    /// Creates the account from <c>TestUser:Login</c> and <c>TestUser:Password</c>. Does nothing when they are not set
    /// or the login is taken.
    /// </summary>
    public static async Task CreateAsync(IServiceProvider services)
    {
        var configuration = services.GetRequiredService<IConfiguration>();
        var login = configuration["TestUser:Login"];
        var password = configuration["TestUser:Password"];
        if (string.IsNullOrWhiteSpace(login) || string.IsNullOrEmpty(password)) return;

        var accounts = services.GetRequiredService<UserManager<Account>>();
        if (await accounts.FindByNameAsync(login) is not null) return;

        var result = await AuthEndpoints.RegisterAsync(
            accounts, new Credentials(login, password), services.GetRequiredService<TimeProvider>());
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(TestUser));
        if (result.Succeeded) logger.LogInformation("Created the test user {Login}", login);
        else logger.LogWarning("The test user {Login} was not created: {Errors}", login, string.Join(", ", result.Errors.Select(e => e.Code)));
    }
}
