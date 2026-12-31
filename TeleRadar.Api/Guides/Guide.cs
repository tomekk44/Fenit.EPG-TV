namespace TeleRadar.Api.Guides;

public sealed record Channel(string Id, string Name, string? LogoUrl);

public sealed record Programme(
    DateTimeOffset Start,
    DateTimeOffset Stop,
    string Title,
    string? Description,
    string? Category,
    string? ImageUrl,
    string? Episode,
    int? Year,
    int? MinAge);

/// <summary>An immutable snapshot of the whole TV guide.</summary>
public sealed class Guide
{
    private readonly Dictionary<string, Programme[]> _programmes;
    private readonly Dictionary<string, Channel> _channelsById;

    public Guide(IEnumerable<Channel> channels, IEnumerable<(string ChannelId, Programme Programme)> programmes)
    {
        // The source repeats a few channels and programmes; the first one wins.
        Channels = channels.DistinctBy(c => c.Id).ToArray();
        _channelsById = Channels.ToDictionary(c => c.Id);
        _programmes = programmes
            .Where(p => p.Programme.Stop > p.Programme.Start)
            .GroupBy(p => p.ChannelId, p => p.Programme)
            .ToDictionary(g => g.Key, g => g.DistinctBy(p => p.Start).OrderBy(p => p.Start).ToArray());

        ProgrammeCount = _programmes.Values.Sum(p => p.Length);
        CoversUntil = ProgrammeCount == 0 ? null : _programmes.Values.Max(p => p[^1].Stop);
    }

    /// <summary>Channels in the order of the source, which puts the main Polish channels first.</summary>
    public IReadOnlyList<Channel> Channels { get; }

    public int ProgrammeCount { get; }

    public DateTimeOffset? CoversUntil { get; }

    public Channel? FindChannel(string id) => _channelsById.GetValueOrDefault(id);

    /// <summary>The channels with these ids, in the same order. Ids that are not in the guide are left out.</summary>
    public IEnumerable<Channel> FindChannels(IEnumerable<string> ids) =>
        ids.Distinct().Select(FindChannel).OfType<Channel>();

    /// <summary>What is on at the given time, and what follows it. Either can be missing.</summary>
    public (Programme? Current, Programme? Next) At(string channelId, DateTimeOffset time)
    {
        var programmes = ProgrammesOf(channelId);
        var next = FirstStartingAfter(programmes, time);
        var current = next > 0 && programmes[next - 1].Stop > time ? programmes[next - 1] : null;
        return (current, next < programmes.Length ? programmes[next] : null);
    }

    /// <summary>Programmes that are on at any moment between <paramref name="from"/> and <paramref name="to"/>.</summary>
    public IEnumerable<Programme> Between(string channelId, DateTimeOffset from, DateTimeOffset to) =>
        ProgrammesOf(channelId).Where(p => p.Stop > from && p.Start < to);

    private Programme[] ProgrammesOf(string channelId) => _programmes.GetValueOrDefault(channelId, []);

    private static int FirstStartingAfter(Programme[] programmes, DateTimeOffset time)
    {
        int low = 0, high = programmes.Length;
        while (low < high)
        {
            var middle = (low + high) / 2;
            if (programmes[middle].Start > time) high = middle;
            else low = middle + 1;
        }
        return low;
    }
}

/// <summary>Holds the current guide. Requests keep the snapshot they started with while it is replaced.</summary>
public sealed class GuideStore
{
    private volatile Guide? _current;

    public Guide? Current
    {
        get => _current;
        set => _current = value;
    }
}
