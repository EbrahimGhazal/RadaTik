using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Models.Business;

namespace RadaTik.Services;

public enum ErpDossierEventCategory
{
    Profile = 1,
    Payroll = 2,
    SalaryRevision = 3,
    RewardPenalty = 4,
    Wallet = 5,
    Maintenance = 6,
    MaintenanceInvoice = 7,
    SpeedChange = 8,
    Installation = 9,
    Task = 10,
    TopUp = 11
}

public sealed class ErpDossierEvent
{
    public DateTime OccurredAt { get; init; }
    public ErpDossierEventCategory Category { get; init; }
    public string CategoryLabel { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string? Detail { get; init; }
    public string? StatusLabel { get; init; }
    public string EntityType { get; init; } = string.Empty;
    public int EntityId { get; init; }
    public string IconClass { get; init; } = "fas fa-circle";
}

public sealed class ErpDossierSearchHit
{
    public string Kind { get; init; } = string.Empty;
    public string Id { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string? Subtitle { get; init; }
    public bool IsActive { get; init; }
}

public sealed class ErpEmployeeDossier
{
    public string? ApplicationUserId { get; init; }
    public string? UserName { get; init; }
    public string DisplayName { get; init; } = string.Empty;
    public string? Phone { get; init; }
    public string? Email { get; init; }
    public string? DepartmentName { get; init; }
    public IReadOnlyList<string> Roles { get; init; } = Array.Empty<string>();
    public bool UserIsActive { get; init; } = true;

    public int? PayrollEmployeeId { get; init; }
    public string? JobTitle { get; init; }
    public decimal? MonthlySalary { get; init; }
    public decimal? WalletBalance { get; init; }
    public DateTime? HireDate { get; init; }
    public bool? PayrollIsActive { get; init; }

    public IReadOnlyList<ErpDossierEvent> Timeline { get; init; } = Array.Empty<ErpDossierEvent>();
    public IReadOnlyList<ErpDossierEvent> SalaryRevisions { get; init; } = Array.Empty<ErpDossierEvent>();
    public IReadOnlyList<ErpDossierEvent> PayrollTransactions { get; init; } = Array.Empty<ErpDossierEvent>();
    public IReadOnlyList<ErpDossierEvent> RewardPenalties { get; init; } = Array.Empty<ErpDossierEvent>();
    public IReadOnlyList<ErpDossierEvent> WalletTransactions { get; init; } = Array.Empty<ErpDossierEvent>();
    public IReadOnlyList<ErpDossierEvent> MaintenanceOps { get; init; } = Array.Empty<ErpDossierEvent>();
    public IReadOnlyList<ErpDossierEvent> Installations { get; init; } = Array.Empty<ErpDossierEvent>();
    public IReadOnlyList<ErpDossierEvent> SpeedChanges { get; init; } = Array.Empty<ErpDossierEvent>();
    public IReadOnlyList<ErpDossierEvent> Tasks { get; init; } = Array.Empty<ErpDossierEvent>();
}

public sealed class ErpSubscriberDossier
{
    public int ClientId { get; init; }
    public string Name { get; init; } = string.Empty;
    public string? UserName { get; init; }
    public string? Sid { get; init; }
    public string? Phone { get; init; }
    public string? ResidenceAddress { get; init; }
    public string? ProfileName { get; init; }
    public decimal Balance { get; init; }
    public bool IsActive { get; init; }
    public DateTime CreatedDate { get; init; }
    public DateTime? AccountExpirationDate { get; init; }
    public DateTime? LastRenewalDate { get; init; }
    public int? ErpCustomerId { get; init; }
    public string? ErpCustomerName { get; init; }
    public DateTime? LastSeenOnlineUtc { get; init; }
    public SubscriberActivitySummary Activity { get; init; } = new();

