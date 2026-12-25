namespace RadaTik.Tests.Views;

internal static class ClientsIndexViewSource
{
    public static string ReadAdminIndex()
    {
        string index = Find("Areas", "CompanyAdmin", "Views", "Clients", "Index.cshtml");
        string dir = Path.GetDirectoryName(index)!;
        string[] partials =
        [
            "_ClientsIndexChrome.cshtml",
            "_ClientsIndexStats.cshtml",
            "_ClientsIndexTable.cshtml",
            "_ClientsIndexModals.cshtml",
            "_ClientsIndexScripts.cshtml",
            "_ClientsIndexTableRows.cshtml"
        ];

        return string.Join(
            Environment.NewLine,
            new[] { File.ReadAllText(index) }.Concat(partials.Select(name => File.ReadAllText(Path.Combine(dir, name)))));
    }

    private static string Find(params string[] relativeParts)
    {
        string? dir = AppContext.BaseDirectory;
        while (!string.IsNullOrEmpty(dir))
        {
            string candidate = Path.Combine(new[] { dir, "RadaTik" }.Concat(relativeParts).ToArray());
            if (File.Exists(candidate))
            {
                return candidate;
            }

            dir = Directory.GetParent(dir)?.FullName;
        }

        throw new FileNotFoundException("لم يتم العثور على عرض قائمة المشتركين.");
    }
}
