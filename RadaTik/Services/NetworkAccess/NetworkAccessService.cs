using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Models.NetworkAccess;
using RadaTik.Security;
using RadaTik.Services.MikroTik;
using tik4net;

namespace RadaTik.Services.NetworkAccess;

public interface INetworkAccessService
{
    Task<int> ResolveCompanyNetworkIdAsync(int userNetworkId, CancellationToken ct = default);

    Task<IReadOnlyList<NetworkAccessServerOption>> ListServersAsync(
        IReadOnlyCollection<int> networkIds,
        CancellationToken ct = default);

    Task<IReadOnlyList<IpamSubnet>> ListSubnetsAsync(int companyNetworkId, CancellationToken ct = default);

    Task<NetworkAccessOperationResult> CreateSubnetAsync(
        int companyNetworkId,
        string name,
        string cidr,
        string? gateway,
        int? vlan,
        string? notes,
        CancellationToken ct = default);

    Task<NetworkAccessOperationResult> DeleteSubnetAsync(int companyNetworkId, int subnetId, CancellationToken ct = default);

    Task<NetworkAccessOperationResult> AllocateAsync(
        int companyNetworkId,
        int subnetId,
        string? address,
        string label,
        int? clientId,
        string? notes,
        CancellationToken ct = default);

    Task<NetworkAccessOperationResult> ReleaseAsync(int companyNetworkId, int allocationId, CancellationToken ct = default);

    Task<IReadOnlyList<RadiusEndpoint>> ListRadiusEndpointsAsync(int companyNetworkId, CancellationToken ct = default);

    Task<NetworkAccessOperationResult> SaveRadiusEndpointAsync(
        int companyNetworkId,
        string name,
        string host,
        int authPort,
        int accountingPort,
        string? secret,
        string? notes,
        CancellationToken ct = default);

    Task<NetworkAccessOperationResult> DeleteRadiusEndpointAsync(int companyNetworkId, int id, CancellationToken ct = default);

    Task<MikroTikLiveReadResult> ReadHotspotServersAsync(MikroTikServer server, CancellationToken ct = default);

    Task<MikroTikLiveReadResult> ReadHotspotUsersAsync(MikroTikServer server, CancellationToken ct = default);

    Task<MikroTikLiveReadResult> ReadHotspotActiveAsync(MikroTikServer server, CancellationToken ct = default);

    Task<MikroTikLiveReadResult> ReadRadiusClientsAsync(MikroTikServer server, CancellationToken ct = default);

    Task<MikroTikLiveReadResult> ReadAddressPoolsAsync(MikroTikServer server, CancellationToken ct = default);
}