    public IReadOnlyList<ErpDossierEvent> Timeline { get; init; } = Array.Empty<ErpDossierEvent>();
    public IReadOnlyList<ErpDossierEvent> SpeedChanges { get; init; } = Array.Empty<ErpDossierEvent>();
    public IReadOnlyList<ErpDossierEvent> MaintenanceRequests { get; init; } = Array.Empty<ErpDossierEvent>();
    public IReadOnlyList<ErpDossierEvent> MaintenanceInvoices { get; init; } = Array.Empty<ErpDossierEvent>();
    public IReadOnlyList<ErpDossierEvent> Installations { get; init; } = Array.Empty<ErpDossierEvent>();
    public IReadOnlyList<ErpDossierEvent> TopUps { get; init; } = Array.Empty<ErpDossierEvent>();
}

public interface IErpDossierService
{
    Task<IReadOnlyList<ErpDossierSearchHit>> SearchAsync(
        int companyNetworkId,
        string? query,
        CancellationToken ct = default);

    Task<ErpEmployeeDossier?> GetEmployeeDossierAsync(
        int companyNetworkId,
        string? applicationUserId,
        int? payrollEmployeeId,
        CancellationToken ct = default);

    Task<ErpSubscriberDossier?> GetSubscriberDossierAsync(
        int companyNetworkId,
        int clientId,
        CancellationToken ct = default);

    Task<ErpSubscriberDossier?> GetSubscriberDossierAsync(
        int companyNetworkId,
        int clientId,
        SubscriberPresenceFilter.ResolvedWindow presenceWindow,
        CancellationToken ct = default);
}

public sealed class ErpDossierService : IErpDossierService
{
    private const int MaxList = 100;
    private const int MaxTimeline = 200;

    private readonly ApplicationDbContext _context;
    private readonly ISubscriberActivityService _activityService;

    public ErpDossierService(ApplicationDbContext context, ISubscriberActivityService activityService)
    {
        _context = context;
        _activityService = activityService;
    }

    public async Task<IReadOnlyList<ErpDossierSearchHit>> SearchAsync(
        int companyNetworkId,
        string? query,
        CancellationToken ct = default)
    {
        List<int> networkIds = await GetNetworkIdsAsync(companyNetworkId, ct);
        string? term = string.IsNullOrWhiteSpace(query) ? null : query.Trim();
        var hits = new List<ErpDossierSearchHit>();

        IQueryable<PayrollEmployee> payrollQuery = _context.PayrollEmployees.AsNoTracking()
            .Where(e => e.CompanyNetworkId == companyNetworkId);
        if (term != null)
        {
            payrollQuery = payrollQuery.Where(e =>
                e.FullName.Contains(term)
                || (e.Phone != null && e.Phone.Contains(term))
                || (e.JobTitle != null && e.JobTitle.Contains(term)));
        }

        List<PayrollEmployee> payrollRows = await payrollQuery
            .OrderByDescending(e => e.IsActive)
            .ThenBy(e => e.FullName)
            .Take(40)
            .ToListAsync(ct);

        foreach (PayrollEmployee e in payrollRows)
        {
            hits.Add(new ErpDossierSearchHit
            {
                Kind = "employee",
                Id = e.ApplicationUserId ?? ("p:" + e.Id),
                Title = e.FullName,
                Subtitle = e.JobTitle ?? ("رواتب #" + e.Id),
                IsActive = e.IsActive
            });
        }

        if (term != null)
        {
            List<ApplicationUser> users = await _context.Users.AsNoTracking()
                .Where(u => u.NetworkId.HasValue && networkIds.Contains(u.NetworkId.Value)
                    && ((u.UserName != null && u.UserName.Contains(term))
                        || (u.FullName != null && u.FullName.Contains(term))
                        || (u.PhoneNumber != null && u.PhoneNumber.Contains(term))))
                .OrderByDescending(u => u.IsActive)
                .Take(20)
                .ToListAsync(ct);

            HashSet<string> seenUserIds = payrollRows
                .Where(p => !string.IsNullOrEmpty(p.ApplicationUserId))
                .Select(p => p.ApplicationUserId!)
                .ToHashSet(StringComparer.Ordinal);

            foreach (ApplicationUser u in users)
            {
                if (seenUserIds.Contains(u.Id))
                {
                    continue;
                }

                hits.Add(new ErpDossierSearchHit
                {
                    Kind = "employee",
                    Id = u.Id,
                    Title = string.IsNullOrWhiteSpace(u.FullName) ? (u.UserName ?? u.Id) : u.FullName!,
                    Subtitle = u.UserName,
                    IsActive = u.IsActive
                });
            }
        }

        IQueryable<Client> clientQuery = _context.Clients.AsNoTracking()
            .Where(c => c.NetworkId.HasValue && networkIds.Contains(c.NetworkId.Value));
        if (term != null)
        {
            clientQuery = clientQuery.Where(c =>
                (c.Name != null && c.Name.Contains(term))
                || (c.UserName != null && c.UserName.Contains(term))
                || (c.SID != null && c.SID.Contains(term))
                || (c.PhoneNumber != null && c.PhoneNumber.Contains(term)));
        }

        List<Client> clients = await clientQuery
            .OrderByDescending(c => c.IsActive)
            .ThenByDescending(c => c.CreatedDate)
            .Take(40)
            .ToListAsync(ct);

        foreach (Client c in clients)
        {
            hits.Add(new ErpDossierSearchHit
            {
                Kind = "subscriber",
                Id = c.Id.ToString(),
                Title = c.Name ?? c.UserName ?? ("#" + c.Id),
                Subtitle = c.UserName ?? c.SID,
                IsActive = c.IsActive
            });
        }

        return hits;
    }

