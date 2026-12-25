using Renci.SshNet;

namespace RadaTik.Services.MikroTik;

/// <summary>
/// ينقل نسخة الراوتر عبر SFTP إن كان SSH متاحاً، ثم يرجع إلى FTP عند تعذر ذلك.
/// </summary>
public static class MikroTikBackupTransfer
{
    public const int SshPort = 22;

    public static async Task<byte[]> DownloadAsync(
        string host,
        string user,
        string password,
        string remoteName,
        int maxBytes,
        CancellationToken cancellationToken)
    {
        if (MikroTikConnectionSupport.TryReachTcp(host, SshPort, 1_500))
        {
            try
            {
                return await Task.Run(
                    () => DownloadSftp(host, user, password, remoteName, maxBytes),
                    cancellationToken);
            }
            catch (Exception)
            {
                // الرجوع إلى FTP يحافظ على النسخ الاحتياطي للأجهزة التي لا تسمح بـ SFTP.
            }
        }

        return await MikroTikFtpTransfer.DownloadAsync(
            host, user, password, remoteName, maxBytes, cancellationToken);
    }

    public static async Task UploadAsync(
        string host,
        string user,
        string password,
        string remoteName,
        ReadOnlyMemory<byte> content,
        CancellationToken cancellationToken)
    {
        if (MikroTikConnectionSupport.TryReachTcp(host, SshPort, 1_500))
        {
            try
            {
                await Task.Run(
                    () => UploadSftp(host, user, password, remoteName, content),
                    cancellationToken);
                return;
            }
            catch (Exception)
            {
                // الرجوع إلى FTP يحافظ على الاستعادة للأجهزة التي لا تسمح بـ SFTP.
            }
        }

        await MikroTikFtpTransfer.UploadAsync(host, user, password, remoteName, content, cancellationToken);
    }

    private static byte[] DownloadSftp(
        string host,
        string user,
        string password,
        string remoteName,
        int maxBytes)
    {
        using SftpClient client = CreateClient(host, user, password);
        client.Connect();
        using var buffer = new MemoryStream();
        client.DownloadFile(remoteName, buffer);
        if (buffer.Length > maxBytes)
        {
            throw new InvalidOperationException("حجم النسخة أكبر من الحد المسموح للتنزيل.");
        }

        return buffer.ToArray();
    }

    private static void UploadSftp(
        string host,
        string user,
        string password,
        string remoteName,
        ReadOnlyMemory<byte> content)
    {
        using SftpClient client = CreateClient(host, user, password);
        client.Connect();
        using var buffer = new MemoryStream(content.ToArray(), writable: false);
        client.UploadFile(buffer, remoteName, canOverride: true);
    }

    private static SftpClient CreateClient(string host, string user, string password)
    {
        var client = new SftpClient(host, SshPort, user, password);
        client.ConnectionInfo.Timeout = TimeSpan.FromSeconds(12);
        return client;
    }
}
