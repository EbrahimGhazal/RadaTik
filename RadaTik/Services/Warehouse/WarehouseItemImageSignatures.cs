namespace RadaTik.Services.Warehouse;

public static class WarehouseItemImageSignatures
{
    public static readonly string[] AllowedExtensions = [".jpg", ".jpeg", ".png", ".webp"];

    public static bool IsAllowedExtension(string? extension) =>
        AllowedExtensions.Contains(extension ?? string.Empty, StringComparer.OrdinalIgnoreCase);

    public static bool Matches(string extension, ReadOnlySpan<byte> header)
    {
        string ext = extension.ToLowerInvariant();
        return ext switch
        {
            ".jpg" or ".jpeg" => header.Length >= 3
                && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF,
            ".png" => header.Length >= 8
                && header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47
                && header[4] == 0x0D && header[5] == 0x0A && header[6] == 0x1A && header[7] == 0x0A,
            ".webp" => header.Length >= 12
                && header[0] == (byte)'R' && header[1] == (byte)'I' && header[2] == (byte)'F' && header[3] == (byte)'F'
                && header[8] == (byte)'W' && header[9] == (byte)'E' && header[10] == (byte)'B' && header[11] == (byte)'P',
            _ => false
        };
    }
}
