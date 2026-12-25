using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using RadaTik.Models;

namespace RadaTik.Domain.Clients;

/// <summary>عرض قالب عقد الانضمام بمتغيرات {{Name}}.</summary>
public static class ContractTemplateRenderer
{
    public static IReadOnlyDictionary<string, string> VariableLabels { get; } =
        new Dictionary<string, string>
        {
            ["{{SubscriberName}}"] = "اسم المشترك",
            ["{{FatherName}}"] = "اسم الأب",
            ["{{NationalID}}"] = "الرقم الوطني",
            ["{{PhoneNumber}}"] = "رقم الهاتف",
            ["{{Address}}"] = "العنوان / مكان السكن",
            ["{{SubscriberNumber}}"] = "رقم المشترك (SID)",
            ["{{ClientUserName}}"] = "اسم مستخدم المشترك",
            ["{{ContractDate}}"] = "تاريخ تحرير العقد",
            ["{{SignatureDate}}"] = "تاريخ التوقيع",
            ["{{SubscriptionStartDate}}"] = "تاريخ الاشتراك",
            ["{{SubscriptionEndDate}}"] = "تاريخ انتهاء الاشتراك",
            ["{{DueDate}}"] = "تاريخ الاستحقاق",
            ["{{ProfileName}}"] = "اسم البروفايل",
            ["{{Speed}}"] = "السرعة",
            ["{{MonthlyFee}}"] = "الاشتراك الشهري",
            ["{{InstallationFee}}"] = "رسوم التركيب",
            ["{{ProvidedDevices}}"] = "الأجهزة المقدَّمة",
            ["{{NetworkName}}"] = "اسم الشبكة",
            ["{{AuthorizedSignatory}}"] = "المفوض بالتوقيع"
        };

    public static string Render(
        string? template,
        Client client,
        DateTime contractDate,
        IReadOnlyDictionary<string, string>? extras = null)
    {
        Profile? profile = client.Profile;
        string profileName = profile?.Name ?? client.ProfileName ?? "-";
        string networkName = client.Network?.Name ?? "-";
        string speed = FormatSpeed(profile);
        string monthlyFee = FormatMonthlyFee(profile);
        string dueDate = (client.NextBillingDate ?? client.AccountExpirationDate)?.ToString("yyyy/MM/dd") ?? "-";
        string address = FormatAddress(client);
        string providedDevices = FormatProvidedDevices(profile);
        string authorized = FormatAuthorizedSignatory(client);
        string contractDateText = contractDate.ToString("yyyy/MM/dd");

        Dictionary<string, string> replacements = new(StringComparer.Ordinal)
        {
            ["{{SubscriberName}}"] = NullDash(client.Name),
            ["{{FatherName}}"] = ExtractFatherName(client.Name),
            ["{{NationalID}}"] = NullDash(client.SID),
            ["{{PhoneNumber}}"] = NullDash(client.PhoneNumber),
            ["{{Address}}"] = address,
            ["{{SubscriberNumber}}"] = NullDash(client.SID),
            ["{{ClientUserName}}"] = NullDash(client.UserName),
            ["{{ContractDate}}"] = contractDateText,
            ["{{SignatureDate}}"] = contractDateText,
            ["{{SubscriptionStartDate}}"] = client.ServiceStartDate?.ToString("yyyy/MM/dd") ?? "-",
            ["{{SubscriptionEndDate}}"] = client.AccountExpirationDate?.ToString("yyyy/MM/dd") ?? "-",
            ["{{DueDate}}"] = dueDate,
            ["{{ProfileName}}"] = profileName,
            ["{{Speed}}"] = speed,
            ["{{MonthlyFee}}"] = monthlyFee,
            ["{{InstallationFee}}"] = "-",
            ["{{ProvidedDevices}}"] = providedDevices,
            ["{{NetworkName}}"] = networkName,
            ["{{AuthorizedSignatory}}"] = authorized
        };

        if (extras != null)
        {
            foreach (KeyValuePair<string, string> pair in extras)
            {
                if (string.IsNullOrWhiteSpace(pair.Key))
                {
                    continue;
                }

                replacements[pair.Key] = string.IsNullOrWhiteSpace(pair.Value) ? "-" : pair.Value.Trim();
            }
        }

        string rendered = template ?? string.Empty;
        foreach (KeyValuePair<string, string> pair in replacements)
        {
            rendered = rendered.Replace(pair.Key, WebUtility.HtmlEncode(pair.Value), StringComparison.Ordinal);
        }

        return rendered;
    }

    public static IReadOnlyList<string> FindUnknownVariables(string? template, IEnumerable<string> allowedVariables)
    {
        if (string.IsNullOrWhiteSpace(template))
        {
            return Array.Empty<string>();
        }

        HashSet<string> allowed = new(allowedVariables, StringComparer.Ordinal);
        List<string> found = Regex.Matches(template, @"\{\{[^{}]+\}\}")
            .Select(m => m.Value)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        return found.Where(v => !allowed.Contains(v)).ToList();
    }

    private static string NullDash(string? value) =>
        string.IsNullOrWhiteSpace(value) ? "-" : value.Trim();

    private static string ExtractFatherName(string? fullName)
    {
        if (string.IsNullOrWhiteSpace(fullName))
        {
            return "-";
        }

        string[] parts = fullName.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return parts.Length >= 2 ? parts[1] : "-";
    }

    private static string FormatAddress(Client client)
    {
        if (!string.IsNullOrWhiteSpace(client.ResidenceAddress))
        {
            return client.ResidenceAddress.Trim();
        }

        List<string> parts = new();
        if (!string.IsNullOrWhiteSpace(client.Building))
        {
            parts.Add($"بناء {client.Building.Trim()}");
        }

        if (!string.IsNullOrWhiteSpace(client.Floor))
        {
            parts.Add($"طابق {client.Floor.Trim()}");
        }

        return parts.Count > 0 ? string.Join(" — ", parts) : "-";
    }

    private static string FormatSpeed(Profile? profile)
    {
        if (profile == null)
        {
            return "-";
        }

        string download = profile.DownloadSpeedDisplay;
        if (profile.UploadSpeed.HasValue)
        {
            return $"{download} / رفع {profile.EffectiveUploadSpeedDisplay}";
        }

        return string.IsNullOrWhiteSpace(download) ? "-" : download;
    }

    private static string FormatMonthlyFee(Profile? profile)
    {
        if (profile == null)
        {
            return "-";
        }

        return string.Format(
            CultureInfo.GetCultureInfo("ar-SY"),
            "{0:N0} ل.س",
            profile.PriceWithVAT);
    }

    private static string FormatProvidedDevices(Profile? profile)
    {
        if (profile == null)
        {
            return "-";
        }

        if (profile.MaxDevices > 0)
        {
            if (profile.MinDevices > 0 && profile.MinDevices != profile.MaxDevices)
            {
                return $"{profile.MinDevices}–{profile.MaxDevices} جهاز";
            }

            return $"{profile.MaxDevices} جهاز";
        }

        if (profile.IPTVDevices.HasValue && profile.IPTVDevices.Value > 0)
        {
            return $"{profile.IPTVDevices.Value} جهاز IPTV";
        }

        return "-";
    }

    private static string FormatAuthorizedSignatory(Client client)
    {
        ApplicationUser? manager = client.Network?.ManagerUser;
        if (manager == null)
        {
            return "-";
        }

        if (!string.IsNullOrWhiteSpace(manager.FullName))
        {
            return manager.FullName.Trim();
        }

        if (!string.IsNullOrWhiteSpace(manager.UserName))
        {
            return manager.UserName.Trim();
        }

        return "-";
    }
}
