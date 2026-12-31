using System.Security.Cryptography;
using System.Text;
using TeleRadar.Api.Guides;
using Microsoft.Extensions.Options;
using Microsoft.AspNetCore.Http.HttpResults;

namespace TeleRadar.Api.Endpoints;

public static class GuideEndpoints
{
    public const string RefreshRateLimit = "guide-refresh";

    public static void MapGuideEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/status", (GuideStore store) => new StatusResponse(
            store.Current is not null,
            store.Current?.Channels.Count ?? 0,
            store.Current?.ProgrammeCount ?? 0,
            store.Current?.CoversUntil));

        // Downloads and parses the guide. Needs the key from Epg:RefreshKey; without a configured key it does not exist.
        app.MapPost("/api/guide/refresh", async Task<IResult> (
            HttpRequest request, IOptions<EpgOptions> options, GuideRefreshService refresh, GuideStore store,
            ILogger<GuideRefreshService> logger, CancellationToken cancellationToken) =>
        {
            var key = options.Value.RefreshKey;
            if (string.IsNullOrEmpty(key)) return Results.NotFound();

            var given = Encoding.UTF8.GetBytes(request.Headers["X-Refresh-Key"].ToString());
            if (!CryptographicOperations.FixedTimeEquals(SHA256.HashData(given), SHA256.HashData(Encoding.UTF8.GetBytes(key))))
            {
                return Results.Unauthorized();
            }

            try
            {
                if (!await refresh.TryRefreshAsync(cancellationToken)) return Results.Conflict();
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                logger.LogError(e, "Could not refresh the guide");
                return Results.Problem("Nie udało się pobrać programu.", statusCode: StatusCodes.Status502BadGateway);
            }
            return Results.Ok(new StatusResponse(
                store.Current is not null, store.Current?.Channels.Count ?? 0,
                store.Current?.ProgrammeCount ?? 0, store.Current?.CoversUntil));
        }).RequireRateLimiting(RefreshRateLimit);

        var api = app.MapGroup("/api").RequireGuide();

        api.MapGet("/channels", (GuideStore store) => store.Current!.Channels);

        // Without "channel", returns every channel. The parameter can be repeated.
        api.MapGet("/now", (string[] channel, GuideStore store, TimeProvider clock) =>
        {
            var guide = store.Current!;
            return NowResponse.Create(guide, channel.Length == 0 ? guide.Channels : guide.FindChannels(channel), clock);
        });

        // The programme of one channel for one day in Poland, today by default.
        api.MapGet("/schedule", Results<Ok<ScheduleResponse>, ProblemHttpResult> (
            string channel, DateOnly? date, GuideStore store, TimeProvider clock) =>
        {
            var guide = store.Current!;
            if (guide.FindChannel(channel) is not { } found)
            {
                return TypedResults.Problem($"There is no channel \"{channel}\".", statusCode: 404);
            }

            var day = date ?? PolishTime.DateAt(clock.GetUtcNow());
            var programmes = guide.Between(found.Id, PolishTime.StartOf(day), PolishTime.StartOf(day.AddDays(1)));
            return TypedResults.Ok(new ScheduleResponse(found, day, programmes.ToArray()));
        });
    }

    /// <summary>Answers 503 while the guide is not loaded, so handlers can rely on <see cref="GuideStore.Current"/>.</summary>
    public static RouteGroupBuilder RequireGuide(this RouteGroupBuilder group) =>
        group.AddEndpointFilter(async (context, next) =>
            context.HttpContext.RequestServices.GetRequiredService<GuideStore>().Current is null
                ? TypedResults.Problem("The TV guide is still loading. Try again in a moment.", statusCode: 503)
                : await next(context));
}

public sealed record StatusResponse(bool Ready, int Channels, int Programmes, DateTimeOffset? CoversUntil);

public sealed record NowResponse(DateTimeOffset Time, IReadOnlyList<ChannelNow> Channels)
{
    public static NowResponse Create(Guide guide, IEnumerable<Channel> channels, TimeProvider clock)
    {
        var now = clock.GetUtcNow();
        return new NowResponse(now, channels.Select(c =>
        {
            var (current, next) = guide.At(c.Id, now);
            return new ChannelNow(c, ProgrammeSummary.From(current), ProgrammeSummary.From(next));
        }).ToArray());
    }
}

public sealed record ChannelNow(Channel Channel, ProgrammeSummary? Current, ProgrammeSummary? Next);

public sealed record ScheduleResponse(Channel Channel, DateOnly Date, IReadOnlyList<Programme> Programmes);

/// <summary>A programme without its description, which keeps the list of all channels small.</summary>
public sealed record ProgrammeSummary(
    DateTimeOffset Start, DateTimeOffset Stop, string Title, string? Category, string? ImageUrl)
{
    public static ProgrammeSummary? From(Programme? p) =>
        p is null ? null : new ProgrammeSummary(p.Start, p.Stop, p.Title, p.Category, p.ImageUrl);
}
