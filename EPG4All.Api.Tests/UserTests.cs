using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using EPG4All.Api.Data;
using EPG4All.Api.Endpoints;
using EPG4All.Api.Guides;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EPG4All.Api.Tests;

public sealed class UserTests(TestDatabase database) : ApiTestBase(database)
{
    private const string Password = "dobre haslo";
    private readonly string _login = $"tester{Guid.NewGuid():N}";

    [Fact]
    public async Task Registered_user_logs_in_with_a_token()
    {
        var client = await StartReadyAsync();
        await RegisterAsync(client);

        await LogInAsync(client);

        Assert.Equal(_login, (await client.GetFromJsonAsync<MeResponse>("/api/me"))!.Login);
    }

    [Fact]
    public async Task Registered_user_logs_in_and_out_with_a_cookie()
    {
        var client = await StartReadyAsync();
        await RegisterAsync(client);

        var login = await client.PostAsJsonAsync("/api/auth/login?useCookie=true", new Credentials(_login, Password));
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        Assert.Contains("httponly", login.Headers.GetValues("Set-Cookie").Single(), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/me")).StatusCode);

        await client.PostAsync("/api/auth/logout", null);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/me")).StatusCode);
    }

    [Fact]
    public async Task Password_is_stored_only_as_a_hash()
    {
        var app = Start();
        await RegisterAsync(app.CreateClient());

        using var scope = app.Services.CreateScope();
        var user = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Users.SingleAsync(u => u.UserName == _login);
        Assert.NotNull(user.PasswordHash);
        Assert.DoesNotContain(Password, user.PasswordHash);
    }

    [Fact]
    public async Task Register_rejects_a_taken_login_and_a_short_password()
    {
        var client = await StartReadyAsync();
        await RegisterAsync(client);

        var taken = await client.PostAsJsonAsync("/api/auth/register", new Credentials(_login.ToUpperInvariant(), Password));
        Assert.Equal(HttpStatusCode.BadRequest, taken.StatusCode);
        Assert.Contains("DuplicateUserName", await taken.Content.ReadAsStringAsync());

        var weak = await client.PostAsJsonAsync("/api/auth/register", new Credentials(_login + "2", "krotkie"));
        Assert.Contains("PasswordTooShort", await weak.Content.ReadAsStringAsync());

        var missing = await client.PostAsJsonAsync("/api/auth/register", new { login = _login + "3" });
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
    }

    [Fact]
    public async Task Repeated_wrong_passwords_lock_the_account()
    {
        var client = await StartReadyAsync();
        await RegisterAsync(client);

        for (var i = 0; i < 5; i++)
        {
            var wrong = await client.PostAsJsonAsync("/api/auth/login", new Credentials(_login, "zle haslo"));
            Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        }

        var right = await client.PostAsJsonAsync("/api/auth/login", new Credentials(_login, Password));
        Assert.Equal(HttpStatusCode.Unauthorized, right.StatusCode);
    }

    [Fact]
    public async Task Login_attempts_are_limited()
    {
        var client = await StartReadyAsync();
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 21; i++)
        {
            statuses.Add((await client.PostAsJsonAsync("/api/auth/login", new Credentials("nikt", "zle haslo"))).StatusCode);
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, statuses[^1]);
        Assert.Equal(HttpStatusCode.Unauthorized, statuses[^2]);
    }

    [Fact]
    public async Task Refresh_gives_a_new_token_and_logins_survive_a_restart()
    {
        var client = await StartReadyAsync();
        await RegisterAsync(client);
        var first = await LogInAsync(client);

        var restarted = await StartReadyAsync();
        Use(restarted, first);
        Assert.Equal(HttpStatusCode.OK, (await restarted.GetAsync("/api/me")).StatusCode);

        var refreshed = await restarted.PostAsJsonAsync("/api/auth/refresh", new RefreshRequest(first.RefreshToken));
        Use(restarted, (await refreshed.Content.ReadFromJsonAsync<AccessTokenResponse>())!);
        Assert.Equal(HttpStatusCode.OK, (await restarted.GetAsync("/api/me")).StatusCode);

        var bad = await restarted.PostAsJsonAsync("/api/auth/refresh", new RefreshRequest("bzdura"));
        Assert.Equal(HttpStatusCode.Unauthorized, bad.StatusCode);
    }

    [Fact]
    public async Task Channels_keep_the_users_order_and_drive_their_now_list()
    {
        var client = await StartReadyAsync();
        await RegisterAsync(client);
        await LogInAsync(client);
        Assert.Empty(await ChannelsAsync(client));

        await SaveChannelsAsync(client, "Canal+ 1", "TVP 1", "Canal+ 1");
        Assert.Equal(["Canal+ 1", "TVP 1"], await ChannelsAsync(client));

        await SaveChannelsAsync(client, "TVP 1", "Canal+ 1");
        Assert.Equal(["TVP 1", "Canal+ 1"], await ChannelsAsync(client));

        await SaveChannelsAsync(client, "TVP 1");
        var now = (await client.GetFromJsonAsync<NowResponse>("/api/me/now"))!;
        Assert.Equal("Pogoda", now.Channels.Single().Current!.Title);
    }

    [Fact]
    public async Task Channels_belong_to_one_user()
    {
        var app = Start();
        var client = app.CreateClient();
        await WaitUntilReadyAsync(client);
        await RegisterAsync(client);
        await LogInAsync(client);
        await SaveChannelsAsync(client, "TVP 1");

        var other = app.CreateClient();
        await RegisterAsync(other, _login + "b");
        await LogInAsync(other, _login + "b");

        Assert.Empty(await ChannelsAsync(other));
    }

    [Fact]
    public async Task Unknown_channels_are_rejected_and_change_nothing()
    {
        var client = await StartReadyAsync();
        await RegisterAsync(client);
        await LogInAsync(client);
        await SaveChannelsAsync(client, "TVP 1");

        Assert.Equal(HttpStatusCode.BadRequest,
            (await client.PutAsJsonAsync("/api/me/channels", new[] { "Canal+ 1", "brak" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await client.PutAsJsonAsync("/api/me/channels", new string?[] { null })).StatusCode);

        Assert.Equal(["TVP 1"], await ChannelsAsync(client));
    }

    [Theory]
    [InlineData("/api/me")]
    [InlineData("/api/me/channels")]
    [InlineData("/api/me/now")]
    public async Task User_data_needs_a_login(string url)
    {
        var client = await StartReadyAsync();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(url)).StatusCode);
    }

    private async Task RegisterAsync(HttpClient client, string? login = null)
    {
        var response = await client.PostAsJsonAsync("/api/auth/register", new Credentials(login ?? _login, Password));
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    private async Task<AccessTokenResponse> LogInAsync(HttpClient client, string? login = null)
    {
        var response = await client.PostAsJsonAsync("/api/auth/login", new Credentials(login ?? _login, Password));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var token = (await response.Content.ReadFromJsonAsync<AccessTokenResponse>())!;
        Use(client, token);
        return token;
    }

    private static void Use(HttpClient client, AccessTokenResponse token) =>
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);

    private static async Task SaveChannelsAsync(HttpClient client, params string[] ids) =>
        Assert.Equal(HttpStatusCode.NoContent, (await client.PutAsJsonAsync("/api/me/channels", ids)).StatusCode);

    private static async Task<IEnumerable<string>> ChannelsAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<Channel[]>("/api/me/channels"))!.Select(c => c.Id);
}
