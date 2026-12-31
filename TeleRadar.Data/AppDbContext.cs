using TeleRadar.Data.Entities;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace TeleRadar.Data;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityUserContext<Account, int>(options), IDataProtectionKeyContext
{
    /// <summary>Holds all the tables, so that they stay apart from others in the same database.</summary>
    public const string Schema = "TeleRadar";

    /// <summary>The people. Identity's own <c>Users</c> set holds their accounts.</summary>
    public DbSet<User> People => Set<User>();

    public DbSet<UserChannel> UserChannels => Set<UserChannel>();

    /// <summary>Keys that sign the login tokens. Kept here so that a restart does not log everyone out.</summary>
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    /// <summary>Must match the version set in the API. Later ones add a table for passkeys, which are not used.</summary>
    protected override Version SchemaVersion => IdentitySchemaVersions.Version2;

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.HasDefaultSchema(Schema);

        builder.Entity<User>().ToTable("Users");

        builder.Entity<Account>(account =>
        {
            account.ToTable("Accounts");
            account.HasOne(a => a.User).WithOne().HasForeignKey<Account>(a => a.Id);
        });
        builder.Entity<IdentityUserClaim<int>>().ToTable("AccountClaims");
        builder.Entity<IdentityUserLogin<int>>().ToTable("AccountLogins");
        builder.Entity<IdentityUserToken<int>>().ToTable("AccountTokens");

        builder.Entity<UserChannel>(channel =>
        {
            channel.HasKey(c => new { c.UserId, c.ChannelId });
            channel.Property(c => c.ChannelId).HasMaxLength(100);
            channel.HasOne<User>().WithMany(u => u.Channels).HasForeignKey(c => c.UserId);
        });
    }
}
