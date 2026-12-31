namespace TeleRadar.Data.Entities;

/// <summary>A channel that a user picked, at its place in the user's own order.</summary>
public sealed class UserChannel
{
    public int UserId { get; set; }

    /// <summary>The channel's id in the TV guide.</summary>
    public required string ChannelId { get; set; }

    public int Position { get; set; }
}
