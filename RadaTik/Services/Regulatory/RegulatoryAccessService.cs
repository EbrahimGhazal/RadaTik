using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Domain.Common;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Models.Regulatory;
using RadaTik.Security;

namespace RadaTik.Services.Regulatory;

public sealed class RegulatoryAccessService : ApplicationServiceBase, IRegulatoryAccessService
{
    private readonly UserManager<ApplicationUser> _userManager;

    public RegulatoryAccessService(ApplicationDbContext db, UserManager<ApplicationUser> userManager)
        : base(db)
    {
        _userManager = userManager;
    }

    public async Task<int?> ResolveCompanyNetworkIdAsync(int selectedNetworkId, CancellationToken ct = default)
    {
        var row = await Db.Networks.AsNoTracking()
            .Where(n => n.Id == selectedNetworkId)
            .Select(n => new { n.Id, n.ParentNetworkId })
            .FirstOrDefaultAsync(ct);
        return row == null ? null : (row.ParentNetworkId ?? row.Id);
    }

    public async Task<RegulatoryAdminPage?> GetAdminPageAsync(int selectedNetworkId, CancellationToken ct = default)
    {
        int? companyId = await ResolveCompanyNetworkIdAsync(selectedNetworkId, ct);
        if (!companyId.HasValue)
        {
            return null;
        }

        string companyName = await Db.Networks.AsNoTracking()
            .Where(n => n.Id == companyId.Value)
            .Select(n => n.Name ?? $"#{n.Id}")
            .FirstOrDefaultAsync(ct) ?? $"#{companyId.Value}";

        RegulatoryDisclosurePolicy policy = await GetOrCreatePolicyAsync(companyId.Value, ct);
        List<int> scopeIds = await PricingChargeHelper.GetCompanyScopeNetworkIdsAsync(Db, companyId.Value);

        List<RegulatoryAccessAccount> accountEntities = await Db.RegulatoryAccessAccounts.AsNoTracking()
            .Where(a => a.CompanyNetworkId == companyId.Value)
            .OrderByDescending(a => a.CreatedAtUtc)
            .ToListAsync(ct);

        Dictionary<string, ApplicationUser> accountUsers = [];
        if (accountEntities.Count > 0)
        {
            List<string> userIds = accountEntities.Select(a => a.UserId).ToList();
            accountUsers = await Db.Users.AsNoTracking()
                .Where(u => userIds.Contains(u.Id))
                .ToDictionaryAsync(u => u.Id, ct);
        }

        List<RegulatoryAccessAccountRow> accounts = accountEntities.Select(a =>
        {
            accountUsers.TryGetValue(a.UserId, out ApplicationUser? u);
            return new RegulatoryAccessAccountRow
            {
                Id = a.Id,
                UserId = a.UserId,
                UserName = u?.UserName ?? "",
                FullName = u?.FullName,
                DisplayLabel = a.DisplayLabel,
                IsActive = a.IsActive,
                ExpiresAtUtc = a.ExpiresAtUtc,
                CreatedAtUtc = a.CreatedAtUtc,
                Notes = a.Notes
            };
        }).ToList();

        List<RegulatoryPickItem> sectors = await Db.Sectors.AsNoTracking()
            .Where(s => s.NetworkId != null && scopeIds.Contains(s.NetworkId.Value))
            .OrderBy(s => s.Name)
            .Select(s => new RegulatoryPickItem
            {
                Key = s.Id.ToString(),
                Label = s.Name ?? $"مرسل #{s.Id}",
                Meta = s.NetworkId.HasValue ? $"شبكة {s.NetworkId}" : null
            })
            .ToListAsync(ct);

        List<RegulatoryPickItem> servers = await Db.MikroTikServers.AsNoTracking()
            .Where(s => s.NetworkId != null && scopeIds.Contains(s.NetworkId.Value))
            .OrderBy(s => s.Name)
            .Select(s => new RegulatoryPickItem
            {
                Key = s.Id.ToString(),
                Label = s.Name ?? $"سيرفر #{s.Id}",
                Meta = s.Host
            })
            .ToListAsync(ct);

        List<RegulatoryPickItem> clients = await Db.Clients.AsNoTracking()
            .Where(c => c.NetworkId != null && scopeIds.Contains(c.NetworkId.Value))
            .OrderBy(c => c.Name)
            .Take(2000)
            .Select(c => new RegulatoryPickItem
            {
                Key = c.Id.ToString(),
                Label = (c.Name ?? c.UserName ?? $"مشترك #{c.Id}") + (c.SID != null ? $" ({c.SID})" : ""),
                Meta = ((c.ActiveServingServerId ?? c.MikroTikServerId) != null
                           ? $"سيرفر {(c.ActiveServingServerId ?? c.MikroTikServerId)}"
                           : "بدون سيرفر")
                       + (c.IsActive ? " · نشط" : " · موقوف")
            })
            .ToListAsync(ct);

        Dictionary<string, int> clientCountByServer = await Db.Clients.AsNoTracking()
            .Where(c => c.NetworkId != null && scopeIds.Contains(c.NetworkId.Value)
                        && (c.ActiveServingServerId != null || c.MikroTikServerId != null))
            .GroupBy(c => (c.ActiveServingServerId ?? c.MikroTikServerId)!.Value)
            .Select(g => new { ServerId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.ServerId.ToString(), x => x.Count, ct);

        List<string> employeeRoleIds = await GetCompanyEmployeeUserIdsAsync(scopeIds, ct);
        List<RegulatoryPickItem> employees = await Db.Users.AsNoTracking()
            .Where(u => employeeRoleIds.Contains(u.Id))
            .OrderBy(u => u.FullName ?? u.UserName)
            .Select(u => new RegulatoryPickItem
            {
                Key = u.Id,
                Label = u.FullName ?? u.UserName ?? u.Id,
                Meta = u.UserName
            })
            .ToListAsync(ct);

        HashSet<string> selectedSectors = policy.Grants
            .Where(g => g.ResourceType == RegulatoryResourceType.Sector)
            .Select(g => g.ResourceKey)
            .ToHashSet(StringComparer.Ordinal);
        HashSet<string> selectedServers = policy.Grants
            .Where(g => g.ResourceType == RegulatoryResourceType.Server)
            .Select(g => g.ResourceKey)
            .ToHashSet(StringComparer.Ordinal);
        HashSet<string> selectedClients = policy.Grants
            .Where(g => g.ResourceType == RegulatoryResourceType.Client)
            .Select(g => g.ResourceKey)
            .ToHashSet(StringComparer.Ordinal);
        HashSet<string> selectedClientServers = policy.Grants
            .Where(g => g.ResourceType == RegulatoryResourceType.ClientServer)
            .Select(g => g.ResourceKey)
            .ToHashSet(StringComparer.Ordinal);
        HashSet<string> selectedEmployees = policy.Grants
            .Where(g => g.ResourceType == RegulatoryResourceType.Employee)
            .Select(g => g.ResourceKey)
            .ToHashSet(StringComparer.Ordinal);

        List<RegulatoryAccessAuditLog> audits = await Db.RegulatoryAccessAuditLogs.AsNoTracking()
            .Where(a => a.CompanyNetworkId == companyId.Value)
            .OrderByDescending(a => a.CreatedAtUtc)
            .Take(40)
            .ToListAsync(ct);

        return new RegulatoryAdminPage
        {
            CompanyNetworkId = companyId.Value,
            CompanyName = companyName,
            Policy = policy,
            Accounts = accounts,
            AllSectors = sectors,
            AllServers = servers,
            AllClients = clients,
            AllEmployees = employees,
            SelectedSectorKeys = selectedSectors,
            SelectedServerKeys = selectedServers,
            SelectedClientKeys = selectedClients,
            SelectedClientServerKeys = selectedClientServers,
            SelectedEmployeeKeys = selectedEmployees,
            ClientCountByServerKey = clientCountByServer,
            RecentAudits = audits
        };
    }

    public async Task<(bool Ok, string Message)> CreateAccountAsync(
        int selectedNetworkId,
        string createdByUserId,
        RegulatoryCreateAccountCommand command,
        CancellationToken ct = default)
    {
        int? companyId = await ResolveCompanyNetworkIdAsync(selectedNetworkId, ct);
        if (!companyId.HasValue)
        {
            return (false, "تعذر تحديد الشركة.");
        }

        string userName = (command.UserName ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(userName) || string.IsNullOrWhiteSpace(command.Password))
        {
            return (false, "اسم المستخدم وكلمة المرور مطلوبان.");
        }

        foreach (string err in StrongPasswordRules.Validate(command.Password, userName, null))
        {
            return (false, err);
        }

        if (await _userManager.FindByNameAsync(userName) != null)
        {
            return (false, "اسم المستخدم مستخدم مسبقاً.");
        }

        await EnsureRegulatoryRoleExistsAsync(ct);

        ApplicationUser user = new()
        {
            UserName = userName,
            Email = null,
            FullName = string.IsNullOrWhiteSpace(command.FullName)
                ? "الهيئة الناظمة"
                : command.FullName.Trim(),
            NetworkId = companyId.Value,
            IsActive = true,
            CreatedDate = DateTime.Now,
            MustChangePassword = false
        };

        IdentityResult create = await _userManager.CreateAsync(user, command.Password);
        if (!create.Succeeded)
        {
            return (false, string.Join(" ", create.Errors.Select(e => e.Description)));
        }

        IdentityResult roleResult = await _userManager.AddToRoleAsync(user, RoleNames.RegulatoryViewer);
        if (!roleResult.Succeeded)
        {
            await _userManager.DeleteAsync(user);
            return (false, "تعذر تعيين دور الهيئة الناظمة: " + string.Join(" ", roleResult.Errors.Select(e => e.Description)));
        }

        await GetOrCreatePolicyAsync(companyId.Value, ct);

        Db.RegulatoryAccessAccounts.Add(new RegulatoryAccessAccount
        {
            CompanyNetworkId = companyId.Value,
            UserId = user.Id,
            DisplayLabel = string.IsNullOrWhiteSpace(command.DisplayLabel)
                ? "الهيئة الناظمة للاتصالات والبريد"
                : command.DisplayLabel.Trim(),
            IsActive = true,
            ExpiresAtUtc = command.ExpiresAtUtc,
            CreatedByUserId = createdByUserId,
            CreatedAtUtc = DateTime.UtcNow,
            UpdatedAtUtc = DateTime.UtcNow,
            Notes = string.IsNullOrWhiteSpace(command.Notes) ? null : command.Notes.Trim()
        });
        await Db.SaveChangesAsync(ct);

        await LogAccessAsync(
            companyId.Value,
            createdByUserId,
            null,
            "AccountCreated",
            "RegulatoryAccessAccount",
            user.Id,
            summary: $"إنشاء حساب هيئة: {userName}",
            ct: ct);

        return (true, "تم إنشاء حساب الهيئة الناظمة بنجاح (قراءة فقط).");
    }

    public async Task<(bool Ok, string Message)> SetAccountActiveAsync(
        int selectedNetworkId,
        int accountId,
        bool isActive,
        CancellationToken ct = default)
    {
        int? companyId = await ResolveCompanyNetworkIdAsync(selectedNetworkId, ct);
        if (!companyId.HasValue)
        {
            return (false, "تعذر تحديد الشركة.");
        }

        RegulatoryAccessAccount? account = await Db.RegulatoryAccessAccounts
            .FirstOrDefaultAsync(a => a.Id == accountId && a.CompanyNetworkId == companyId.Value, ct);
        if (account == null)
        {
            return (false, "الحساب غير موجود.");
        }

        account.IsActive = isActive;
        account.UpdatedAtUtc = DateTime.UtcNow;

        ApplicationUser? user = await _userManager.FindByIdAsync(account.UserId);
        if (user != null)
        {
            user.IsActive = isActive;
            await _userManager.UpdateAsync(user);
        }

        await Db.SaveChangesAsync(ct);
        return (true, isActive ? "تم تفعيل الحساب." : "تم إيقاف الحساب.");
    }

    public async Task<(bool Ok, string Message)> SavePolicyAsync(
        int selectedNetworkId,
        string updatedByUserId,
        RegulatoryPolicySaveCommand command,
        CancellationToken ct = default)
    {
        int? companyId = await ResolveCompanyNetworkIdAsync(selectedNetworkId, ct);
        if (!companyId.HasValue)
        {
            return (false, "تعذر تحديد الشركة.");
        }

        RegulatoryDisclosurePolicy policy = await GetOrCreatePolicyAsync(companyId.Value, ct);
        policy.SectorsScope = command.SectorsScope;
        policy.ServersScope = command.ServersScope;
        policy.ClientsScope = command.ClientsScope;
        policy.EmployeesScope = command.EmployeesScope;
        policy.ShowClientPhone = command.ShowClientPhone;
        policy.ShowClientAddress = command.ShowClientAddress;
        policy.ShowClientSid = command.ShowClientSid;
        policy.ShowSectorLocations = command.ShowSectorLocations;
        policy.AutoIncludeNewClientsOnServers = command.AutoIncludeNewClientsOnServers;
        policy.ShowEmployeePhone = command.ShowEmployeePhone;
        policy.ShowEmployeeEmail = command.ShowEmployeeEmail;
        policy.UpdatedByUserId = updatedByUserId;
        policy.UpdatedAtUtc = DateTime.UtcNow;

        List<RegulatoryResourceGrant> existing = await Db.RegulatoryResourceGrants
            .Where(g => g.PolicyId == policy.Id)
            .ToListAsync(ct);
        Db.RegulatoryResourceGrants.RemoveRange(existing);

        void AddGrants(RegulatoryResourceType type, IEnumerable<string> keys)
        {
            foreach (string key in keys.Where(k => !string.IsNullOrWhiteSpace(k)).Distinct(StringComparer.Ordinal))
            {
                Db.RegulatoryResourceGrants.Add(new RegulatoryResourceGrant
                {
                    PolicyId = policy.Id,
                    ResourceType = type,
                    ResourceKey = key.Trim()
                });
            }
        }

        if (command.SectorsScope == RegulatoryScopeMode.Selected)
        {
            AddGrants(RegulatoryResourceType.Sector, command.SectorKeys);
        }

        if (command.ServersScope == RegulatoryScopeMode.Selected)
        {
            AddGrants(RegulatoryResourceType.Server, command.ServerKeys);
        }

        if (command.EmployeesScope == RegulatoryScopeMode.Selected)
        {
            AddGrants(RegulatoryResourceType.Employee, command.EmployeeKeys);
        }

        if (command.ClientsScope == RegulatoryScopeMode.Selected)
        {
            AddGrants(RegulatoryResourceType.Client, command.ClientKeys);
        }
        else if (command.ClientsScope == RegulatoryScopeMode.ByServers)
        {
            List<string> serverKeys = command.ClientServerKeys
                .Where(k => !string.IsNullOrWhiteSpace(k))
                .Select(k => k.Trim())
                .Distinct(StringComparer.Ordinal)
                .ToList();
            if (serverKeys.Count == 0)
            {
                return (false, "اختر سيرفراً واحداً على الأقل لإضافة المشتركين حسب السيرفر.");
            }

            AddGrants(RegulatoryResourceType.ClientServer, serverKeys);

            List<int> serverIds = serverKeys
                .Select(k => int.TryParse(k, out int id) ? id : 0)
                .Where(id => id > 0)
                .ToList();

            // حتى مع التضمين التلقائي نحتفظ بلقطة حالية؛ وعند التعطيل تصبح اللقطة هي المرجع الوحيد.
            List<int> scopeIds = await PricingChargeHelper.GetCompanyScopeNetworkIdsAsync(Db, companyId.Value);
            List<string> clientKeysOnServers = await Db.Clients.AsNoTracking()
                .Where(c => c.NetworkId != null && scopeIds.Contains(c.NetworkId.Value)
                            && ((c.ActiveServingServerId != null && serverIds.Contains(c.ActiveServingServerId.Value))
                                || (c.MikroTikServerId != null && serverIds.Contains(c.MikroTikServerId.Value))))
                .Select(c => c.Id.ToString())
                .ToListAsync(ct);
            AddGrants(RegulatoryResourceType.Client, clientKeysOnServers);
        }

        await Db.SaveChangesAsync(ct);

        string clientsNote = command.ClientsScope switch
        {
            RegulatoryScopeMode.ByServers when command.AutoIncludeNewClientsOnServers
                => "مشتركون حسب السيرفر مع تضمين الجدد لاحقاً",
            RegulatoryScopeMode.ByServers
                => "مشتركون حسب السيرفر (لقطة حالية فقط)",
            _ => "تحديث سياسة الإفصاح للهيئة الناظمة"
        };

        await LogAccessAsync(
            companyId.Value,
            updatedByUserId,
            null,
            "PolicySaved",
            "RegulatoryDisclosurePolicy",
            policy.Id.ToString(),
            summary: clientsNote,
            ct: ct);

        return (true, "تم حفظ سياسة الإفصاح بدقة الموارد المحددة.");
    }

    public async Task<(bool Ok, string Message, RegulatoryAccessAccount? Account)> GetActiveAccessForUserAsync(
        string userId,
        CancellationToken ct = default)
    {
        RegulatoryAccessAccount? account = await Db.RegulatoryAccessAccounts.AsNoTracking()
            .FirstOrDefaultAsync(a => a.UserId == userId, ct);
        if (account == null)
        {
            return (false, "لا يوجد حساب هيئة مرتبط بهذا المستخدم.", null);
        }

        if (!account.IsActive)
        {
            return (false, "حساب الهيئة موقوف من مدير الشركة.", null);
        }

        if (account.ExpiresAtUtc.HasValue && account.ExpiresAtUtc.Value < DateTime.UtcNow)
        {
            return (false, "انتهت صلاحية حساب الهيئة.", null);
        }

        ApplicationUser? user = await _userManager.FindByIdAsync(userId);
        if (user == null || !user.IsActive)
        {
            return (false, "المستخدم غير نشط.", null);
        }

        return (true, "OK", account);
    }

    public async Task<RegulatoryPortalDashboard?> GetPortalDashboardAsync(string userId, CancellationToken ct = default)
    {
        var access = await GetActiveAccessForUserAsync(userId, ct);
        if (!access.Ok || access.Account == null)
        {
            return null;
        }

        RegulatoryDisclosurePolicy policy = await GetOrCreatePolicyAsync(access.Account.CompanyNetworkId, ct);
        string companyName = await Db.Networks.AsNoTracking()
            .Where(n => n.Id == access.Account.CompanyNetworkId)
            .Select(n => n.Name ?? $"#{n.Id}")
            .FirstOrDefaultAsync(ct) ?? $"#{access.Account.CompanyNetworkId}";

        IReadOnlyList<RegulatoryPortalSectorRow> sectors = await GetPortalSectorsAsync(userId, ct);
        IReadOnlyList<RegulatoryPortalServerRow> servers = await GetPortalServersAsync(userId, ct);
        IReadOnlyList<RegulatoryPortalClientRow> clients = await GetPortalClientsAsync(userId, ct);
        IReadOnlyList<RegulatoryPortalEmployeeRow> employees = await GetPortalEmployeesAsync(userId, ct);

        return new RegulatoryPortalDashboard
        {
            CompanyName = companyName,
            DisplayLabel = access.Account.DisplayLabel,
            CanViewSectors = policy.SectorsScope != RegulatoryScopeMode.None,
            CanViewServers = policy.ServersScope != RegulatoryScopeMode.None,
            CanViewClients = policy.ClientsScope != RegulatoryScopeMode.None,
            CanViewEmployees = policy.EmployeesScope != RegulatoryScopeMode.None,
            SectorCount = sectors.Count,
            ServerCount = servers.Count,
            ClientCount = clients.Count,
            EmployeeCount = employees.Count
        };
    }

    public async Task<IReadOnlyList<RegulatoryPortalSectorRow>> GetPortalSectorsAsync(string userId, CancellationToken ct = default)
    {
        ScopedPolicy? scoped = await TryGetScopedPolicyAsync(userId, ct);
        if (scoped == null)
        {
            return [];
        }

        RegulatoryDisclosurePolicy policy = scoped.Policy;
        List<int> scopeIds = scoped.ScopeIds;

        if (policy.SectorsScope == RegulatoryScopeMode.None)
        {
            return [];
        }

        IQueryable<Sector> q = Db.Sectors.AsNoTracking()
            .Where(s => s.NetworkId != null && scopeIds.Contains(s.NetworkId.Value));

        if (policy.SectorsScope == RegulatoryScopeMode.Selected)
        {
            HashSet<string> keys = SelectedKeys(policy, RegulatoryResourceType.Sector);
            List<int> ids = keys.Select(k => int.TryParse(k, out int id) ? id : 0).Where(id => id > 0).ToList();
            q = q.Where(s => ids.Contains(s.Id));
        }

        var raw = await q.OrderBy(s => s.Name)
            .Select(s => new
            {
                s.Id,
                Name = s.Name ?? $"#{s.Id}",
                s.Latitude,
                s.Longitude,
                s.Direction,
                s.NetworkId
            })
            .ToListAsync(ct);

        bool showLocations = policy.ShowSectorLocations;
        return raw.Select(s => new RegulatoryPortalSectorRow
        {
            Id = s.Id,
            Name = s.Name,
            Latitude = showLocations ? s.Latitude : null,
            Longitude = showLocations ? s.Longitude : null,
            Direction = s.Direction,
            ShowLocation = showLocations,
            NetworkId = s.NetworkId
        }).ToList();
    }

    public async Task<IReadOnlyList<RegulatoryPortalServerRow>> GetPortalServersAsync(string userId, CancellationToken ct = default)
    {
        ScopedPolicy? scoped = await TryGetScopedPolicyAsync(userId, ct);
        if (scoped == null)
        {
            return [];
        }

        RegulatoryDisclosurePolicy policy = scoped.Policy;
        List<int> scopeIds = scoped.ScopeIds;

        if (policy.ServersScope == RegulatoryScopeMode.None)
        {
            return [];
        }

        IQueryable<MikroTikServer> q = Db.MikroTikServers.AsNoTracking()
            .Where(s => s.NetworkId != null && scopeIds.Contains(s.NetworkId.Value));

        if (policy.ServersScope == RegulatoryScopeMode.Selected)
        {
            HashSet<string> keys = SelectedKeys(policy, RegulatoryResourceType.Server);
            List<int> ids = keys.Select(k => int.TryParse(k, out int id) ? id : 0).Where(id => id > 0).ToList();
            q = q.Where(s => ids.Contains(s.Id));
        }

        return await q.OrderBy(s => s.Name)
            .Select(s => new RegulatoryPortalServerRow
            {
                Id = s.Id,
                Name = s.Name ?? $"#{s.Id}",
                Host = s.Host,
                NetworkId = s.NetworkId
            })
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<RegulatoryPortalClientRow>> GetPortalClientsAsync(string userId, CancellationToken ct = default)
    {
        ScopedPolicy? scoped = await TryGetScopedPolicyAsync(userId, ct);
        if (scoped == null)
        {
            return [];
        }

        RegulatoryDisclosurePolicy policy = scoped.Policy;
        List<int> scopeIds = scoped.ScopeIds;

        if (policy.ClientsScope == RegulatoryScopeMode.None)
        {
            return [];
        }

        IQueryable<Client> q = Db.Clients.AsNoTracking()
            .Where(c => c.NetworkId != null && scopeIds.Contains(c.NetworkId.Value));

        if (policy.ClientsScope == RegulatoryScopeMode.Selected)
        {
            HashSet<string> keys = SelectedKeys(policy, RegulatoryResourceType.Client);
            List<int> ids = keys.Select(k => int.TryParse(k, out int id) ? id : 0).Where(id => id > 0).ToList();
            q = q.Where(c => ids.Contains(c.Id));
        }
        else if (policy.ClientsScope == RegulatoryScopeMode.ByServers)
        {
            HashSet<string> serverKeys = SelectedKeys(policy, RegulatoryResourceType.ClientServer);
            List<int> serverIds = serverKeys
                .Select(k => int.TryParse(k, out int id) ? id : 0)
                .Where(id => id > 0)
                .ToList();

            if (serverIds.Count == 0)
            {
                return [];
            }

            if (policy.AutoIncludeNewClientsOnServers)
            {
                q = q.Where(c =>
                    (c.ActiveServingServerId != null && serverIds.Contains(c.ActiveServingServerId.Value))
                    || (c.MikroTikServerId != null && serverIds.Contains(c.MikroTikServerId.Value)));
            }
            else
            {
                HashSet<string> clientKeys = SelectedKeys(policy, RegulatoryResourceType.Client);
                List<int> clientIds = clientKeys
                    .Select(k => int.TryParse(k, out int id) ? id : 0)
                    .Where(id => id > 0)
                    .ToList();
                q = q.Where(c => clientIds.Contains(c.Id));
            }
        }

        List<RegulatoryPortalClientRow> rows = await q.OrderBy(c => c.Name)
            .Take(5000)
            .Select(c => new RegulatoryPortalClientRow
            {
                Id = c.Id,
                Name = c.Name,
                Sid = policy.ShowClientSid ? c.SID : null,
                UserName = c.UserName,
                Phone = policy.ShowClientPhone ? c.PhoneNumber : null,
                Address = policy.ShowClientAddress ? (c.ResidenceAddress ?? c.Address) : null,
                IsActive = c.IsActive,
                ServerId = c.ActiveServingServerId ?? c.MikroTikServerId,
                SectorId = null
            })
            .ToListAsync(ct);

        return rows;
    }

    public async Task<IReadOnlyList<RegulatoryPortalEmployeeRow>> GetPortalEmployeesAsync(string userId, CancellationToken ct = default)
    {
        ScopedPolicy? scoped = await TryGetScopedPolicyAsync(userId, ct);
        if (scoped == null)
        {
            return [];
        }

        RegulatoryDisclosurePolicy policy = scoped.Policy;
        List<int> scopeIds = scoped.ScopeIds;

        if (policy.EmployeesScope == RegulatoryScopeMode.None)
        {
            return [];
        }

        List<string> employeeIds = await GetCompanyEmployeeUserIdsAsync(scopeIds, ct);
        if (policy.EmployeesScope == RegulatoryScopeMode.Selected)
        {
            HashSet<string> keys = SelectedKeys(policy, RegulatoryResourceType.Employee);
            employeeIds = employeeIds.Where(id => keys.Contains(id)).ToList();
        }

        return await Db.Users.AsNoTracking()
            .Where(u => employeeIds.Contains(u.Id))
            .OrderBy(u => u.FullName ?? u.UserName)
            .Select(u => new RegulatoryPortalEmployeeRow
            {
                UserId = u.Id,
                FullName = u.FullName,
                UserName = u.UserName,
                Email = policy.ShowEmployeeEmail ? u.Email : null,
                Phone = policy.ShowEmployeePhone ? u.PhoneNumber : null,
                IsActive = u.IsActive
            })
            .ToListAsync(ct);
    }

    public async Task LogAccessAsync(
        int companyNetworkId,
        string? userId,
        string? userName,
        string action,
        string? resourceType = null,
        string? resourceId = null,
        string? path = null,
        string? summary = null,
        CancellationToken ct = default)
    {
        Db.RegulatoryAccessAuditLogs.Add(new RegulatoryAccessAuditLog
        {
            CompanyNetworkId = companyNetworkId,
            UserId = userId,
            UserName = userName,
            Action = action,
            ResourceType = resourceType,
            ResourceId = resourceId,
            Path = path,
            Summary = summary,
            CreatedAtUtc = DateTime.UtcNow
        });
        await Db.SaveChangesAsync(ct);
    }

    private async Task<RegulatoryDisclosurePolicy> GetOrCreatePolicyAsync(int companyNetworkId, CancellationToken ct)
    {
        RegulatoryDisclosurePolicy? policy = await Db.RegulatoryDisclosurePolicies
            .Include(p => p.Grants)
            .FirstOrDefaultAsync(p => p.CompanyNetworkId == companyNetworkId, ct);
        if (policy != null)
        {
            return policy;
        }

        policy = new RegulatoryDisclosurePolicy
        {
            CompanyNetworkId = companyNetworkId,
            UpdatedAtUtc = DateTime.UtcNow
        };
        Db.RegulatoryDisclosurePolicies.Add(policy);
        await Db.SaveChangesAsync(ct);
        await Db.Entry(policy).Collection(p => p.Grants).LoadAsync(ct);
        return policy;
    }

    private sealed record ScopedPolicy(
        RegulatoryAccessAccount Account,
        RegulatoryDisclosurePolicy Policy,
        List<int> ScopeIds);

    private async Task<ScopedPolicy?> TryGetScopedPolicyAsync(string userId, CancellationToken ct)
    {
        var access = await GetActiveAccessForUserAsync(userId, ct);
        if (!access.Ok || access.Account == null)
        {
            return null;
        }

        RegulatoryDisclosurePolicy policy = await GetOrCreatePolicyAsync(access.Account.CompanyNetworkId, ct);
        List<int> scopeIds = await PricingChargeHelper.GetCompanyScopeNetworkIdsAsync(Db, access.Account.CompanyNetworkId);
        return new ScopedPolicy(access.Account, policy, scopeIds);
    }

    private static HashSet<string> SelectedKeys(RegulatoryDisclosurePolicy policy, RegulatoryResourceType type) =>
        policy.Grants
            .Where(g => g.ResourceType == type)
            .Select(g => g.ResourceKey)
            .ToHashSet(StringComparer.Ordinal);

    private async Task<List<string>> GetCompanyEmployeeUserIdsAsync(List<int> scopeIds, CancellationToken ct)
    {
        // Users in company networks with CompanyEmployee / Employee / NetworkAdministrator roles
        List<string> candidateIds = await Db.Users.AsNoTracking()
            .Where(u => u.NetworkId != null && scopeIds.Contains(u.NetworkId.Value) && u.ClientId == null)
            .Select(u => u.Id)
            .ToListAsync(ct);

        if (candidateIds.Count == 0)
        {
            return [];
        }

        // Filter by role via AspNetUserRoles
        List<string> roleIds = await Db.Roles.AsNoTracking()
            .Where(r => r.Name == RoleNames.CompanyEmployee
                        || r.Name == RoleNames.EmployeeLegacy
                        || r.Name == RoleNames.NetworkAdministrator)
            .Select(r => r.Id)
            .ToListAsync(ct);

        return await Db.UserRoles.AsNoTracking()
            .Where(ur => candidateIds.Contains(ur.UserId) && roleIds.Contains(ur.RoleId))
            .Select(ur => ur.UserId)
            .Distinct()
            .ToListAsync(ct);
    }

    private async Task EnsureRegulatoryRoleExistsAsync(CancellationToken ct)
    {
        bool exists = await Db.Roles.AnyAsync(r => r.Name == RoleNames.RegulatoryViewer, ct);
        if (exists)
        {
            return;
        }

        Db.Roles.Add(new IdentityRole(RoleNames.RegulatoryViewer)
        {
            NormalizedName = RoleNames.RegulatoryViewer.ToUpperInvariant()
        });
        await Db.SaveChangesAsync(ct);
    }
}
