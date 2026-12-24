using Microsoft.AspNetCore.Identity;
using RadaTik.Models;

namespace RadaTik.Security;

/// <summary>
/// يفرض حد بوابة المشترك على الحسابات المرتبطة بمشترك.
/// الحسابات الأخرى تبقى على <see cref="StrongPasswordValidator"/>.
/// </summary>
public sealed class ClientPasswordValidator : IPasswordValidator<ApplicationUser>
{
    public Task<IdentityResult> ValidateAsync(
        UserManager<ApplicationUser> manager,
        ApplicationUser user,
        string? password)
    {
        if (!user.ClientId.HasValue)
        {
            return Task.FromResult(IdentityResult.Success);
        }

        List<string> errors = ClientPasswordRules.Validate(password).ToList();
        return Task.FromResult(errors.Count == 0
            ? IdentityResult.Success
            : IdentityResult.Failed(errors.Select(e => new IdentityError { Description = e }).ToArray()));
    }
}