    public async Task<ErpEmployeeDossier?> GetEmployeeDossierAsync(
        int companyNetworkId,
        string? applicationUserId,
        int? payrollEmployeeId,
        CancellationToken ct = default)
    {
        List<int> networkIds = await GetNetworkIdsAsync(companyNetworkId, ct);

        PayrollEmployee? payroll = null;
        if (payrollEmployeeId.HasValue)
        {
            payroll = await _context.PayrollEmployees.AsNoTracking()
                .FirstOrDefaultAsync(
                    e => e.Id == payrollEmployeeId.Value && e.CompanyNetworkId == companyNetworkId,
                    ct);
            if (payroll != null && string.IsNullOrEmpty(applicationUserId))
            {
                applicationUserId = payroll.ApplicationUserId;
            }
        }

        if (payroll == null && !string.IsNullOrWhiteSpace(applicationUserId))
        {
            payroll = await _context.PayrollEmployees.AsNoTracking()
                .FirstOrDefaultAsync(
                    e => e.CompanyNetworkId == companyNetworkId && e.ApplicationUserId == applicationUserId,
                    ct);
        }

        ApplicationUser? user = null;
        if (!string.IsNullOrWhiteSpace(applicationUserId))
        {
            user = await _context.Users.AsNoTracking()
                .FirstOrDefaultAsync(u => u.Id == applicationUserId, ct);
            if (user != null
                && user.NetworkId.HasValue
                && !networkIds.Contains(user.NetworkId.Value)
                && payroll == null)
            {
                return null;
            }
        }

        if (user == null && payroll == null)
        {
            return null;
        }

        string displayName = payroll?.FullName
            ?? (string.IsNullOrWhiteSpace(user?.FullName) ? (user?.UserName ?? "موظف") : user!.FullName!);

        List<string> roles = new();
        if (user != null)
        {
            roles = await _context.UserRoles.AsNoTracking()
                .Where(ur => ur.UserId == user.Id)
                .Join(_context.Roles.AsNoTracking(), ur => ur.RoleId, r => r.Id, (_, r) => r.Name!)
                .Where(n => n != null)
                .ToListAsync(ct);
        }

        List<ErpDossierEvent> salaryRevisions = new();
        List<ErpDossierEvent> payrollTx = new();
        List<ErpDossierEvent> rewards = new();
        List<ErpDossierEvent> wallet = new();
        List<ErpDossierEvent> maintenance = new();
        List<ErpDossierEvent> installations = new();
        List<ErpDossierEvent> speed = new();
        List<ErpDossierEvent> tasks = new();

        if (payroll != null)
        {
            List<PayrollSalaryRevision> revisionRows = await _context.PayrollSalaryRevisions.AsNoTracking()
                .Where(r => r.PayrollEmployeeId == payroll.Id)
                .OrderByDescending(r => r.EffectiveDate)
                .Take(MaxList)
                .ToListAsync(ct);
            salaryRevisions = revisionRows.Select(r => new ErpDossierEvent
            {
                OccurredAt = r.EffectiveDate,
                Category = ErpDossierEventCategory.SalaryRevision,
                CategoryLabel = "زيادة راتب",
                Title = $"تعديل الراتب: {r.PreviousSalary:N0} → {r.NewSalary:N0}",
                Detail = r.Notes,
                StatusLabel = r.AdjustmentType == PayrollSalaryAdjustmentType.Percentage
                    ? $"نسبة {r.AdjustmentValue:N2}%"
                    : $"مبلغ {r.AdjustmentValue:N0}",
                EntityType = "PayrollSalaryRevision",
                EntityId = r.Id,
                IconClass = "fas fa-chart-line"
            }).ToList();

            List<PayrollTransaction> txRows = await _context.PayrollTransactions.AsNoTracking()
                .Where(t => t.PayrollEmployeeId == payroll.Id)
                .OrderByDescending(t => t.TransactionDate)
                .Take(MaxList)
                .ToListAsync(ct);
            payrollTx = txRows.Select(t => new ErpDossierEvent
            {
                OccurredAt = t.TransactionDate,
                Category = ErpDossierEventCategory.Payroll,
                CategoryLabel = "حركة راتب",
                Title = PayrollTypeLabel(t.Type) + " — " + t.Amount.ToString("N0"),
                Detail = t.Notes ?? (t.Year + "/" + t.Month),
                StatusLabel = t.Year + "/" + t.Month.ToString("00"),
                EntityType = "PayrollTransaction",
                EntityId = t.Id,
                IconClass = t.Type is PayrollTransactionType.Deduction or PayrollTransactionType.Advance
                    ? "fas fa-minus-circle"
                    : "fas fa-plus-circle"
            }).ToList();

            List<EmployeeRewardPenalty> rewardRows = await _context.EmployeeRewardPenalties.AsNoTracking()
                .Where(r => r.PayrollEmployeeId == payroll.Id)
                .OrderByDescending(r => r.CreatedAt)
                .Take(MaxList)
                .ToListAsync(ct);
            rewards = rewardRows.Select(r => new ErpDossierEvent
            {
                OccurredAt = r.CreatedAt,
                Category = ErpDossierEventCategory.RewardPenalty,
                CategoryLabel = r.Type == EmployeeRewardPenaltyType.Reward ? "مكافأة" : "عقوبة/حسم",
                Title = (r.Type == EmployeeRewardPenaltyType.Reward ? "مكافأة" : "عقوبة") + " " + r.Amount.ToString("N0"),
                Detail = r.Reason,
                StatusLabel = RewardStatusLabel(r.Status),
                EntityType = "EmployeeRewardPenalty",
                EntityId = r.Id,
                IconClass = r.Type == EmployeeRewardPenaltyType.Reward ? "fas fa-award" : "fas fa-gavel"
            }).ToList();

            List<EmployeeWalletTransaction> walletRows = await _context.EmployeeWalletTransactions.AsNoTracking()
                .Where(w => w.PayrollEmployeeId == payroll.Id)
                .OrderByDescending(w => w.CreatedAt)
                .Take(MaxList)
                .ToListAsync(ct);
            wallet = walletRows.Select(w => new ErpDossierEvent
            {
                OccurredAt = w.CreatedAt,
                Category = ErpDossierEventCategory.Wallet,
                CategoryLabel = "محفظة",
                Title = "حركة محفظة " + w.Amount.ToString("N0"),
                Detail = w.Notes ?? ("رصيد: " + w.PreviousBalance.ToString("N0") + " → " + w.NewBalance.ToString("N0")),
                StatusLabel = w.Source.ToString(),
                EntityType = "EmployeeWalletTransaction",
                EntityId = w.Id,
                IconClass = "fas fa-wallet"
            }).ToList();
        }

        if (!string.IsNullOrWhiteSpace(applicationUserId))
        {
            string uid = applicationUserId;

            List<MaintenanceRequest> maintRows = await _context.MaintenanceRequests.AsNoTracking()
                .Where(m => m.AssignedToId == uid || m.ProcessedById == uid)
                .OrderByDescending(m => m.RequestDate)
                .Take(MaxList)
                .ToListAsync(ct);
            maintenance = maintRows.Select(MapMaintenance).ToList();

            List<SubscriberInstallationInvoice> installRows = await _context.SubscriberInstallationInvoices.AsNoTracking()
                .Where(i => i.CreatedByUserId == uid || i.FinalizedByUserId == uid)
                .OrderByDescending(i => i.CreatedAt)
                .Take(MaxList)
                .ToListAsync(ct);
            installations = installRows.Select(i => new ErpDossierEvent
            {
                OccurredAt = i.FinalizedAt ?? i.CreatedAt,
                Category = ErpDossierEventCategory.Installation,
                CategoryLabel = "تركيب",
                Title = "فاتورة تركيب #" + i.Id + " — " + i.ClientName,
                Detail = "المبلغ " + i.TotalAmount.ToString("N0") + " · المتبقي " + i.RemainingAmount.ToString("N0"),
                StatusLabel = InstallationStatusLabel(i.Status),
                EntityType = "SubscriberInstallationInvoice",
                EntityId = i.Id,
                IconClass = "fas fa-satellite-dish"
            }).ToList();

            List<SpeedChangeRequest> speedRows = await _context.SpeedChangeRequests.AsNoTracking()
                .Include(s => s.CurrentProfile)
                .Include(s => s.RequestedProfile)
                .Where(s => s.ProcessedById == uid || s.ImplementedById == uid)
                .OrderByDescending(s => s.RequestDate)
                .Take(MaxList)
                .ToListAsync(ct);
            speed = speedRows.Select(MapSpeed).ToList();

            List<CompanyEmployeeTask> taskRows = await _context.CompanyEmployeeTasks.AsNoTracking()
                .Where(t => t.CompanyNetworkId == companyNetworkId && t.AssignedToUserId == uid)
                .OrderByDescending(t => t.CreatedAt)
                .Take(MaxList)
                .ToListAsync(ct);
            tasks = taskRows.Select(t => new ErpDossierEvent
            {
                OccurredAt = t.CompletedAt ?? t.DueDate ?? t.CreatedAt,
                Category = ErpDossierEventCategory.Task,
                CategoryLabel = "مهمة",
                Title = t.Title,
                Detail = t.Description,
                StatusLabel = TaskStatusLabel(t.Status),
                EntityType = "CompanyEmployeeTask",
                EntityId = t.Id,
                IconClass = "fas fa-tasks"
            }).ToList();
        }

        List<ErpDossierEvent> timeline = salaryRevisions
            .Concat(payrollTx)
            .Concat(rewards)
            .Concat(wallet)
            .Concat(maintenance)
            .Concat(installations)
            .Concat(speed)
            .Concat(tasks)
            .OrderByDescending(e => e.OccurredAt)
            .Take(MaxTimeline)
            .ToList();

        return new ErpEmployeeDossier
        {
            ApplicationUserId = user?.Id ?? payroll?.ApplicationUserId,
            UserName = user?.UserName,
            DisplayName = displayName,
            Phone = user?.PhoneNumber ?? payroll?.Phone,
            Email = user?.Email,
            DepartmentName = user != null
                ? EmployeeDepartmentTemplates.GetDisplayName(user.EmployeeDepartment)
                : null,
            Roles = roles,
            UserIsActive = user?.IsActive ?? payroll?.IsActive ?? true,
            PayrollEmployeeId = payroll?.Id,
            JobTitle = payroll?.JobTitle,
            MonthlySalary = payroll?.MonthlySalary,
            WalletBalance = payroll?.WalletBalance,
            HireDate = payroll?.HireDate,
            PayrollIsActive = payroll?.IsActive,
            Timeline = timeline,
            SalaryRevisions = salaryRevisions,
            PayrollTransactions = payrollTx,
            RewardPenalties = rewards,
            WalletTransactions = wallet,
            MaintenanceOps = maintenance,
            Installations = installations,
            SpeedChanges = speed,
            Tasks = tasks
        };
    }

