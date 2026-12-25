using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Domain.ValueObjects;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Services.Auth;

namespace RadaTik.Services.Clients;

public enum ClientPhoneDuplicateKind
{
    None = 0,
    SameCompany = 1,
    OtherCompany = 2
}

public enum ClientIdentityDuplicateField
{
    Phone = 1,
    Sid = 2
}

public sealed class ClientPhoneDuplicateMatch
{
    public int ClientId { get; init; }
    public string? UserName { get; init; }
    public string? DisplayName { get; init; }
    public string? NetworkName { get; init; }
    public string? CompanyName { get; init; }
    public int? NetworkId { get; init; }
    public string? PhoneNumber { get; init; }
    public string? Sid { get; init; }
    public decimal Balance { get; init; }
    public DateTime? AccountExpirationDate { get; init; }
    public DateTime? LastRenewalDate { get; init; }
    public bool IsActive { get; init; }
    public string? ConnectionStatus { get; init; }
}

public sealed class ClientPhoneDuplicateResult
{
    public ClientPhoneDuplicateKind Kind { get; init; } = ClientPhoneDuplicateKind.None;
    public ClientIdentityDuplicateField Field { get; init; } = ClientIdentityDuplicateField.Phone;
    public ClientPhoneDuplicateMatch? Match { get; init; }
    public string? Message { get; init; }

    public static ClientPhoneDuplicateResult None() => new();

    public bool RequiresOtherCompanyAcknowledgement =>
        Kind == ClientPhoneDuplicateKind.OtherCompany;

    public bool BlocksSave => Kind == ClientPhoneDuplicateKind.SameCompany;
}

public sealed class ClientIdentityDuplicateGroup
{
    public ClientIdentityDuplicateField Field { get; init; }
    public string NormalizedKey { get; init; } = string.Empty;
    public string DisplayKey { get; init; } = string.Empty;
    public IReadOnlyList<ClientPhoneDuplicateMatch> Members { get; init; } =
        Array.Empty<ClientPhoneDuplicateMatch>();
}

public interface IClientPhoneDuplicateService
{
    Task<ClientPhoneDuplicateResult> CheckAsync(
        string? phoneNumber,
        int networkId,
        int? excludeClientId = null,
        CancellationToken ct = default);

    Task<ClientPhoneDuplicateResult> CheckSidAsync(
        string? sid,
        int networkId,
        int? excludeClientId = null,
        CancellationToken ct = default);

    /// <summary>تقرير محاسبي/تشغيلي لتكرارات الهوية داخل نطاق الشركة الحالية.</summary>
    Task<IReadOnlyList<ClientIdentityDuplicateGroup>> ListCompanyDuplicatesAsync(
        int networkId,
        CancellationToken ct = default);
}

public sealed class ClientPhoneDuplicateService(ApplicationDbContext db) : IClientPhoneDuplicateService
{
    private sealed record ClientIdentityRow(
        int Id,
        string? UserName,
        string? Name,
        string? PhoneNumber,
        string? SID,
        int? NetworkId,
        decimal Balance,
        DateTime? AccountExpirationDate,
        DateTime? LastRenewalDate,
        bool IsActive,
        string? ConnectionStatus,
        string? NetworkName,
        string? ParentName);

    public Task<ClientPhoneDuplicateResult> CheckAsync(
        string? phoneNumber,
        int networkId,
        int? excludeClientId = null,
        CancellationToken ct = default) =>
        CheckPhoneInternalAsync(phoneNumber, networkId, excludeClientId, ct);

