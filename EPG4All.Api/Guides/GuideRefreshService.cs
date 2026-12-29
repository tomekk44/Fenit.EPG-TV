using System.Net;
using Microsoft.Extensions.Options;

namespace EPG4All.Api.Guides;

public sealed class EpgOptions
{
    public Uri SourceUrl { get; set; } = new("https://epg.ovh/pl.gz");

    /// <summary>How often to ask the source for a new file. An unchanged file is not downloaded again.</summary>
    public TimeSpan RefreshInterval { get; set; } = TimeSpan.FromHours(6);

    public TimeSpan RetryInterval { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>Where the last good file is kept, so that a restart does not need the source.</summary>
    public string CachePath { get; set; } = "App_Data/guide.xmltv";
}

/// <summary>Keeps the guide up to date. When the source fails, the last good guide stays in use.</summary>
public sealed class GuideRefreshService(
    GuideStore store,
    IHttpClientFactory httpClients,
    IOptions<EpgOptions> options,
    IHostEnvironment environment,
    TimeProvider clock,
    ILogger<GuideRefreshService> logger) : BackgroundService
{
    private readonly EpgOptions _options = options.Value;
    private readonly string _cachePath = Path.Combine(environment.ContentRootPath, options.Value.CachePath);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Parsing takes a few seconds and must not hold up the start of the server.
        await Task.Yield();
        LoadCache();

        while (!stoppingToken.IsCancellationRequested)
        {
            var delay = _options.RefreshInterval;
            try
            {
                await RefreshAsync(stoppingToken);
            }
            catch (Exception e) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(e, "Could not refresh the guide from {Url}", _options.SourceUrl);
                delay = _options.RetryInterval;
            }

            await Task.Delay(delay, clock, stoppingToken);
        }
    }

    private void LoadCache()
    {
        if (!File.Exists(_cachePath)) return;
        try
        {
            Use(XmltvParser.ParseFile(_cachePath));
        }
        catch (Exception e)
        {
            logger.LogWarning(e, "Could not read the cached guide; it will be downloaded again");
        }
    }

    internal async Task RefreshAsync(CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, _options.SourceUrl);
        // The cached file carries the source's Last-Modified time.
        if (store.Current is not null && File.Exists(_cachePath))
        {
            request.Headers.IfModifiedSince = File.GetLastWriteTimeUtc(_cachePath);
        }

        using var client = httpClients.CreateClient(nameof(GuideRefreshService));
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotModified)
        {
            logger.LogInformation("The guide has not changed");
            return;
        }
        response.EnsureSuccessStatusCode();

        Directory.CreateDirectory(Path.GetDirectoryName(_cachePath)!);
        var downloadPath = _cachePath + ".download";
        await using (var file = File.Create(downloadPath))
        {
            await response.Content.CopyToAsync(file, cancellationToken);
        }

        var guide = XmltvParser.ParseFile(downloadPath);
        if (guide.ProgrammeCount == 0) throw new InvalidDataException("The downloaded guide has no programmes.");

        if (response.Content.Headers.LastModified is { } lastModified)
        {
            File.SetLastWriteTimeUtc(downloadPath, lastModified.UtcDateTime);
        }
        File.Move(downloadPath, _cachePath, overwrite: true);
        Use(guide);
    }

    private void Use(Guide guide)
    {
        store.Current = guide;
        logger.LogInformation("Loaded {Channels} channels and {Programmes} programmes, until {Until}",
            guide.Channels.Count, guide.ProgrammeCount, guide.CoversUntil);
    }
}