    public Task<ErpSubscriberDossier?> GetSubscriberDossierAsync(
        int companyNetworkId,
        int clientId,
        CancellationToken ct = default) =>
        GetSubscriberDossierAsync(
            companyNetworkId,
            clientId,
            SubscriberPresenceFilter.Resolve(SubscriberPresenceFilter.ModeMonth, null, null, null, null),
            ct);

    public async Task<ErpSubscriberDossier?> GetSubscriberDossierAsync(
        int companyNetworkId,
        int clientId,
        SubscriberPresenceFilter.ResolvedWindow presenceWindow,
        CancellationToken ct = default)
    {
        List<int> networkIds = await GetNetworkIdsAsync(companyNetworkId, ct);

        Client? client = await _context.Clients.AsNoTracking()
            .Include(c => c.Profile)
            .FirstOrDefaultAsync(
                c => c.Id == clientId && c.NetworkId.HasValue && networkIds.Contains(c.NetworkId.Value),
                ct);
        if (client == null)
        {
            return null;
        }

        ErpCustomer? erpCustomer = await _context.ErpCustomers.AsNoTracking()
            .Where(c => c.CompanyNetworkId == companyNetworkId && c.ClientId == clientId)
            .OrderByDescending(c => c.Id)
            .FirstOrDefaultAsync(ct);

        List<SpeedChangeRequest> speedRows = await _context.SpeedChangeRequests.AsNoTracking()
            .Include(s => s.CurrentProfile)
            .Include(s => s.RequestedProfile)
            .Where(s => s.ClientId == clientId)
            .OrderByDescending(s => s.RequestDate)
            .Take(MaxList)
            .ToListAsync(ct);
        List<ErpDossierEvent> speed = speedRows.Select(MapSpeed).ToList();

        List<MaintenanceRequest> maintRows = await _context.MaintenanceRequests.AsNoTracking()
            .Where(m => m.ClientId == clientId)
            .OrderByDescending(m => m.RequestDate)
            .Take(MaxList)
            .ToListAsync(ct);
        List<ErpDossierEvent> maintenance = maintRows.Select(MapMaintenance).ToList();

        List<MaintenanceInvoice> invoiceRows = await _context.MaintenanceInvoices.AsNoTracking()
            .Where(i => i.ClientId == clientId)
            .OrderByDescending(i => i.CreatedAt)
            .Take(MaxList)
            .ToListAsync(ct);
        List<ErpDossierEvent> maintInvoices = invoiceRows.Select(i => new ErpDossierEvent
        {
            OccurredAt = i.CreatedAt,
            Category = ErpDossierEventCategory.MaintenanceInvoice,
            CategoryLabel = "فاتورة صيانة",
            Title = "فاتورة صيانة #" + i.Id,
            Detail = i.FaultExplanation,
            StatusLabel = i.Status + " · " + i.GrossAmount.ToString("N0") + " ل.س",
            EntityType = "MaintenanceInvoice",
            EntityId = i.Id,
            IconClass = "fas fa-file-invoice-dollar"
        }).ToList();

        List<SubscriberInstallationInvoice> installRows = await _context.SubscriberInstallationInvoices.AsNoTracking()
            .Where(i => i.ClientId == clientId)
            .OrderByDescending(i => i.CreatedAt)
            .Take(MaxList)
            .ToListAsync(ct);
        List<ErpDossierEvent> installations = installRows.Select(i => new ErpDossierEvent
        {
            OccurredAt = i.FinalizedAt ?? i.CreatedAt,
            Category = ErpDossierEventCategory.Installation,
            CategoryLabel = "تركيب",
            Title = "فاتورة تركيب #" + i.Id,
            Detail = "المبلغ " + i.TotalAmount.ToString("N0") + " · المدفوع " + i.PaidAmount.ToString("N0"),
            StatusLabel = InstallationStatusLabel(i.Status),
            EntityType = "SubscriberInstallationInvoice",
            EntityId = i.Id,
            IconClass = "fas fa-satellite-dish"
        }).ToList();

        List<ClientTopUpTransaction> topUpRows = await _context.ClientTopUpTransactions.AsNoTracking()
            .Where(t => t.ClientId == clientId)
            .OrderByDescending(t => t.CreatedAt)
            .Take(MaxList)
            .ToListAsync(ct);
        List<ErpDossierEvent> topUps = topUpRows.Select(t => new ErpDossierEvent
        {
            OccurredAt = t.CreatedAt,
            Category = ErpDossierEventCategory.TopUp,
            CategoryLabel = "تغذية رصيد",
            Title = "تغذية " + t.Amount.ToString("N0"),
            Detail = "رصيد: " + t.PreviousBalance.ToString("N0") + " → " + t.NewBalance.ToString("N0"),
            StatusLabel = t.SourceType.ToString(),
            EntityType = "ClientTopUpTransaction",
            EntityId = t.Id,
            IconClass = "fas fa-coins"
        }).ToList();

        var createdEvent = new ErpDossierEvent
        {
            OccurredAt = client.CreatedDate,
            Category = ErpDossierEventCategory.Profile,
            CategoryLabel = "اشتراك",
            Title = "إنشاء حساب المشترك",
            Detail = client.UserName,
            StatusLabel = client.IsActive ? "نشط" : "موقوف",
            EntityType = "Client",
            EntityId = client.Id,
            IconClass = "fas fa-user-plus"
        };

        List<ErpDossierEvent> timeline = new[] { createdEvent }
            .Concat(speed)
            .Concat(maintenance)
            .Concat(maintInvoices)
            .Concat(installations)
            .Concat(topUps)
            .OrderByDescending(e => e.OccurredAt)
            .Take(MaxTimeline)
            .ToList();

        SubscriberActivitySummary activity = await _activityService.GetSummaryAsync(
            client.Id,
            client.LastSeenOnlineUtc,
            presenceWindow.StartUtc,
            presenceWindow.EndUtc,
            presenceWindow.Label,
            presenceWindow.Mode,
            ct);

        return new ErpSubscriberDossier
        {
            ClientId = client.Id,
            Name = client.Name ?? client.UserName ?? ("#" + client.Id),
            UserName = client.UserName,
            Sid = client.SID,
            Phone = client.PhoneNumber,
            ResidenceAddress = client.ResidenceAddress,
            ProfileName = client.Profile?.Name ?? client.ProfileName,
            Balance = client.Balance,
            IsActive = client.IsActive,
            CreatedDate = client.CreatedDate,
            AccountExpirationDate = client.AccountExpirationDate,
            LastRenewalDate = client.LastRenewalDate,
            ErpCustomerId = erpCustomer?.Id,
            ErpCustomerName = erpCustomer?.Name,
            LastSeenOnlineUtc = client.LastSeenOnlineUtc,
            Activity = activity,
            Timeline = timeline,
            SpeedChanges = speed,
            MaintenanceRequests = maintenance,
            MaintenanceInvoices = maintInvoices,
            Installations = installations,
            TopUps = topUps
        };
    }

