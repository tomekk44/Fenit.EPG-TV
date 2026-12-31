using System.Net;
using System.Net.Http.Json;
using TeleRadar.Api.Endpoints;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;

namespace TeleRadar.Api.Tests;

public sealed class GoogleTests : ApiTestBase
{
    private readonly FakeGoogle _google = new();

    // The client drops cookies that are out of date by the real clock.
    public GoogleTests(TestDatabase database) : base(database) => Clock.Now = DateTimeOffset.UtcNow;

    [Fact]
    public async Task First_login_creates_an_account_and_the_next_one_finds_it()
    {
        var first = await LogInAsync();
        Assert.Equal(_google.Email, await LoginOfAsync(first));

        await first.PostAsync("/api/auth/logout", null);
        Assert.Equal(HttpStatusCode.Unauthorized, (await first.GetAsync("/api/me")).StatusCode);

        // The address can change. The Google id does not.
        var email = _google.Email;
        _google.Email = "nowy-" + email;
        Assert.Equal(email, await LoginOfAsync(await LogInAsync()));
    }

    [Fact]
    public async Task Somebody_elses_password_account_with_the_same_login_is_not_taken_over()
    {
        var password = await Client().PostAsJsonAsync("/api/auth/register", new Credentials(_google.Email, "dobre haslo"));
        Assert.Equal(HttpStatusCode.NoContent, password.StatusCode);

        Assert.StartsWith("google-", await LoginOfAsync(await LogInAsync()));
    }

    [Fact]
    public async Task Cancelled_and_made_up_answers_do_not_log_in()
    {
        var client = Client();
        var state = await StartLoginAsync(client);
        var cancelled = await client.GetAsync($"/api/auth/google/callback?error=access_denied&state={Uri.EscapeDataString(state)}");
        Assert.Equal("/logowanie?blad=google", cancelled.Headers.Location!.OriginalString);

        var fake = await client.GetAsync("/api/auth/google/callback?code=x&state=bzdura");
        Assert.Equal("/logowanie?blad=google", fake.Headers.Location!.OriginalString);

        var skipped = await client.GetAsync("/api/auth/google/finish");
        Assert.Equal("/logowanie?blad=google", skipped.Headers.Location!.OriginalString);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/me")).StatusCode);
    }

    [Fact]
    public async Task Without_settings_the_login_page_says_so()
    {
        var response = await Client(clientId: "").GetAsync("/api/auth/google");
        Assert.Equal("/logowanie?blad=google-brak", response.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task Works_in_a_folder_of_a_domain()
    {
        var client = Client(folder: "/TeleRadarApi");
        var start = (await client.GetAsync("/TeleRadarApi/api/auth/google")).Headers.Location!;
        var query = QueryHelpers.ParseQuery(start.Query);
        Assert.Equal("http://localhost/TeleRadarApi/api/auth/google/callback", query["redirect_uri"]);

        var state = Uri.EscapeDataString(query["state"]!);
        var callback = await client.GetAsync($"/TeleRadarApi/api/auth/google/callback?code=x&state={state}");
        Assert.Equal("/TeleRadarApi/api/auth/google/finish", callback.Headers.Location!.OriginalString);
        var finish = await client.GetAsync(callback.Headers.Location);
        Assert.Equal("/TeleRadarApi/", finish.Headers.Location!.OriginalString);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/TeleRadarApi/api/me")).StatusCode);

        var fake = await client.GetAsync("/TeleRadarApi/api/auth/google/callback?code=x&state=bzdura");
        Assert.Equal("/TeleRadarApi/logowanie?blad=google", fake.Headers.Location!.OriginalString);
    }

    private HttpClient Client(string clientId = "test-id", string folder = "") => Start().WithWebHostBuilder(host =>
    {
        host.UseSetting("Google:ClientId", clientId);
        host.UseSetting("Google:ClientSecret", "test-secret");
        host.ConfigureTestServices(services =>
        {
            services.Configure<GoogleOptions>(
                GoogleDefaults.AuthenticationScheme, options => options.BackchannelHttpHandler = _google);
            // IIS does this for an app in a folder.
            if (folder != "") services.AddSingleton<IStartupFilter>(new Folder(folder));
        });
    }).CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    private static async Task<string> StartLoginAsync(HttpClient client)
    {
        var location = (await client.GetAsync("/api/auth/google")).Headers.Location!;
        Assert.Equal("accounts.google.com", location.Host);
        var query = QueryHelpers.ParseQuery(location.Query);
        Assert.Equal("http://localhost/api/auth/google/callback", query["redirect_uri"]);
        Assert.Equal("select_account", query["prompt"]);
        return query["state"]!;
    }

    private async Task<HttpClient> LogInAsync()
    {
        var client = Client();
        var state = await StartLoginAsync(client);
        var callback = await client.GetAsync($"/api/auth/google/callback?code=x&state={Uri.EscapeDataString(state)}");
        Assert.Equal("/api/auth/google/finish", callback.Headers.Location!.OriginalString);
        var finish = await client.GetAsync(callback.Headers.Location);
        Assert.Equal("/", finish.Headers.Location!.OriginalString);
        return client;
    }

    private static async Task<string> LoginOfAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<MeResponse>("/api/me"))!.Login;

    private sealed class Folder(string path) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.UsePathBase(path);
            next(app);
        };
    }

    /// <summary>Stands in for Google's servers: gives a token, then the person's details.</summary>
    private sealed class FakeGoogle : HttpMessageHandler
    {
        private readonly string _id = Guid.NewGuid().ToString("N");

        public string Email { get; set; } = $"{Guid.NewGuid():N}@gmail.com";

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = request.Method == HttpMethod.Post
                    ? JsonContent.Create(new { access_token = "x", token_type = "Bearer", expires_in = 3600 })
                    : JsonContent.Create(new { sub = _id, id = _id, name = "Jan", email = Email }),
            });
    }
}
