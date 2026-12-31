using System.Net;
using Microsoft.Extensions.Options;

namespace TeleRadar.Api.Guides;

public sealed class EpgOptions
{
    public Uri SourceUrl { get; set; } = new("https://epg.ovh/pl.gz");

    /// <summary>Secret for the refresh action. Without it the action is switched off.</summary>
    public string? RefreshKey { get; set; }

    /// <summary>Where the last good file is kept, so that a restart does not need the source.</summary>
    public string CachePath { get; set; } = "App_Data/guide.xmltv";
}

/// <summary>
/// Downloads the guide when asked to; nothing is downloaded or parsed at startup. When the source fails, the last good
/// guide stays in use.
/// </summary>
public sealed class GuideRefreshService(
    GuideStore store,
    IHttpClientFactory httpClients,
    IOptions<EpgOptions> options,
    IHostEnvironment environment,
    ILogger<GuideRefreshService> logger)
{
    private readonly EpgOptions _options = options.Value;
    private readonly string _cachePath = Path.Combine(environment.ContentRootPath, options.Value.CachePath);
    private readonly SemaphoreSlim _busy = new(1, 1);

    /// <summary>Returns false when another refresh is already running.</summary>
    public async Task<bool> TryRefreshAsync(CancellationToken cancellationToken)
    {
        if (!await _busy.WaitAsync(0, cancellationToken)) return false;
        try
        {
            await RefreshAsync(cancellationToken);
            return true;
        }
        finally
        {
            _busy.Release();
        }
    }

    internal async Task RefreshAsync(CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, _options.SourceUrl);
        // The cached file carries the source's Last-Modified time.
        if (File.Exists(_cachePath))
        {
            request.Headers.IfModifiedSince = File.GetLastWriteTimeUtc(_cachePath);
        }

        using var client = httpClients.CreateClient(nameof(GuideRefreshService));
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotModified)
        {
            logger.LogInformation("The guide has not changed");
            if (store.Current is null) LoadCache();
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

    private void LoadCache()
    {
        try
        {
            Use(XmltvParser.ParseFile(_cachePath));
        }
        catch (Exception e)
        {
            logger.LogWarning(e, "Could not read the cached guide");
        }
    }

    private void Use(Guide guide)
    {
        store.Current = guide;
        logger.LogInformation("Loaded {Channels} channels and {Programmes} programmes, until {Until}",
            guide.Channels.Count, guide.ProgrammeCount, guide.CoversUntil);
    }
}
