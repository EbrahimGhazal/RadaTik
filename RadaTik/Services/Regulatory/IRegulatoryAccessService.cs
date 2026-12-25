using RadaTik.Models;
using RadaTik.Models.Regulatory;

namespace RadaTik.Services.Regulatory;

public sealed class RegulatoryAdminPage
{
    public int CompanyNetworkId { get; init; }
    public string CompanyName { get; init; } = string.Empty;
    public RegulatoryDisclosurePolicy Policy { get; init; } = null!;
    public IReadOnlyList<RegulatoryAccessAccountRow> Accounts { get; init; } = [];
    public IReadOnlyList<RegulatoryPickItem> AllSectors { get; init; } = [];
    public IReadOnlyList<RegulatoryPickItem> AllServers { get; init; } = [];
    public IReadOnlyList<RegulatoryPickItem> AllClients { get; init; } = [];
    public IReadOnlyList<RegulatoryPickItem> AllEmployees { get; init; } = [];
    public HashSet<string> SelectedSectorKeys { get; init; } = [];
    public HashSet<string> SelectedServerKeys { get; init; } = [];
    public HashSet<string> SelectedClientKeys { get; init; } = [];
    public HashSet<string> SelectedClientServerKeys { get; init; } = [];
    public HashSet<string> SelectedEmployeeKeys { get; init; } = [];
    public IReadOnlyDictionary<string, int> ClientCountByServerKey { get; init; } =
        new Dictionary<string, int>();
    public IReadOnlyList<RegulatoryAccessAuditLog> RecentAudits { get; init; } = [];
}

public sealed class RegulatoryAccessAccountRow
{
    public int Id { get; init; }
    public string UserId { get; init; } = string.Empty;
    public string UserName { get; init; } = string.Empty;
    public string? FullName { get; init; }
    public string DisplayLabel { get; init; } = string.Empty;
    public bool IsActive { get; init; }
    public DateTime? ExpiresAtUtc { get; init; }
    public DateTime CreatedAtUtc { get; init; }
    public string? Notes { get; init; }
}

public sealed class RegulatoryPickItem
{
    public string Key { get; init; } = string.Empty;
    public string Label { get; init; } = string.Empty;
    public string? Meta { get; init; }
}

public sealed class RegulatoryPortalDashboard
{
    public string CompanyName { get; init; } = string.Empty;
    public string DisplayLabel { get; init; } = string.Empty;
    public bool CanViewSectors { get; init; }
    public bool CanViewServers { get; init; }
    public bool CanViewClients { get; init; }
    public bool CanViewEmployees { get; init; }
    public int SectorCount { get; init; }
    public int ServerCount { get; init; }
    public int ClientCount { get; init; }
    public int EmployeeCount { get; init; }
}

public sealed class RegulatoryPortalSectorRow
{
    public int Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public double? Latitude { get; init; }
    public double? Longitude { get; init; }
    public double Direction { get; init; }
    public bool ShowLocation { get; init; }
    public int? NetworkId { get; init; }
}

public sealed class RegulatoryPortalServerRow
{
    public int Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public string Host { get; init; } = string.Empty;
    public int? NetworkId { get; init; }
}

public sealed class RegulatoryPortalClientRow
{
    public int Id { get; init; }
    public string? Name { get; init; }
    public string? Sid { get; init; }
    public string? UserName { get; init; }
    public string? Phone { get; init; }
    public string? Address { get; init; }
    public bool IsActive { get; init; }
    public int? ServerId { get; init; }
    public int? SectorId { get; init; }
}

public sealed class RegulatoryPortalEmployeeRow
{
    public string UserId { get; init; } = string.Empty;
    public string? FullName { get; init; }
    public string? UserName { get; init; }
    public string? Email { get; init; }
    public string? Phone { get; init; }
    public bool IsActive { get; init; }
}

public sealed class RegulatoryCreateAccountCommand
{
    public string UserName { get; init; } = string.Empty;
    public string Password { get; init; } = string.Empty;
    public string? FullName { get; init; }
    public string DisplayLabel { get; init; } = "الهيئة الناظمة للاتصالات والبريد";
    public DateTime? ExpiresAtUtc { get; init; }
    public string? Notes { get; init; }
}

public sealed class RegulatoryPolicySaveCommand
{
    public RegulatoryScopeMode SectorsScope { get; init; }
    public RegulatoryScopeMode ServersScope { get; init; }
    public RegulatoryScopeMode ClientsScope { get; init; }
    public RegulatoryScopeMode EmployeesScope { get; init; }
    public bool ShowClientPhone { get; init; }
    public bool ShowClientAddress { get; init; }
    public bool ShowClientSid { get; init; } = true;
    public bool ShowSectorLocations { get; init; }
    public bool AutoIncludeNewClientsOnServers { get; init; }
    public bool ShowEmployeePhone { get; init; }
    public bool ShowEmployeeEmail { get; init; }
    public IReadOnlyList<string> SectorKeys { get; init; } = [];
    public IReadOnlyList<string> ServerKeys { get; init; } = [];
    public IReadOnlyList<string> ClientKeys { get; init; } = [];
    public IReadOnlyList<string> ClientServerKeys { get; init; } = [];
    public IReadOnlyList<string> EmployeeKeys { get; init; } = [];
}

public interface IRegulatoryAccessService
{
    Task<int?> ResolveCompanyNetworkIdAsync(int selectedNetworkId, CancellationToken ct = default);

    Task<RegulatoryAdminPage?> GetAdminPageAsync(int selectedNetworkId, CancellationToken ct = default);

    Task<(bool Ok, string Message)> CreateAccountAsync(
        int selectedNetworkId,
        string createdByUserId,
        RegulatoryCreateAccountCommand command,
        CancellationToken ct = default);

    Task<(bool Ok, string Message)> SetAccountActiveAsync(
        int selectedNetworkId,
        int accountId,
        bool isActive,
        CancellationToken ct = default);

    Task<(bool Ok, string Message)> SavePolicyAsync(
        int selectedNetworkId,
        string updatedByUserId,
        RegulatoryPolicySaveCommand command,
        CancellationToken ct = default);

    Task<(bool Ok, string Message, RegulatoryAccessAccount? Account)> GetActiveAccessForUserAsync(
        string userId,
        CancellationToken ct = default);

    Task<RegulatoryPortalDashboard?> GetPortalDashboardAsync(string userId, CancellationToken ct = default);

    Task<IReadOnlyList<RegulatoryPortalSectorRow>> GetPortalSectorsAsync(string userId, CancellationToken ct = default);

    Task<IReadOnlyList<RegulatoryPortalServerRow>> GetPortalServersAsync(string userId, CancellationToken ct = default);

    Task<IReadOnlyList<RegulatoryPortalClientRow>> GetPortalClientsAsync(string userId, CancellationToken ct = default);

    Task<IReadOnlyList<RegulatoryPortalEmployeeRow>> GetPortalEmployeesAsync(string userId, CancellationToken ct = default);

    Task LogAccessAsync(
        int companyNetworkId,
        string? userId,
        string? userName,
        string action,
        string? resourceType = null,
        string? resourceId = null,
        string? path = null,
        string? summary = null,
        CancellationToken ct = default);
}
