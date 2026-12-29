using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace EPG4All.Api.Data;

/// <summary>A user of the app. The login is <c>UserName</c>, and only a hash of the password is stored.</summary>
public sealed class User : IdentityUser<int>
{
    public DateTime CreatedAt { get; set; }

    public List<UserChannel> Channels { get; } = [];
}

/// <summary>A channel that a user picked, at its place in the user's own order.</summary>
public sealed class UserChannel
{
    public int UserId { get; set; }

    /// <summary>The channel's id in the TV guide.</summary>
    public required string ChannelId { get; set; }

    public int Position { get; set; }
}

public sealed class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityUserContext<User, int>(options), IDataProtectionKeyContext
{
    public DbSet<UserChannel> UserChannels => Set<UserChannel>();

    /// <summary>Keys that sign the login tokens. Kept here so that a restart does not log everyone out.</summary>
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<User>().ToTable("Users");
        builder.Entity<IdentityUserClaim<int>>().ToTable("UserClaims");
        builder.Entity<IdentityUserLogin<int>>().ToTable("UserLogins");
        builder.Entity<IdentityUserToken<int>>().ToTable("UserTokens");

        builder.Entity<UserChannel>(channel =>
        {
            channel.HasKey(c => new { c.UserId, c.ChannelId });
            channel.Property(c => c.ChannelId).HasMaxLength(100);
            channel.HasOne<User>().WithMany(u => u.Channels).HasForeignKey(c => c.UserId);
        });
    }
}
