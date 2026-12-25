using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Domain.Common;
using RadaTik.Helpers;
using RadaTik.Models;

namespace RadaTik.Services.Clients;

public sealed class ClientMembershipContractAcceptanceService(
    ApplicationDbContext db,
    IClientContractService contractService)
    : ApplicationServiceBase(db), IClientMembershipContractAcceptanceService
{
    private const int MaxSignatureChars = 900_000;

    public Task<bool> HasAcceptedAsync(int clientId, CancellationToken ct = default) =>
        Db.ClientMembershipContractAcceptances.AsNoTracking().AnyAsync(x => x.ClientId == clientId, ct);

    public Task<ClientMembershipContractAcceptance?> GetAcceptanceAsync(int clientId, CancellationToken ct = default) =>
        Db.ClientMembershipContractAcceptances.AsNoTracking()
            .FirstOrDefaultAsync(x => x.ClientId == clientId, ct);

    public async Task<ClientContractPrintViewData?> BuildUnsignedPreviewAsync(Client client, CancellationToken ct = default)
    {
        if (client.NetworkId is not int networkId || networkId <= 0)
        {
            return null;
        }

        ClientContractMeta meta = await contractService.GetMetaAsync(networkId, ct);
        string templateBody = await contractService.GetTemplateBodyAsync(networkId, ct);
        return contractService.BuildPrintView(client, meta, templateBody, AppClock.Now);
    }

    public async Task<(bool Ok, string? Error, ClientMembershipContractAcceptance? Acceptance)> AcceptAsync(
        Client client,
        ApplicationUser user,
        string signerFullName,
        string signatureDataUrl,
        string? ipAddress,
        string? userAgent,
        CancellationToken ct = default)
    {
        if (client.NetworkId is not int networkId || networkId <= 0)
        {
            return (false, "حسابك غير مرتبط بشبكة/شركة.", null);
        }

        if (string.IsNullOrWhiteSpace(signerFullName) || signerFullName.Trim().Length < 2)
        {
            return (false, "اكتب الاسم الكامل كما يظهر على التوقيع.", null);
        }

        if (string.IsNullOrWhiteSpace(signatureDataUrl)
            || !signatureDataUrl.StartsWith("data:image/png;base64,", StringComparison.OrdinalIgnoreCase))
        {
            return (false, "ارسم توقيعك داخل المربع المخصص.", null);
        }

        if (signatureDataUrl.Length > MaxSignatureChars)
        {
            return (false, "ملف التوقيع كبير جداً. امسح وأعد التوقيع بخط أبسط.", null);
        }

        if (await HasAcceptedAsync(client.Id, ct))
        {
            ClientMembershipContractAcceptance? existing = await GetAcceptanceAsync(client.Id, ct);
            return (true, null, existing);
        }

        ClientContractMeta meta = await contractService.GetMetaAsync(networkId, ct);
        string templateBody = await contractService.GetTemplateBodyAsync(networkId, ct);
        ClientContractPrintViewData print = contractService.BuildPrintView(client, meta, templateBody, AppClock.Now);

        var row = new ClientMembershipContractAcceptance
        {
            ClientId = client.Id,
            NetworkId = networkId,
            ContractTitle = print.ContractTitle,
            ContractBodyHtmlSnapshot = print.BodyHtml,
            TemplateBodyHash = Sha256Hex(templateBody),
            SignerFullName = signerFullName.Trim(),
            SignatureDataUrl = signatureDataUrl.Trim(),
            AcceptedAtUtc = DateTime.UtcNow,
            AcceptedIp = Truncate(ipAddress, 64),
            UserAgent = Truncate(userAgent, 512),
            AcceptedByUserId = user.Id
        };

        Db.ClientMembershipContractAcceptances.Add(row);
        await Db.SaveChangesAsync(ct);
        return (true, null, row);
    }

    private static string Sha256Hex(string input)
    {
        byte[] bytes = SHA256.HashData(Encoding.UTF8.GetBytes(input ?? string.Empty));
        return Convert.ToHexString(bytes);
    }

    private static string? Truncate(string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        value = value.Trim();
        return value.Length <= max ? value : value[..max];
    }
}
