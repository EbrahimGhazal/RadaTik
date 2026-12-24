using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Security;

namespace RadaTik.Services.Auth;

/// <summary>
/// يزامن حساب دخول البوابة مع كلمة مرور المشترك في MikroTik عند تطابق بيانات الدخول.
/// </summary>
public interface IClientPortalCredentialAligner
{
    /// <summary>
    /// إن وُجد مشترك باسم الدخول وكلمة مرور مطابقة، يضمن وجود <see cref="ApplicationUser"/> بنفس الكلمة.
    /// </summary>
    Task<ApplicationUser?> EnsureFromClientCredentialsAsync(
        string? login,
        string? password,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// إن فشل تحقق Identity وطابقت كلمة المرور حقل المشترك، يعيد ضبط هاش البوابة عليها.
    /// </summary>
    Task<bool> TrySyncPasswordFromLinkedClientAsync(
        ApplicationUser user,
        string? password,
        CancellationToken cancellationToken = default);
}

public sealed class ClientPortalCredentialAligner(
    UserManager<ApplicationUser> userManager,
    ApplicationDbContext db,
    ILogger<ClientPortalCredentialAligner> logger) : IClientPortalCredentialAligner
{
    public async Task<ApplicationUser?> EnsureFromClientCredentialsAsync(
        string? login,
        string? password,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(login) || string.IsNullOrEmpty(password))
        {
            return null;
        }

        string input = login.Trim();
        string lowered = input.ToLowerInvariant();

        Client? client = await db.Clients
            .AsNoTracking()
            .Where(c => c.UserName != null && c.UserName.ToLower() == lowered)
            .FirstOrDefaultAsync(cancellationToken);

        if (client == null || !string.Equals(client.Password, password, StringComparison.Ordinal))
        {
            return null;
        }

        if (!ClientPasswordRules.MeetsMinimum(password))
        {
            logger.LogInformation(
                "رُفض إنشاء حساب بوابة للمشترك {UserName}: كلمة مرور MikroTik أقصر من حد البوابة",
                client.UserName);
            return null;
        }

        ApplicationUser? existing = await userManager.Users
            .FirstOrDefaultAsync(u => u.ClientId == client.Id, cancellationToken);

        if (existing != null)
        {
            await SyncPasswordAsync(existing, password);
            return existing;
        }

        ApplicationUser? byName = await userManager.FindByNameAsync(client.UserName!);
        if (byName != null)
        {
            if (byName.ClientId.HasValue && byName.ClientId != client.Id)
            {
                logger.LogWarning(
                    "تعذر ربط المشترك {ClientId} بحساب {UserName}: الاسم مستخدم لحساب آخر",
                    client.Id,
                    client.UserName);
                return null;
            }

            byName.ClientId = client.Id;
            byName.NetworkId = client.NetworkId;
            byName.IsActive = client.IsActive;
            byName.FullName = string.IsNullOrWhiteSpace(client.Name) ? byName.FullName : client.Name;
            if (!string.IsNullOrWhiteSpace(client.PhoneNumber))
            {
                byName.PhoneNumber = client.PhoneNumber;
            }

            await userManager.UpdateAsync(byName);
            await SyncPasswordAsync(byName, password);

            if (!await userManager.IsInRoleAsync(byName, "Client"))
            {
                await userManager.AddToRoleAsync(byName, "Client");
            }

            return byName;
        }

        string userEmail = client.UserName!.Contains('@', StringComparison.Ordinal)
            ? client.UserName
            : $"{client.UserName}@radatik.local";

        ApplicationUser appUser = new()
        {
            UserName = client.UserName,
            Email = userEmail,
            FullName = client.Name ?? client.UserName,
            PhoneNumber = client.PhoneNumber ?? "0",
            CreatedDate = DateTime.Now,
            IsActive = client.IsActive,
            ClientId = client.Id,
            NetworkId = client.NetworkId,
            MustChangePassword = false
        };

        IdentityResult createResult = await userManager.CreateAsync(appUser, password);
        if (!createResult.Succeeded)
        {
            logger.LogWarning(
                "تعذر إنشاء حساب بوابة للمشترك {UserName}: {Errors}",
                client.UserName,
                string.Join(", ", createResult.Errors.Select(e => e.Description)));
            return null;
        }

        await userManager.AddToRoleAsync(appUser, "Client");
        logger.LogInformation("تم إنشاء حساب بوابة للمشترك {UserName} من بيانات MikroTik", client.UserName);
        return appUser;
    }

    public async Task<bool> TrySyncPasswordFromLinkedClientAsync(
        ApplicationUser user,
        string? password,
        CancellationToken cancellationToken = default)
    {
        if (user.ClientId is not int clientId || string.IsNullOrEmpty(password))
        {
            return false;
        }

        string? clientPassword = await db.Clients
            .AsNoTracking()
            .Where(c => c.Id == clientId)
            .Select(c => c.Password)
            .FirstOrDefaultAsync(cancellationToken);

        if (!string.Equals(clientPassword, password, StringComparison.Ordinal))
        {
            return false;
        }

        if (!ClientPasswordRules.MeetsMinimum(password)
            && !await userManager.CheckPasswordAsync(user, password))
        {
            return false;
        }

        return await SyncPasswordAsync(user, password);
    }

    private async Task<bool> SyncPasswordAsync(ApplicationUser user, string password)
    {
        if (await userManager.CheckPasswordAsync(user, password))
        {
            await ClearLoginFrictionAsync(user);
            return true;
        }

        string token = await userManager.GeneratePasswordResetTokenAsync(user);
        IdentityResult resetResult = await userManager.ResetPasswordAsync(user, token, password);
        if (!resetResult.Succeeded)
        {
            logger.LogWarning(
                "تعذر مزامنة كلمة مرور البوابة للمستخدم {UserName}: {Errors}",
                user.UserName,
                string.Join(", ", resetResult.Errors.Select(e => e.Description)));
            return false;
        }

        await ClearLoginFrictionAsync(user);
        logger.LogInformation("تمت مزامنة كلمة مرور البوابة من MikroTik للمستخدم {UserName}", user.UserName);
        return true;
    }

    private async Task ClearLoginFrictionAsync(ApplicationUser user)
    {
        if (user.MustChangePassword)
        {
            user.MustChangePassword = false;
            await userManager.UpdateAsync(user);
        }

        if (await userManager.IsLockedOutAsync(user))
        {
            await userManager.SetLockoutEndDateAsync(user, null);
        }

        if (await userManager.GetAccessFailedCountAsync(user) > 0)
        {
            await userManager.ResetAccessFailedCountAsync(user);
        }
    }
}
