namespace TeleRadar.Data.Entities;

/// <summary>A person who uses the app, and what they keep in it. How they sign in is in <see cref="Account"/>.</summary>
public sealed class User
{
    public int Id { get; set; }

    public DateTime CreatedAt { get; set; }

    public List<UserChannel> Channels { get; } = [];
}
