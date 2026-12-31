using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using TeleRadar.Api.Endpoints;
using TeleRadar.Api.Guides;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;

namespace TeleRadar.Api.Tests;

/// <summary>
/// An empty MS SQL database for one test run, deleted at the end. Uses LocalDB unless EPG_TEST_SERVER holds
/// the connection string of another server.
/// </summary>
public sealed class TestDatabase : IDisposable
{
    private readonly string _server = Environment.GetEnvironmentVariable("EPG_TEST_SERVER")
        ?? @"Server=(localdb)\MSSQLLocalDB;Trusted_Connection=True";
    private readonly string _name = $"EpgTest_{Guid.NewGuid():N}";

    public TestDatabase()
    {
        // 110 is SQL Server 2012, the version that Webio offers.
        Execute($"CREATE DATABASE [{_name}]", $"ALTER DATABASE [{_name}] SET COMPATIBILITY_LEVEL = 110");
        ConnectionString = new SqlConnectionStringBuilder(_server) { InitialCatalog = _name }.ConnectionString;
    }

    public string ConnectionString { get; }

    public void Dispose()
    {
        SqlConnection.ClearAllPools();
        Execute($"ALTER DATABASE [{_name}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE", $"DROP DATABASE [{_name}]");
    }

    private void Execute(params string[] commands)
    {
        using var connection = new SqlConnection(_server);
        connection.Open();
        foreach (var text in commands)
        {
            using var command = new SqlCommand(text, connection);
            command.ExecuteNonQuery();
        }
    }
}

[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<TestDatabase>
{
    public const string Name = "Api";
}

/// <summary>Runs the real server with a stand-in for epg.ovh and a fixed clock.</summary>
[Collection(ApiCollection.Name)]
public abstract class ApiTestBase : IDisposable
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

    private readonly TestDatabase _database;
    private readonly string _directory = Directory.CreateTempSubdirectory("epg-tests").FullName;
    private readonly List<WebApplicationFactory<Program>> _apps = [];

    protected ApiTestBase(TestDatabase database)
    {
        _database = database;
        Source.Publish(Xml);
    }

    protected FakeSource Source { get; } = new();

    protected FakeClock Clock { get; } = new();

    protected const string RefreshKey = "test-key";

    protected string CachePath => Path.Combine(_directory, "guide.xmltv");

    public void Dispose()
    {
        _apps.ForEach(a => a.Dispose());
        Directory.Delete(_directory, recursive: true);
    }

    protected WebApplicationFactory<Program> Start()
    {
        var app = new WebApplicationFactory<Program>().WithWebHostBuilder(host =>
        {
            host.UseSetting("ConnectionStrings:Default", _database.ConnectionString);
            // Not the one from this computer's own settings.
            host.UseSetting("TestUser:Login", "");
            host.ConfigureTestServices(services =>
            {
                services.Configure<EpgOptions>(o =>
                {
                    o.CachePath = CachePath;
                    o.RefreshKey = RefreshKey;
                });
                services.AddSingleton<TimeProvider>(Clock);
                services.AddHttpClient(nameof(GuideRefreshService)).ConfigurePrimaryHttpMessageHandler(() => Source);
            });
        });
        _apps.Add(app);
        return app;
    }

    protected async Task<HttpClient> StartReadyAsync()
    {
        var client = Start().CreateClient();
        await WaitUntilReadyAsync(client);
        return client;
    }

    /// <summary>The guide is loaded only on request, the same way as on the server.</summary>
    protected static async Task WaitUntilReadyAsync(HttpClient client)
    {
        var response = await RefreshGuideAsync(client);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True((await client.GetFromJsonAsync<StatusResponse>("/api/status"))!.Ready);
    }

    protected static Task<HttpResponseMessage> RefreshGuideAsync(HttpClient client, string key = RefreshKey)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/guide/refresh");
        request.Headers.Add("X-Refresh-Key", key);
        return client.SendAsync(request);
    }

    protected sealed class FakeClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = DateTimeOffset.Parse("2026-12-28T19:20:00Z");
        public override DateTimeOffset GetUtcNow() => Now;
    }

    /// <summary>Stands in for epg.ovh, including its exact match on If-Modified-Since.</summary>
    protected sealed class FakeSource : HttpMessageHandler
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