    private async Task<List<int>> GetNetworkIdsAsync(int companyNetworkId, CancellationToken ct)
    {
        return await _context.Networks.AsNoTracking()
            .Where(n => n.Id == companyNetworkId || n.ParentNetworkId == companyNetworkId)
            .Select(n => n.Id)
            .ToListAsync(ct);
    }

    private static ErpDossierEvent MapMaintenance(MaintenanceRequest m) => new()
    {
        OccurredAt = m.CompletedDate ?? m.ScheduledVisitDate ?? m.RequestDate,
        Category = ErpDossierEventCategory.Maintenance,
        CategoryLabel = "صيانة",
        Title = MaintenanceCatalog.GetDisplayName(m.Type) + " #" + m.Id,
        Detail = m.Description,
        StatusLabel = MaintenanceStatusLabel(m.Status),
        EntityType = "MaintenanceRequest",
        EntityId = m.Id,
        IconClass = "fas " + MaintenanceCatalog.GetIcon(m.Type)
    };

    private static ErpDossierEvent MapSpeed(SpeedChangeRequest s) => new()
    {
        OccurredAt = s.ImplementedDate ?? s.ProcessedDate ?? s.RequestDate,
        Category = ErpDossierEventCategory.SpeedChange,
        CategoryLabel = "تغيير سرعة",
        Title = $"من {(s.CurrentProfile?.Name ?? "?")} إلى {(s.RequestedProfile?.Name ?? "?")}",
        Detail = s.Reason,
        StatusLabel = SpeedStatusLabel(s.Status),
        EntityType = "SpeedChangeRequest",
        EntityId = s.Id,
        IconClass = "fas fa-tachometer-alt"
    };

