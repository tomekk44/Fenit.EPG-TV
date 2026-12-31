using System.Net;
using System.Net.Http.Json;
using TeleRadar.Api.Endpoints;
using TeleRadar.Api.Guides;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace TeleRadar.Api.Tests;

public sealed class GuideTests(TestDatabase database) : ApiTestBase(database)
{
    [Fact]
    public async Task Now_returns_current_and_next_programme()
    {
        var client = await StartReadyAsync();

        var tvp = (await NowAsync(client, "?channel=TVP%201")).Single();
        Assert.Equal("Pogoda", tvp.Current!.Title);
        Assert.Equal("informacje", tvp.Current.Category);
        Assert.Equal(DateTimeOffset.Parse("2026-12-28T19:15:00Z"), tvp.Current.Start);
        Assert.Equal("Serial", tvp.Next!.Title);
        Assert.Equal("https://epg.ovh/logo/TVP+1.png", tvp.Channel.LogoUrl);
    }

    [Theory]
    [InlineData("2026-12-28T19:15:00Z", "Pogoda")] // the first moment
    [InlineData("2026-12-28T19:30:00Z", null)] // just ended, with a break before the next one
    [InlineData("2026-12-28T19:40:00Z", "Serial")]
    [InlineData("2027-01-05T12:00:00Z", null)] // after the guide ends
    public async Task Now_respects_programme_boundaries(string time, string? expected)
    {
        var client = await StartReadyAsync();
        Clock.Now = DateTimeOffset.Parse(time);

        Assert.Equal(expected, (await NowAsync(client, "?channel=TVP%201")).Single().Current?.Title);
    }

    [Fact]
    public async Task Now_returns_all_channels_or_the_requested_ones_in_order()
    {
        var client = await StartReadyAsync();

        Assert.Equal(["TVP 1", "Canal+ 1"], (await NowAsync(client, "")).Select(c => c.Channel.Name));
        Assert.Equal(["Canal+ 1", "TVP 1"],
            (await NowAsync(client, "?channel=Canal%2B%201&channel=TVP%201&channel=brak")).Select(c => c.Channel.Name));
    }

    [Fact]
    public async Task Schedule_covers_a_polish_day_including_programmes_that_cross_midnight()
    {
        var client = await StartReadyAsync();

        var today = await client.GetFromJsonAsync<ScheduleResponse>("/api/schedule?channel=TVP%201");
        Assert.Equal(new DateOnly(2026, 12, 28), today!.Date);
        Assert.Equal(["Nocny film", "Pogoda", "Serial"], today.Programmes.Select(p => p.Title));
        Assert.Equal(("Prognoza", 2026, 12),
            (today.Programmes[1].Description, today.Programmes[1].Year, today.Programmes[1].MinAge));

        var tomorrow = await client.GetFromJsonAsync<ScheduleResponse>("/api/schedule?channel=TVP%201&date=2026-12-29");
        Assert.Equal(["Jutro"], tomorrow!.Programmes.Select(p => p.Title));
    }

    [Theory]
    [InlineData("/api/schedule?channel=brak", HttpStatusCode.NotFound)]
    [InlineData("/api/brak", HttpStatusCode.NotFound)]
    [InlineData("/api/schedule", HttpStatusCode.BadRequest)]
    [InlineData("/api/schedule?channel=TVP%201&date=jutro", HttpStatusCode.BadRequest)]
    public async Task Bad_requests_are_rejected(string url, HttpStatusCode expected)
    {
        var client = await StartReadyAsync();
        Assert.Equal(expected, (await client.GetAsync(url)).StatusCode);
    }

    [Fact]
    public async Task Nothing_is_downloaded_at_startup_and_the_guide_answers_503_until_refreshed()
    {
        var client = Start().CreateClient();

        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await client.GetAsync("/api/now")).StatusCode);
        Assert.False((await client.GetFromJsonAsync<StatusResponse>("/api/status"))!.Ready);
        Assert.Equal(0, Source.Downloads);
    }

    [Fact]
    public async Task Refresh_needs_the_key()
    {
        var client = Start().CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshGuideAsync(client, "zły")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshGuideAsync(client, "")).StatusCode);
        Assert.Equal(0, Source.Downloads);
    }

    [Fact]
    public async Task Refresh_does_not_exist_without_a_configured_key()
    {
        var app = Start().WithWebHostBuilder(h =>
            h.ConfigureTestServices(services => services.Configure<EpgOptions>(o => o.RefreshKey = null)));
        var client = app.CreateClient();

        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync("/api/guide/refresh", null)).StatusCode);
    }

    [Fact]
    public async Task Refresh_reports_a_failing_source()
    {
        Source.Fails = true;
        var client = Start().CreateClient();

        Assert.Equal(HttpStatusCode.BadGateway, (await RefreshGuideAsync(client)).StatusCode);
        Assert.False((await client.GetFromJsonAsync<StatusResponse>("/api/status"))!.Ready);
    }

    [Fact]
    public async Task Refresh_after_restart_loads_the_cached_guide_when_the_source_has_no_news()
    {
        await StartReadyAsync();

        var client = Start().CreateClient();
        await WaitUntilReadyAsync(client);

        Assert.Equal(1, Source.Downloads);
        Assert.Equal(1, Source.NotModified);
        Assert.NotEmpty(await NowAsync(client, ""));
    }

    [Fact]
    public async Task Unchanged_guide_is_not_downloaded_again()
    {
        var app = Start();
        await WaitUntilReadyAsync(app.CreateClient());
        var refresh = app.Services.GetRequiredService<GuideRefreshService>();

        await refresh.TryRefreshAsync(CancellationToken.None);

        Assert.Equal(1, Source.Downloads);
        Assert.Equal(1, Source.NotModified);
    }

    [Theory]
    [InlineData("<tv></tv>")]
    [InlineData("<html>Przerwa techniczna")]
    public async Task Broken_download_does_not_replace_the_guide(string body)
    {
        var app = Start();
        var client = app.CreateClient();
        await WaitUntilReadyAsync(client);
        var cached = File.ReadAllBytes(CachePath);
        Source.Publish(body);
        var refresh = app.Services.GetRequiredService<GuideRefreshService>();

        await Assert.ThrowsAnyAsync<Exception>(() => refresh.TryRefreshAsync(CancellationToken.None));

        Assert.Equal(2, (await NowAsync(client, "")).Count);
        Assert.Equal(cached, File.ReadAllBytes(CachePath));
    }

    private static async Task<IReadOnlyList<ChannelNow>> NowAsync(HttpClient client, string query) =>
        (await client.GetFromJsonAsync<NowResponse>("/api/now" + query))!.Channels;
}
