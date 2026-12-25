using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Models;

namespace RadaTik.Services.Auth;

public interface ILoginIdentityResolver
{
    /// <summary>
    /// يحل حساب الدخول من: اسم مستخدم النظام، البريد، رقم الجوال، أو اسم مستخدم MikroTik للمشترك.
    /// عند تطابق هاتف متعدد يعيد أول مطابقة (للتوافق مع مسارات غير تفاعلية).
    /// واجهة SPA تستخدم ResolveDetailedAsync + SelectedClientId لاختيار الاشتراك صراحة.
    /// </summary>
    Task<ApplicationUser?> ResolveAsync(string? login, CancellationToken cancellationToken = default);

    /// <summary>نفس الحل مع كشف الغموض لعرض شاشة اختيار الاشتراك.</summary>
    Task<LoginResolveResult> ResolveDetailedAsync(string? login, CancellationToken cancellationToken = default);
}

public sealed class LoginIdentityResolver(
    UserManager<ApplicationUser> userManager,
    ApplicationDbContext db) : ILoginIdentityResolver
{
    public async Task<ApplicationUser?> ResolveAsync(string? login, CancellationToken cancellationToken = default)
    {
        LoginResolveResult detailed = await ResolveDetailedAsync(login, cancellationToken);
        if (detailed.User != null)
        {
            return detailed.User;
        }

        if (detailed.IsAmbiguous && detailed.Candidates.Count > 0)
        {
            string? userId = detailed.Candidates[0].ApplicationUserId;
            if (!string.IsNullOrWhiteSpace(userId))
            {
                return await userManager.FindByIdAsync(userId);
            }
        }

        return null;
    }

    public async Task<LoginResolveResult> ResolveDetailedAsync(
        string? login,
        CancellationToken cancellationToken = default)
    {
        string input = (login ?? string.Empty).Trim();
        if (input.Length == 0)
        {
            return LoginResolveResult.NotFound();
        }

        ApplicationUser? user = await userManager.FindByNameAsync(input);
        if (user != null)
        {
            return LoginResolveResult.Single(user);
        }

        user = await userManager.FindByEmailAsync(input);
        if (user != null)
        {
            return LoginResolveResult.Single(user);
        }

        string digits = DigitsOnly(input);
        if (digits.Length >= 8)
        {
            List<LoginSubscriptionCandidate> phoneCandidates =
                await FindCandidatesByPhoneAsync(digits, cancellationToken);
            if (phoneCandidates.Count == 1)
            {
                string? userId = phoneCandidates[0].ApplicationUserId;
                if (!string.IsNullOrWhiteSpace(userId))
                {
                    ApplicationUser? single = await userManager.FindByIdAsync(userId);
                    if (single != null)
                    {
                        return LoginResolveResult.Single(single);
                    }
                }
            }
            else if (phoneCandidates.Count > 1)
            {
                return LoginResolveResult.Ambiguous(phoneCandidates);
            }
        }

        user = await FindUserViaClientUserNameAsync(input, cancellationToken);
        return user != null ? LoginResolveResult.Single(user) : LoginResolveResult.NotFound();
    }

    private async Task<List<LoginSubscriptionCandidate>> FindCandidatesByPhoneAsync(
        string digits,
        CancellationToken cancellationToken)
    {
        string[] tokens = PhoneSearchTokens(digits);
        string t0 = tokens[0];
        string t1 = tokens.Length > 1 ? tokens[1] : t0;
        string t2 = tokens.Length > 2 ? tokens[2] : t0;
        string t3 = tokens.Length > 3 ? tokens[3] : t0;

        List<ApplicationUser> userPhoneHits = await userManager.Users
            .Where(u => u.PhoneNumber != null
                        && u.PhoneNumber != ""
                        && u.ClientId != null
                        && (u.PhoneNumber.Contains(t0)
                            || u.PhoneNumber.Contains(t1)
                            || u.PhoneNumber.Contains(t2)
                            || u.PhoneNumber.Contains(t3)))
            .ToListAsync(cancellationToken);

        HashSet<int> clientIds = userPhoneHits
            .Where(u => PhonesMatch(DigitsOnly(u.PhoneNumber), digits) && u.ClientId.HasValue)
            .Select(u => u.ClientId!.Value)
            .ToHashSet();

        var clientPhoneRows = await db.Clients
            .AsNoTracking()
            .Include(c => c.Network)
            .ThenInclude(n => n!.ParentNetwork)
            .Include(c => c.Profile)
            .Where(c => c.PhoneNumber != null
                        && c.PhoneNumber != ""
                        && (c.PhoneNumber.Contains(t0)
                            || c.PhoneNumber.Contains(t1)
                            || c.PhoneNumber.Contains(t2)
                            || c.PhoneNumber.Contains(t3)))
            .ToListAsync(cancellationToken);

        foreach (Client c in clientPhoneRows.Where(c => PhonesMatch(DigitsOnly(c.PhoneNumber), digits)))
        {
            clientIds.Add(c.Id);
        }

        if (clientIds.Count == 0)
        {
            return [];
        }

        List<Client> clients = await db.Clients
            .AsNoTracking()
            .Include(c => c.Network)
            .ThenInclude(n => n!.ParentNetwork)
            .Include(c => c.Profile)
            .Where(c => clientIds.Contains(c.Id))
            .OrderBy(c => c.UserName)
            .ToListAsync(cancellationToken);

        Dictionary<int, ApplicationUser> usersByClient = await userManager.Users
            .Where(u => u.ClientId != null && clientIds.Contains(u.ClientId.Value))
            .ToDictionaryAsync(u => u.ClientId!.Value, cancellationToken);

        List<LoginSubscriptionCandidate> result = new();
        foreach (Client c in clients)
        {
            if (!usersByClient.TryGetValue(c.Id, out ApplicationUser? portalUser))
            {
                continue;
            }

            result.Add(new LoginSubscriptionCandidate
            {
                ClientId = c.Id,
                ApplicationUserId = portalUser.Id,
                PortalUserName = portalUser.UserName,
                PppoeUserName = c.UserName,
                DisplayName = c.Name,
                NetworkName = c.Network?.Name,
                CompanyName = c.Network?.ParentNetwork?.Name ?? c.Network?.Name,
                ProfileName = c.Profile?.Name ?? c.ProfileName,
                AccountExpirationDate = c.AccountExpirationDate
            });
        }

        return result;
    }

    private async Task<ApplicationUser?> FindUserViaClientUserNameAsync(
        string userName,
        CancellationToken cancellationToken)
    {
        string lowered = userName.ToLowerInvariant();
        int? clientId = await db.Clients
            .AsNoTracking()
            .Where(c => c.UserName != null && c.UserName.ToLower() == lowered)
            .Select(c => (int?)c.Id)
            .FirstOrDefaultAsync(cancellationToken);

        if (!clientId.HasValue)
        {
            return null;
        }

        return await userManager.Users.FirstOrDefaultAsync(u => u.ClientId == clientId.Value, cancellationToken);
    }

    public static string DigitsOnly(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? string.Empty
            : new string(value.Where(char.IsDigit).ToArray());

    public static string[] PhoneSearchTokens(string digits)
    {
        var set = new HashSet<string>(StringComparer.Ordinal) { digits };
        string needle = digits.Length <= 9 ? digits : digits[^9..];
        set.Add(needle);

        if (digits.StartsWith("963", StringComparison.Ordinal) && digits.Length > 3)
        {
            set.Add("0" + digits[3..]);
        }

        if (digits.StartsWith('0') && digits.Length > 1)
        {
            set.Add("963" + digits[1..]);
        }

        return set.ToArray();
    }

    public static bool PhonesMatch(string leftDigits, string rightDigits)
    {
        if (string.IsNullOrEmpty(leftDigits) || string.IsNullOrEmpty(rightDigits))
        {
            return false;
        }

        if (string.Equals(leftDigits, rightDigits, StringComparison.Ordinal))
        {
            return true;
        }

        string leftKey = NormalizePhoneKey(leftDigits);
        string rightKey = NormalizePhoneKey(rightDigits);
        if (leftKey.Length >= 8
            && rightKey.Length >= 8
            && string.Equals(leftKey, rightKey, StringComparison.Ordinal))
        {
            return true;
        }

        const int minSuffix = 9;
        if (leftDigits.Length >= minSuffix && rightDigits.Length >= minSuffix)
        {
            string shorter = leftDigits.Length <= rightDigits.Length ? leftDigits : rightDigits;
            string longer = leftDigits.Length <= rightDigits.Length ? rightDigits : leftDigits;
            if (longer.EndsWith(shorter, StringComparison.Ordinal))
            {
                return true;
            }
        }

        if (leftKey.Length >= minSuffix && rightKey.Length >= minSuffix)
        {
            string shorter = leftKey.Length <= rightKey.Length ? leftKey : rightKey;
            string longer = leftKey.Length <= rightKey.Length ? rightKey : leftKey;
            return longer.EndsWith(shorter, StringComparison.Ordinal);
        }

        return false;
    }

    public static string NormalizePhoneKey(string digits)
    {
        if (digits.StartsWith("963", StringComparison.Ordinal) && digits.Length > 3)
        {
            digits = digits[3..];
        }

        if (digits.StartsWith('0') && digits.Length > 1)
        {
            digits = digits[1..];
        }

        return digits;
    }
}
