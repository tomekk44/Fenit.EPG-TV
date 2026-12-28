using EPG4All.Api;
using Microsoft.AspNetCore.Http.HttpResults;

var builder = WebApplication.CreateBuilder(args);
builder.Services.Configure<EpgOptions>(builder.Configuration.GetSection("Epg"));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<GuideStore>();
builder.Services.AddHttpClient(nameof(GuideRefreshService));
builder.Services.AddHostedService<GuideRefreshService>();
builder.Services.AddProblemDetails();
// In Development, a wrong parameter would otherwise be reported as a server error.
builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = false);
builder.Services.AddResponseCompression(options => options.EnableForHttps = true);

var app = builder.Build();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseResponseCompression();

app.MapGet("/api/status", (GuideStore store) => new StatusResponse(
    store.Current is not null,
    store.Current?.Channels.Count ?? 0,
    store.Current?.ProgrammeCount ?? 0,
    store.Current?.CoversUntil));

var guideApi = app.MapGroup("/api").AddEndpointFilter(async (context, next) =>
    context.HttpContext.RequestServices.GetRequiredService<GuideStore>().Current is null
        ? TypedResults.Problem("The TV guide is still loading. Try again in a moment.", statusCode: 503)
        : await next(context));

guideApi.MapGet("/channels", (GuideStore store) => store.Current!.Channels);

// Without "channel", returns every channel. The parameter can be repeated.
guideApi.MapGet("/now", (string[] channel, GuideStore store, TimeProvider clock) =>
{
    var guide = store.Current!;
    var now = clock.GetUtcNow();
    var channels = channel.Length == 0
        ? guide.Channels
        : channel.Distinct().Select(guide.FindChannel).OfType<Channel>();

    return new NowResponse(now, channels.Select(c =>
    {
        var (current, next) = guide.At(c.Id, now);
        return new ChannelNow(c, ProgrammeSummary.From(current), ProgrammeSummary.From(next));
    }).ToArray());
});

// The programme of one channel for one day in Poland, today by default.
guideApi.MapGet("/schedule", Results<Ok<ScheduleResponse>, ProblemHttpResult> (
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

app.Run();

public sealed record StatusResponse(bool Ready, int Channels, int Programmes, DateTimeOffset? CoversUntil);

public sealed record NowResponse(DateTimeOffset Time, IReadOnlyList<ChannelNow> Channels);

public sealed record ChannelNow(Channel Channel, ProgrammeSummary? Current, ProgrammeSummary? Next);

public sealed record ScheduleResponse(Channel Channel, DateOnly Date, IReadOnlyList<Programme> Programmes);

/// <summary>A programme without its description, which keeps the list of all channels small.</summary>
public sealed record ProgrammeSummary(
    DateTimeOffset Start, DateTimeOffset Stop, string Title, string? Category, string? ImageUrl)
{
    public static ProgrammeSummary? From(Programme? p) =>
        p is null ? null : new ProgrammeSummary(p.Start, p.Stop, p.Title, p.Category, p.ImageUrl);
}

public partial class Program;