    private static string PayrollTypeLabel(PayrollTransactionType type) => type switch
    {
        PayrollTransactionType.MidMonthWithdrawal => "سحب منتصف الشهر",
        PayrollTransactionType.Advance => "سلفة",
        PayrollTransactionType.Bonus => "مكافأة",
        PayrollTransactionType.Deduction => "حسم",
        _ => type.ToString()
    };

    private static string RewardStatusLabel(EmployeeRewardPenaltyStatus status) => status switch
    {
        EmployeeRewardPenaltyStatus.Pending => "بانتظار الاعتماد",
        EmployeeRewardPenaltyStatus.Approved => "معتمد",
        EmployeeRewardPenaltyStatus.Rejected => "مرفوض",
        EmployeeRewardPenaltyStatus.AppliedToPayroll => "مطبّق على الراتب",
        _ => status.ToString()
    };

    private static string SpeedStatusLabel(SpeedChangeRequestStatus status) => status switch
    {
        SpeedChangeRequestStatus.Pending => "بانتظار المراجعة",
        SpeedChangeRequestStatus.Approved => "موافق عليه",
        SpeedChangeRequestStatus.Rejected => "مرفوض",
        SpeedChangeRequestStatus.Implemented => "تم التنفيذ",
        SpeedChangeRequestStatus.Cancelled => "ملغي",
        _ => status.ToString()
    };

