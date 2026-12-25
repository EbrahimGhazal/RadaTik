using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Models.Business;

namespace RadaTik.Services;

public interface IErpCustomerLinkService
{
    /// <summary>ينشئ عميل ERP للمشترك إن لم يكن مربوطاً. لا يكرر السجل.</summary>
    Task EnsureForClientAsync(Client client, string? createdByUserId, CancellationToken ct = default);
}

public sealed class ErpCustomerLinkService(ApplicationDbContext context) : IErpCustomerLinkService
{
    private readonly ApplicationDbContext _context = context;

    public async Task EnsureForClientAsync(Client client, string? createdByUserId, CancellationToken ct = default)
    {
        if (client.Id <= 0 || client.NetworkId is not int networkId)
        {
            return;
        }

        bool linked = await _context.ErpCustomers
            .AnyAsync(customer => customer.ClientId == client.Id, ct);
        if (linked)
        {
            return;
        }

        int companyNetworkId = await ResolveCompanyNetworkIdAsync(networkId, ct);
        string name = FirstNonEmpty(client.Name, client.UserName, "مشترك");

        _context.ErpCustomers.Add(new ErpCustomer
        {
            CompanyNetworkId = companyNetworkId,
            Name = Trim(name, 120),
            Phone = TrimOrNull(client.PhoneNumber, 30),
            Address = TrimOrNull(client.ResidenceAddress, 250),
            Notes = "أُنشئ تلقائياً من مشترك الشبكة.",
            ClientId = client.Id,
            IsActive = true,
            CreatedByUserId = string.IsNullOrWhiteSpace(createdByUserId) ? null : createdByUserId,
            CreatedAt = DateTime.UtcNow
        });
        await _context.SaveChangesAsync(ct);
    }

    private async Task<int> ResolveCompanyNetworkIdAsync(int networkId, CancellationToken ct)
    {
        int? parentId = await _context.Networks
            .AsNoTracking()
            .Where(network => network.Id == networkId)
            .Select(network => network.ParentNetworkId)
            .FirstOrDefaultAsync(ct);
        return parentId ?? networkId;
    }

    private static string FirstNonEmpty(params string?[] values)
    {
        foreach (string? value in values)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                return value.Trim();
            }
        }

        return "مشترك";
    }

    private static string Trim(string value, int max) =>
        value.Length <= max ? value : value[..max];

    private static string? TrimOrNull(string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        string trimmed = value.Trim();
        return trimmed.Length <= max ? trimmed : trimmed[..max];
    }
}