    public async Task<ClientPhoneDuplicateResult> CheckSidAsync(
        string? sid,
        int networkId,
        int? excludeClientId = null,
        CancellationToken ct = default)
    {
        var parsed = SubscriberSid.TryCreate(sid);
        if (!parsed.IsSuccess)
        {
            return ClientPhoneDuplicateResult.None();
        }

        string normalized = parsed.Value!.Value;
        List<int> companyScope =
            await PricingChargeHelper.GetCompanyScopeNetworkIdsForSelectedAsync(db, networkId, ct);

        // Filter on entity columns first — EF cannot translate Where after projecting CLR records.
        List<ClientIdentityRow> rows = await ProjectIdentityRows(
                db.Clients.Where(c =>
                    c.SID != null
                    && c.SID != ""
                    && (!excludeClientId.HasValue || c.Id != excludeClientId.Value)
                    && c.SID == normalized))
            .Take(50)
            .ToListAsync(ct);

        return BuildResult(
            rows,
            companyScope,
            ClientIdentityDuplicateField.Sid,
            sameCompanyMessage: (m) =>
                $"رقم المشترك (SID) مستخدم مسبقاً داخل نفس الشركة للمشترك «{m.DisplayName}» " +
                $"(اسم المستخدم: {m.UserName}، الشبكة: {m.NetworkName}). لا يمكن تكراره محاسبياً.",
            otherCompanyMessage: (m) =>
                $"هذا الـ SID مسجّل لدى شركة أخرى («{m.CompanyName}» — مشترك: {m.DisplayName} / {m.UserName}). " +
                "أكّد للمتابعة إن كنت متأكداً من الفصل المحاسبي بين الشركتين.");
    }

    public async Task<IReadOnlyList<ClientIdentityDuplicateGroup>> ListCompanyDuplicatesAsync(
        int networkId,
        CancellationToken ct = default)
    {
        List<int> companyScope =
            await PricingChargeHelper.GetCompanyScopeNetworkIdsForSelectedAsync(db, networkId, ct);

        List<ClientIdentityRow> clients = await ProjectIdentityRows(
                db.Clients.Where(c => c.NetworkId.HasValue && companyScope.Contains(c.NetworkId.Value)))
            .ToListAsync(ct);

        List<ClientIdentityDuplicateGroup> groups = [];

        foreach (var g in clients
                     .Select(c => (Row: c, Key: LoginIdentityResolver.NormalizePhoneKey(
                         LoginIdentityResolver.DigitsOnly(c.PhoneNumber))))
                     .Where(x => x.Key.Length >= 8)
                     .GroupBy(x => x.Key)
                     .Where(g => g.Count() > 1)
                     .OrderByDescending(g => g.Count()))
        {
            groups.Add(new ClientIdentityDuplicateGroup
            {
                Field = ClientIdentityDuplicateField.Phone,
                NormalizedKey = g.Key,
                DisplayKey = g.First().Row.PhoneNumber ?? g.Key,
                Members = g.Select(x => ToMatch(x.Row)).OrderBy(m => m.UserName).ToList()
            });
        }

        foreach (var g in clients
                     .Where(c => !string.IsNullOrWhiteSpace(c.SID))
                     .GroupBy(c => c.SID!.Trim())
                     .Where(g => g.Count() > 1)
                     .OrderByDescending(g => g.Count()))
        {
            groups.Add(new ClientIdentityDuplicateGroup
            {
                Field = ClientIdentityDuplicateField.Sid,
                NormalizedKey = g.Key,
                DisplayKey = g.Key,
                Members = g.Select(ToMatch).OrderBy(m => m.UserName).ToList()
            });
        }

        return groups;
    }

    private static IQueryable<ClientIdentityRow> ProjectIdentityRows(IQueryable<Client> source) =>
        source
            .AsNoTracking()
            .Select(c => new ClientIdentityRow(
                c.Id,
                c.UserName,
                c.Name,
                c.PhoneNumber,
                c.SID,
                c.NetworkId,
                c.Balance,
                c.AccountExpirationDate,
                c.LastRenewalDate,
                c.IsActive,
                c.ConnectionStatus,
                c.Network != null ? c.Network.Name : null,
                c.Network != null && c.Network.ParentNetwork != null
                    ? c.Network.ParentNetwork.Name
                    : null));

