using Microsoft.AspNetCore.Identity;
using RadaTik.Models;

namespace RadaTik.Security;

public sealed record SystemAdminBootstrapIdentityValues(
    string PasswordHash,
    string SecurityStamp,
    string ConcurrencyStamp)
{
    public static SystemAdminBootstrapIdentityValues Create(string? password = null)
    {
        string material = password
            ?? SystemAdminBootstrapDefaults.ResolveBootstrapPassword()
            ?? Guid.NewGuid().ToString("N");
        var hasher = new PasswordHasher<ApplicationUser>();
        return new SystemAdminBootstrapIdentityValues(
            hasher.HashPassword(null!, material),
            Guid.NewGuid().ToString(),
            Guid.NewGuid().ToString());
    }
}
