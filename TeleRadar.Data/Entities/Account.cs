using Microsoft.AspNetCore.Identity;

namespace TeleRadar.Data.Entities;

/// <summary>
/// How a <see cref="User"/> signs in: the login (<c>UserName</c>), a hash of the password and the lockout. A Google account is in
/// <c>AccountLogins</c>, and then there is no password. Has the same id as the user.
/// </summary>
public sealed class Account : IdentityUser<int>
{
    public User User { get; set; } = null!;
}
