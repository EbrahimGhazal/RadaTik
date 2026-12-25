namespace RadaTik.Services.Clients;

public sealed class SelectedClientsExportViewModel
{
    public string CompanyName { get; init; } = string.Empty;
    public string Title { get; init; } = "تصدير المشتركين المحددين";
    public string GeneratedAtLabel { get; init; } = string.Empty;
    public string[] Headers { get; init; } = [];
    public IReadOnlyList<IReadOnlyList<string>> Rows { get; init; } = Array.Empty<IReadOnlyList<string>>();
    public int Count => Rows.Count;
}