    private async Task<ClientPhoneDuplicateResult> CheckPhoneInternalAsync(
        string? phoneNumber,
        int networkId,
        int? excludeClientId,
        CancellationToken ct)
    {
        string digits = LoginIdentityResolver.DigitsOnly(phoneNumber);
        if (digits.Length < 8)
        {
            return ClientPhoneDuplicateResult.None();
        }

        List<int> companyScope =
            await PricingChargeHelper.GetCompanyScopeNetworkIdsForSelectedAsync(db, networkId, ct);

        string[] tokens = LoginIdentityResolver.PhoneSearchTokens(digits);
        string t0 = tokens[0];
        string t1 = tokens.Length > 1 ? tokens[1] : t0;
        string t2 = tokens.Length > 2 ? tokens[2] : t0;
        string t3 = tokens.Length > 3 ? tokens[3] : t0;

        // Filter on Client.PhoneNumber before projecting — avoids EF translation failure on CLR records.
        List<ClientIdentityRow> candidates = await ProjectIdentityRows(
                db.Clients.Where(c =>
                    c.PhoneNumber != null
                    && c.PhoneNumber != ""
                    && (!excludeClientId.HasValue || c.Id != excludeClientId.Value)
                    && (c.PhoneNumber.Contains(t0)
                        || c.PhoneNumber.Contains(t1)
                        || c.PhoneNumber.Contains(t2)
                        || c.PhoneNumber.Contains(t3))))
            .Take(200)
            .ToListAsync(ct);

        List<ClientIdentityRow> matches = candidates
            .Where(c => LoginIdentityResolver.PhonesMatch(
                LoginIdentityResolver.DigitsOnly(c.PhoneNumber),
                digits))
            .ToList();

        return BuildResult(
            matches,
            companyScope,
            ClientIdentityDuplicateField.Phone,
            sameCompanyMessage: (m) =>
                $"رقم الجوال مستخدم مسبقاً داخل نفس الشركة للمشترك «{m.DisplayName}» " +
                $"(اسم المستخدم: {m.UserName}، الشبكة: {m.NetworkName}). " +
                "لا يمكن تكراره لضمان وضوح التحصيل والمحاسبة.",
            otherCompanyMessage: (m) =>
                $"هذا الرقم مسجّل لدى شركة أخرى («{m.CompanyName}» — مشترك: {m.DisplayName} / {m.UserName}). " +
                "أكّد للمتابعة إن كنت متأكداً من الفصل المحاسبي بين الشركتين.");
    }

    private static ClientPhoneDuplicateResult BuildResult(
        IReadOnlyList<ClientIdentityRow> matches,
        IReadOnlyList<int> companyScope,
        ClientIdentityDuplicateField field,
        Func<ClientPhoneDuplicateMatch, string> sameCompanyMessage,
        Func<ClientPhoneDuplicateMatch, string> otherCompanyMessage)
    {
        if (matches.Count == 0)
        {
            return ClientPhoneDuplicateResult.None();
        }

        ClientIdentityRow? sameCompany = matches
            .Where(c => c.NetworkId.HasValue && companyScope.Contains(c.NetworkId.Value))
            .OrderByDescending(c => c.Id)
            .FirstOrDefault();

        if (sameCompany != null)
        {
            ClientPhoneDuplicateMatch match = ToMatch(sameCompany);
            return new ClientPhoneDuplicateResult
            {
                Kind = ClientPhoneDuplicateKind.SameCompany,
                Field = field,
                Match = match,
                Message = sameCompanyMessage(match)
            };
        }

        ClientPhoneDuplicateMatch otherMatch = ToMatch(matches.OrderByDescending(c => c.Id).First());
        return new ClientPhoneDuplicateResult
        {
            Kind = ClientPhoneDuplicateKind.OtherCompany,
            Field = field,
            Match = otherMatch,
            Message = otherCompanyMessage(otherMatch)
        };
    }

    private static ClientPhoneDuplicateMatch ToMatch(ClientIdentityRow row) =>
        new()
        {
            ClientId = row.Id,
            UserName = row.UserName,
            DisplayName = row.Name,
            NetworkName = row.NetworkName,
            CompanyName = row.ParentName ?? row.NetworkName ?? "—",
            NetworkId = row.NetworkId,
            PhoneNumber = row.PhoneNumber,
            Sid = row.SID,
            Balance = row.Balance,
            AccountExpirationDate = row.AccountExpirationDate,
            LastRenewalDate = row.LastRenewalDate,
            IsActive = row.IsActive,
            ConnectionStatus = row.ConnectionStatus
        };
}