    private static string MaintenanceStatusLabel(MaintenanceRequestStatus status) => status switch
    {
        MaintenanceRequestStatus.Pending => "بانتظار المراجعة",
        MaintenanceRequestStatus.Accepted => "مقبول",
        MaintenanceRequestStatus.InProgress => "قيد التنفيذ",
        MaintenanceRequestStatus.Completed => "مكتمل",
        MaintenanceRequestStatus.Rejected => "مرفوض",
        MaintenanceRequestStatus.Cancelled => "ملغي",
        _ => status.ToString()
    };

    private static string TaskStatusLabel(CompanyEmployeeTaskStatus status) => status switch
    {
        CompanyEmployeeTaskStatus.Pending => "بانتظار",
        CompanyEmployeeTaskStatus.InProgress => "قيد التنفيذ",
        CompanyEmployeeTaskStatus.Completed => "مكتملة",
        CompanyEmployeeTaskStatus.Cancelled => "ملغاة",
        _ => status.ToString()
    };

    private static string InstallationStatusLabel(SubscriberInstallationInvoiceStatus status) => status switch
    {
        SubscriberInstallationInvoiceStatus.Draft => "مسودة",
        SubscriberInstallationInvoiceStatus.PendingWalletPayment => "بانتظار الدفع",
        SubscriberInstallationInvoiceStatus.PartiallyPaid => "مدفوع جزئياً",
        SubscriberInstallationInvoiceStatus.Paid => "مدفوع",
        SubscriberInstallationInvoiceStatus.Cancelled => "ملغي",
        SubscriberInstallationInvoiceStatus.Finalized => "مثبّت",
        _ => status.ToString()
    };
}
