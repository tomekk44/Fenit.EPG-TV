using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace EPG4All.Api.Tests;

public sealed class ApiTests : IDisposable
{
    private const string Xml = """
        <?xml version="1.0" encoding="utf-8"?>
        <!DOCTYPE tv SYSTEM "xmltv.dtd">
        <tv>
          <channel id="TVP 1">
            <display-name lang="pl">TVP 1</display-name>
            <display-name lang="pl">TVP1 HD</display-name>
            <icon src="http://epg.ovh/logo/TVP+1.png" />
          </channel>
          <channel id="Canal+ 1"><display-name>Canal+ 1</display-name></channel>
          <channel id="TVP 1"><display-name>Duplikat</display-name></channel>
          <programme start="20261227233000 +0100" stop="20261228003000 +0100" channel="TVP 1"><title>Nocny film</title></programme>
          <programme start="20261228201500 +0100" stop="20261228203000 +0100" channel="TVP 1">
            <title lang="pl">Pogoda</title><desc>Prognoza</desc><date>2026</date>
            <category>informacje</category><category>inne</category>
            <rating><value>12+</value></rating>
          </programme>
          <programme start="20261228201500 +0100" stop="20261228203000 +0100" channel="TVP 1"><title>Powtórzony wpis</title></programme>
          <programme start="20261228194000 +0000" stop="20261228204000 +0000" channel="TVP 1"><title>Serial</title></programme>
          <programme start="20261228210000 +0100" stop="20261228200000 +0100" channel="TVP 1"><title>Zły czas</title></programme>
          <programme start="bzdura" stop="20261228200000 +0100" channel="TVP 1"><title>Zły start</title></programme>
          <programme start="20261229003000 +0100" stop="20261229010000 +0100" channel="TVP 1"><title>Jutro</title></programme>
          <programme start="20261228200000 +0100" stop="20261228220000 +0100" channel="Canal+ 1"><title>Mecz</title></programme>
        </tv>
        """;

    private readonly string _directory = Directory.CreateTempSubdirectory("epg-tests").FullName;
    private readonly FakeSource _source = new();
    private readonly FakeClock _clock = new();
    private readonly List<WebApplicationFactory<Program>> _apps = [];

    private string CachePath => Path.Combine(_directory, "guide.xmltv");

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
        _clock.Now = DateTimeOffset.Parse(time);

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
    [InlineData("/api/schedule", HttpStatusCode.BadRequest)]
    [InlineData("/api/schedule?channel=TVP%201&date=jutro", HttpStatusCode.BadRequest)]
    public async Task Schedule_rejects_bad_requests(string url, HttpStatusCode expected)
    {
        var client = await StartReadyAsync();
        Assert.Equal(expected, (await client.GetAsync(url)).StatusCode);
    }

    [Fact]
    public async Task Answers_503_until_a_guide_is_loaded()
    {
        _source.Fails = true;
        var client = Start().CreateClient();

        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await client.GetAsync("/api/now")).StatusCode);
        Assert.False((await client.GetFromJsonAsync<StatusResponse>("/api/status"))!.Ready);
    }

    [Fact]
    public async Task Restart_uses_the_cached_guide_when_the_source_is_down()
    {
        await StartReadyAsync();
        _source.Fails = true;

        Assert.NotEmpty(await NowAsync(await StartReadyAsync(), ""));
    }

    [Fact]
    public async Task Unchanged_guide_is_not_downloaded_again()
    {
        var app = Start();
        await WaitUntilReadyAsync(app.CreateClient());
        var refresh = app.Services.GetServices<IHostedService>().OfType<GuideRefreshService>().Single();

        await refresh.RefreshAsync(CancellationToken.None);

        Assert.Equal(1, _source.Downloads);
        Assert.Equal(1, _source.NotModified);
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
        _source.Publish(body);
        var refresh = app.Services.GetServices<IHostedService>().OfType<GuideRefreshService>().Single();

        await Assert.ThrowsAnyAsync<Exception>(() => refresh.RefreshAsync(CancellationToken.None));

        Assert.Equal(2, (await NowAsync(client, "")).Count);
        Assert.Equal(cached, File.ReadAllBytes(CachePath));
    }

    public ApiTests() => _source.Publish(Xml);

    public void Dispose()
    {
        _apps.ForEach(a => a.Dispose());
        Directory.Delete(_directory, recursive: true);
    }

    private WebApplicationFactory<Program> Start()
    {
        var app = new WebApplicationFactory<Program>().WithWebHostBuilder(host => host.ConfigureTestServices(services =>
        {
            services.Configure<EpgOptions>(o => o.CachePath = CachePath);
            services.AddSingleton<TimeProvider>(_clock);
            services.AddHttpClient(nameof(GuideRefreshService)).ConfigurePrimaryHttpMessageHandler(() => _source);
        }));
        _apps.Add(app);
        return app;
    }

    private async Task<HttpClient> StartReadyAsync()
    {
        var client = Start().CreateClient();
        await WaitUntilReadyAsync(client);
        return client;
    }

    private static async Task WaitUntilReadyAsync(HttpClient client)
    {
        for (var i = 0; i < 200; i++)
        {
            if ((await client.GetFromJsonAsync<StatusResponse>("/api/status"))!.Ready) return;
            await Task.Delay(25);
        }
        Assert.Fail("The guide did not load.");
    }

    private static async Task<IReadOnlyList<ChannelNow>> NowAsync(HttpClient client, string query) =>
        (await client.GetFromJsonAsync<NowResponse>("/api/now" + query))!.Channels;

    private sealed class FakeClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = DateTimeOffset.Parse("2026-12-28T19:20:00Z");
        public override DateTimeOffset GetUtcNow() => Now;
    }

    /// <summary>Stands in for epg.ovh, including its exact match on If-Modified-Since.</summary>
    private sealed class FakeSource : HttpMessageHandler
    {
        private byte[] _body = [];
        private DateTimeOffset _lastModified = DateTimeOffset.Parse("2026-12-28T15:20:43Z");

        public bool Fails { get; set; }
        public int Downloads { get; private set; }
        public int NotModified { get; private set; }

        public void Publish(string xml)
        {
            using var buffer = new MemoryStream();
            using (var gzip = new GZipStream(buffer, CompressionMode.Compress)) gzip.Write(Encoding.UTF8.GetBytes(xml));
            _body = buffer.ToArray();
            _lastModified = _lastModified.AddHours(1);
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            if (Fails) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadGateway));
            if (request.Headers.IfModifiedSince == _lastModified)
            {
                NotModified++;
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotModified));
            }

            Downloads++;
            var content = new ByteArrayContent(_body);
            content.Headers.LastModified = _lastModified;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        }
    }
}
