using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using global::RadaTik.Constants;
using global::RadaTik.Data;
using global::RadaTik.Helpers;
using global::RadaTik.Models;
using global::RadaTik.Security;
using global::RadaTik.Services;
using System.Security.Cryptography;

namespace RadaTik.Areas.SystemAdmin.Controllers;

public partial class JoinRequestsController
{

    private static string ExtractValue(string? source, params string[] labels)
    {
        if (string.IsNullOrWhiteSpace(source) || labels.Length == 0)
        {
            return string.Empty;
        }

        foreach (string label in labels)
        {
            int idx = source.IndexOf(label, StringComparison.OrdinalIgnoreCase);
            if (idx < 0)
            {
                continue;
            }

            string value = source[(idx + label.Length)..].Trim();
            int lineBreak = value.IndexOfAny(new[] { '\r', '\n' });
            if (lineBreak >= 0)
            {
                value = value[..lineBreak].Trim();
            }

            if (!string.IsNullOrWhiteSpace(value))
            {
                return value;
            }
        }
        return string.Empty;
    }

    private static string SanitizeUserName(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return "network_admin";
        }

        string filtered = new string(raw.Trim().Where(ch => char.IsLetterOrDigit(ch) || ch == '.' || ch == '_' || ch == '-').ToArray());
        return string.IsNullOrWhiteSpace(filtered) ? "network_admin" : filtered;
    }

    private async Task<string> EnsureAvailableUserNameAsync(string baseUserName)
    {
        string candidate = baseUserName;
        ApplicationUser? exists = await _userManager.FindByNameAsync(candidate);
        if (exists == null)
        {
            return candidate;
        }

        for (int i = 0; i < 20; i++)
        {
            candidate = $"{baseUserName}{RandomNumberGenerator.GetInt32(100, 999)}";
            exists = await _userManager.FindByNameAsync(candidate);
            if (exists == null)
            {
                return candidate;
            }
        }

        return $"{baseUserName}{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}";
    }

    private static string GenerateTemporaryPassword()
    {
        char upper = (char)('A' + RandomNumberGenerator.GetInt32(0, 26));
        char lower = (char)('a' + RandomNumberGenerator.GetInt32(0, 26));
        char digit = (char)('0' + RandomNumberGenerator.GetInt32(0, 10));
        char[] symbols = new[] { '@', '#', '!', '$', '%' };
        char symbol = symbols[RandomNumberGenerator.GetInt32(0, symbols.Length)];
        int suffix = RandomNumberGenerator.GetInt32(10000, 99999);
        return $"Rt{upper}{lower}{digit}{symbol}{suffix}";
    }
}