public sealed class NetworkAccessService(
    ApplicationDbContext db,
    MikroTikConnectionSupport connections,
    ILogger<NetworkAccessService> logger) : INetworkAccessService
{
    public async Task<int> ResolveCompanyNetworkIdAsync(int userNetworkId, CancellationToken ct = default)
    {
        int? parent = await db.Networks.AsNoTracking()
            .Where(n => n.Id == userNetworkId)
            .Select(n => n.ParentNetworkId)
            .FirstOrDefaultAsync(ct);
        return parent ?? userNetworkId;
    }

    public async Task<IReadOnlyList<NetworkAccessServerOption>> ListServersAsync(
        IReadOnlyCollection<int> networkIds,
        CancellationToken ct = default)
    {
        return await db.MikroTikServers.AsNoTracking()
            .Where(s => s.IsActive && s.NetworkId.HasValue && networkIds.Contains(s.NetworkId.Value))
            .OrderBy(s => s.Name)
            .Select(s => new NetworkAccessServerOption(s.Id, s.Name, s.Host, s.NetworkId!.Value))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<IpamSubnet>> ListSubnetsAsync(int companyNetworkId, CancellationToken ct = default)
    {
        return await db.IpamSubnets.AsNoTracking()
            .Include(s => s.Allocations)
            .Where(s => s.NetworkId == companyNetworkId)
            .OrderBy(s => s.Cidr)
            .ToListAsync(ct);
    }

    public async Task<NetworkAccessOperationResult> CreateSubnetAsync(
        int companyNetworkId,
        string name,
        string cidr,
        string? gateway,
        int? vlan,
        string? notes,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return new(false, "اسم الشبكة مطلوب.");
        }

        if (!IpamCidr.TryNormalize(cidr, out string normalized, out string error))
        {
            return new(false, error);
        }

        if (!string.IsNullOrWhiteSpace(gateway) && !IpamCidr.IsUsableHost(normalized, gateway.Trim()))
        {
            return new(false, "البوابة يجب أن تكون عنواناً صالحاً داخل الشبكة.");
        }

        bool exists = await db.IpamSubnets.AnyAsync(
            s => s.NetworkId == companyNetworkId && s.Cidr == normalized,
            ct);
        if (exists)
        {
            return new(false, "هذه الشبكة مسجّلة مسبقاً.");
        }

        db.IpamSubnets.Add(new IpamSubnet
        {
            NetworkId = companyNetworkId,
            Name = name.Trim(),
            Cidr = normalized,
            Gateway = string.IsNullOrWhiteSpace(gateway) ? null : gateway.Trim(),
            Vlan = vlan is > 0 and < 4095 ? vlan : null,
            Notes = TrimTo(notes, 400),
            CreatedAtUtc = DateTime.UtcNow
        });
        await db.SaveChangesAsync(ct);
        return new(true, "تم حفظ الشبكة.");
    }

    public async Task<NetworkAccessOperationResult> DeleteSubnetAsync(
        int companyNetworkId,
        int subnetId,
        CancellationToken ct = default)
    {
        IpamSubnet? subnet = await db.IpamSubnets
            .FirstOrDefaultAsync(s => s.Id == subnetId && s.NetworkId == companyNetworkId, ct);
        if (subnet == null)
        {
            return new(false, "الشبكة غير موجودة.");
        }

        db.IpamSubnets.Remove(subnet);
        await db.SaveChangesAsync(ct);
        return new(true, "تم حذف الشبكة وتخصيصاتها.");
    }

    public async Task<NetworkAccessOperationResult> AllocateAsync(
        int companyNetworkId,
        int subnetId,
        string? address,
        string label,
        int? clientId,
        string? notes,
        CancellationToken ct = default)
    {
        IpamSubnet? subnet = await db.IpamSubnets
            .Include(s => s.Allocations)
            .FirstOrDefaultAsync(s => s.Id == subnetId && s.NetworkId == companyNetworkId, ct);
        if (subnet == null)
        {
            return new(false, "الشبكة غير موجودة.");
        }

        if (string.IsNullOrWhiteSpace(label))
        {
            return new(false, "وصف التخصيص مطلوب.");
        }

        if (clientId is int cid)
        {
            bool clientOk = await db.Clients.AnyAsync(
                c => c.Id == cid && c.NetworkId.HasValue && c.NetworkId == companyNetworkId,
                ct);
            if (!clientOk)
            {
                clientOk = await db.Clients.AnyAsync(c => c.Id == cid, ct);
            }

            if (!clientOk)
            {
                return new(false, "المشترك غير موجود.");
            }
        }

        string chosen = string.IsNullOrWhiteSpace(address)
            ? IpamCidr.NextFree(subnet.Cidr, subnet.Allocations.Select(a => a.Address), subnet.Gateway) ?? string.Empty
            : address.Trim();
        if (string.IsNullOrWhiteSpace(chosen) || !IpamCidr.IsUsableHost(subnet.Cidr, chosen))
        {
            return new(false, "لا يوجد عنوان متاح داخل هذه الشبكة.");
        }

        if (subnet.Allocations.Any(a => string.Equals(a.Address, chosen, StringComparison.OrdinalIgnoreCase)))
        {
            return new(false, "هذا العنوان مخصص مسبقاً.");
        }

        db.IpamAllocations.Add(new IpamAllocation
        {
            NetworkId = companyNetworkId,
            SubnetId = subnet.Id,
            Address = chosen,
            ClientId = clientId,
            Label = label.Trim(),
            Notes = TrimTo(notes, 400),
            CreatedAtUtc = DateTime.UtcNow
        });
        await db.SaveChangesAsync(ct);
        return new(true, $"تم تخصيص {chosen}.");
    }

    public async Task<NetworkAccessOperationResult> ReleaseAsync(
        int companyNetworkId,
        int allocationId,
        CancellationToken ct = default)
    {
        IpamAllocation? allocation = await db.IpamAllocations
            .FirstOrDefaultAsync(a => a.Id == allocationId && a.NetworkId == companyNetworkId, ct);
        if (allocation == null)
        {
            return new(false, "التخصيص غير موجود.");
        }

        db.IpamAllocations.Remove(allocation);
        await db.SaveChangesAsync(ct);
        return new(true, "تم تحرير العنوان.");
    }

    public async Task<IReadOnlyList<RadiusEndpoint>> ListRadiusEndpointsAsync(
        int companyNetworkId,
        CancellationToken ct = default)
    {
        return await db.RadiusEndpoints.AsNoTracking()
            .Where(e => e.NetworkId == companyNetworkId)
            .OrderBy(e => e.Name)
            .ToListAsync(ct);
    }

    public async Task<NetworkAccessOperationResult> SaveRadiusEndpointAsync(
        int companyNetworkId,
        string name,
        string host,
        int authPort,
        int accountingPort,
        string? secret,
        string? notes,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(host))
        {
            return new(false, "اسم الخادم وعنوانه مطلوبان.");
        }

        if (authPort is < 1 or > 65535 || accountingPort is < 1 or > 65535)
        {
            return new(false, "المنفذ يجب أن يكون بين 1 و 65535.");
        }

        db.RadiusEndpoints.Add(new RadiusEndpoint
        {
            NetworkId = companyNetworkId,
            Name = name.Trim(),
            Host = host.Trim(),
            AuthPort = authPort,
            AccountingPort = accountingPort,
            SecretProtected = string.IsNullOrWhiteSpace(secret) ? null : SensitiveDataProtector.Protect(secret.Trim()),
            Notes = TrimTo(notes, 400),
            CreatedAtUtc = DateTime.UtcNow
        });
        await db.SaveChangesAsync(ct);
        return new(true, "تم حفظ خادم RADIUS.");
    }

    public async Task<NetworkAccessOperationResult> DeleteRadiusEndpointAsync(
        int companyNetworkId,
        int id,
        CancellationToken ct = default)
    {
        RadiusEndpoint? endpoint = await db.RadiusEndpoints
            .FirstOrDefaultAsync(e => e.Id == id && e.NetworkId == companyNetworkId, ct);
        if (endpoint == null)
        {
            return new(false, "خادم RADIUS غير موجود.");
        }

        db.RadiusEndpoints.Remove(endpoint);
        await db.SaveChangesAsync(ct);
        return new(true, "تم حذف خادم RADIUS.");
    }

    public Task<MikroTikLiveReadResult> ReadHotspotServersAsync(MikroTikServer server, CancellationToken ct = default) =>
        ReadPrintAsync(server, "/ip/hotspot/print", ["name", "interface", "disabled", "address-pool"], ct);

    public Task<MikroTikLiveReadResult> ReadHotspotUsersAsync(MikroTikServer server, CancellationToken ct = default) =>
        ReadPrintAsync(server, "/ip/hotspot/user/print", ["name", "profile", "disabled", "comment"], ct);

    public Task<MikroTikLiveReadResult> ReadHotspotActiveAsync(MikroTikServer server, CancellationToken ct = default) =>
        ReadPrintAsync(server, "/ip/hotspot/active/print", ["user", "address", "mac-address", "uptime", "server"], ct);

    public Task<MikroTikLiveReadResult> ReadRadiusClientsAsync(MikroTikServer server, CancellationToken ct = default) =>
        ReadPrintAsync(server, "/radius/print", ["service", "address", "authentication-port", "accounting-port", "disabled", "timeout"], ct, maskSecrets: true);

    public Task<MikroTikLiveReadResult> ReadAddressPoolsAsync(MikroTikServer server, CancellationToken ct = default) =>
        ReadPrintAsync(server, "/ip/pool/print", ["name", "ranges"], ct);

    private Task<MikroTikLiveReadResult> ReadPrintAsync(
        MikroTikServer server,
        string printPath,
        IReadOnlyList<string> keys,
        CancellationToken ct,
        bool maskSecrets = false)
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            using ITikConnection connection = connections.CreateQuickReadConnection(server);
            IReadOnlyList<ITikReSentence> rows = MikroTikApiSupport.PrintList(connection, printPath);
            List<MikroTikLiveRow> mapped = [];
            foreach (ITikReSentence row in rows)
            {
                Dictionary<string, string> values = new(StringComparer.OrdinalIgnoreCase);
                foreach (string key in keys)
                {
                    values[key] = MikroTikApiSupport.GetSafeValue(row, key);
                }

                if (maskSecrets)
                {
                    values["secret"] = string.IsNullOrWhiteSpace(MikroTikApiSupport.GetSafeValue(row, "secret"))
                        ? string.Empty
                        : "••••";
                }

                mapped.Add(new MikroTikLiveRow(values));
            }

            return Task.FromResult(new MikroTikLiveReadResult(true, null, mapped));
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "تعذر قراءة {Path} من السيرفر {ServerId}", printPath, server.Id);
            return Task.FromResult(new MikroTikLiveReadResult(false, "تعذر الاتصال بخادم MikroTik أو قراءة هذه القائمة.", []));
        }
    }

    private static string? TrimTo(string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        string trimmed = value.Trim();
        return trimmed.Length <= max ? trimmed : trimmed[..max];
    }
}
