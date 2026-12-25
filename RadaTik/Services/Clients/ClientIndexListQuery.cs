using Microsoft.AspNetCore.Http;

namespace RadaTik.Services.Clients;

/// <summary>معاملات قائمة المشتركين: بحث/فلتر/ترتيب على كامل الشركة ثم صفحة عرض.</summary>
public sealed class ClientIndexListQuery
{
    public int Skip { get; init; }
    public int Take { get; init; } = ClientIndexListFilter.DefaultPageSize;
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = ClientIndexListFilter.DefaultPageSize;
    public string Search { get; init; } = "";
    public string Status { get; init; } = "all";
    public int? ServerId { get; init; }
    public int? ReceiverId { get; init; }
    public int OfflineDays { get; init; }
    public string Sort { get; init; } = "createdDate";
    public string Dir { get; init; } = "desc";

    public static ClientIndexListQuery FromRequest(HttpRequest request, bool honorExplicitSkipTake = false)
    {
        string status = (request.Query["status"].ToString() ?? "").Trim();
        if (string.IsNullOrWhiteSpace(status))
        {
            status = "all";
        }

        string search = (request.Query["q"].ToString() ?? request.Query["search"].ToString() ?? "").Trim();
        int.TryParse(request.Query["serverId"].ToString(), out int serverId);
        int.TryParse(request.Query["receiverId"].ToString(), out int receiverId);
        int.TryParse(request.Query["offlineDays"].ToString(), out int offlineDays);
        int.TryParse(request.Query["page"].ToString(), out int page);
        int.TryParse(request.Query["pageSize"].ToString(), out int pageSize);
        if (pageSize == 0 && string.Equals(request.Query["pageSize"].ToString(), "all", StringComparison.OrdinalIgnoreCase))
        {
            pageSize = 0;
        }
        else if (pageSize == 0 && string.IsNullOrWhiteSpace(request.Query["pageSize"].ToString()))
        {
            pageSize = ClientIndexListFilter.DefaultPageSize;
        }

        string sort = (request.Query["sort"].ToString() ?? "").Trim();
        string dir = (request.Query["dir"].ToString() ?? "").Trim();

        int normalizedSize = ClientIndexListFilter.NormalizePageSize(pageSize);
        int take = ClientIndexListFilter.ResolveTake(normalizedSize);
        int safePage = page > 0 ? page : 1;
        int skip = (safePage - 1) * (normalizedSize <= 0 ? take : normalizedSize);

        if (honorExplicitSkipTake)
        {
            if (int.TryParse(request.Query["skip"].ToString(), out int explicitSkip) && explicitSkip >= 0)
            {
                skip = explicitSkip;
            }

            if (int.TryParse(request.Query["take"].ToString(), out int explicitTake) && explicitTake > 0)
            {
                take = Math.Min(explicitTake, ClientIndexListFilter.AllPageCap);
            }
        }

        return new ClientIndexListQuery
        {
            Skip = Math.Max(0, skip),
            Take = take,
            Page = safePage,
            PageSize = normalizedSize,
            Search = search,
            Status = status,
            ServerId = serverId > 0 ? serverId : null,
            ReceiverId = receiverId > 0 ? receiverId : null,
            OfflineDays = offlineDays,
            Sort = string.IsNullOrWhiteSpace(sort) ? "createdDate" : sort,
            Dir = string.Equals(dir, "asc", StringComparison.OrdinalIgnoreCase) ? "asc" : "desc"
        };
    }
}

public sealed class ClientIndexMatchItem
{
    public int Id { get; init; }
    public string Name { get; init; } = "";
    public decimal ProfilePrice { get; init; }
    public string ServerId { get; init; } = "";
    public string ServingServerId { get; init; } = "";
    public string ServerName { get; init; } = "";
    public bool Connected { get; init; }
}

public sealed class ClientIndexLightRow
{
    public int Id { get; init; }
    public string? Name { get; init; }
    public string? PhoneNumber { get; init; }
    public string? UserName { get; init; }
    public string? Sid { get; init; }
    public bool IsActive { get; init; }
    public bool IsVip { get; init; }
    public bool IsCrossServerDuplicate { get; init; }
    public DateTime CreatedDate { get; init; }
    public DateTime? LastSeenOnlineUtc { get; init; }
    public DateTime? LastRenewalDate { get; init; }
    public DateTime? AccountExpirationDate { get; init; }
    public DateTime? ServiceStartDate { get; init; }
    public DateTime? LastCourtesyExtensionAt { get; init; }
    public DateTime? ScheduledInstallationDate { get; init; }
    public bool IsOverdueInstallation { get; init; }
    public int? MikroTikServerId { get; init; }
    public int? ActiveServingServerId { get; init; }
    public int? ReceiverId { get; init; }
    public string? ReceiverName { get; init; }
    public string? SectorName { get; init; }
    public string? ServerName { get; init; }
    public string? ProfileName { get; init; }
    public decimal ProfilePrice { get; init; }
    public string? Address { get; init; }
    public string? Building { get; init; }
    public string? Floor { get; init; }
    public string? PowerSource { get; init; }
    public decimal DownloadMbps { get; init; }
    public decimal UploadMbps { get; init; }
    public string DbAccount { get; set; } = "";
}
