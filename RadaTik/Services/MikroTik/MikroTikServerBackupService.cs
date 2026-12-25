using System.Net.Sockets;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Security;
using tik4net;

namespace RadaTik.Services.MikroTik;

public sealed record MikroTikBackupDownload(byte[] Content, string FileName);

public interface IMikroTikServerBackupService
{
    Task<MikroTikBackupDownload> CreateBackupAsync(MikroTikServer server, CancellationToken cancellationToken);

    Task RestoreBackupAsync(
        MikroTikServer server,
        Stream content,
        string uploadedFileName,
        string? backupPassword,
        CancellationToken cancellationToken);
}

public sealed class MikroTikServerBackupService(
    MikroTikConnectionSupport connections,
    ILogger<MikroTikServerBackupService> logger) : IMikroTikServerBackupService
{
    public const int MaxBackupBytes = 16 * 1024 * 1024;

    private const int BackupTimeoutMs = 90_000;

    public async Task<MikroTikBackupDownload> CreateBackupAsync(
        MikroTikServer server,
        CancellationToken cancellationToken)
    {
        DateTime backupAt = SubscriptionCutoff.Now();
        string stem = MikroTikBackupNames.BuildRouterFileStem(server.Id, backupAt);
        string remoteName = stem + ".backup";
        string serverType = MikroTikBackupNames.FallbackServerType;
        (string user, string password) = Credentials(server);

        ITikConnection connection = connections.CreateConnectionWithRetry(
            server,
            maxRetries: 2,
            verifyWithResourcePrint: false,
            sendTimeoutMs: BackupTimeoutMs,
            receiveTimeoutMs: BackupTimeoutMs);
        try
        {
            serverType = ReadBoardName(connection);
            SaveBackup(connection, stem);
            await WaitForFileAsync(connection, remoteName, cancellationToken);
        }
        finally
        {
            connection.Dispose();
        }

        byte[] content = await MikroTikBackupTransfer.DownloadAsync(
            server.Host,
            user,
            password,
            remoteName,
            MaxBackupBytes,
            cancellationToken);
        if (content.Length == 0)
        {
            throw new InvalidOperationException("أنشأ السيرفر نسخة فارغة.");
        }

        TryRemoveRemoteFile(server, remoteName);
        string fileName = MikroTikBackupNames.BuildDownloadFileName(serverType, server.Name, backupAt);
        logger.LogInformation(
            "تم تنزيل نسخة السيرفر {ServerId} بحجم {Bytes} بايت باسم {FileName}",
            server.Id,
            content.Length,
            fileName);
        return new MikroTikBackupDownload(content, fileName);
    }

    public async Task RestoreBackupAsync(
        MikroTikServer server,
        Stream content,
        string uploadedFileName,
        string? backupPassword,
        CancellationToken cancellationToken)
    {
        if (!uploadedFileName.EndsWith(".backup", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("ملف الاستعادة يجب أن يكون نسخة MikroTik بالامتداد .backup.");
        }

        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, cancellationToken);
        if (buffer.Length == 0)
        {
            throw new InvalidOperationException("ملف النسخة فارغ.");
        }

        if (buffer.Length > MaxBackupBytes)
        {
            throw new InvalidOperationException("ملف النسخة أكبر من الحد المسموح.");
        }

        DateTime backupAt = SubscriptionCutoff.Now();
        string stem = MikroTikBackupNames.BuildRouterFileStem(server.Id, backupAt);
        string remoteName = stem + ".backup";
        (string user, string password) = Credentials(server);

        await MikroTikBackupTransfer.UploadAsync(
            server.Host,
            user,
            password,
            remoteName,
            buffer.ToArray(),
            cancellationToken);

        ITikConnection connection = connections.CreateConnectionWithRetry(
            server,
            maxRetries: 2,
            verifyWithResourcePrint: false,
            sendTimeoutMs: BackupTimeoutMs,
            receiveTimeoutMs: BackupTimeoutMs);
        try
        {
            await WaitForFileAsync(connection, remoteName, cancellationToken);
            try
            {
                LoadBackup(connection, stem, backupPassword);
            }
            catch (Exception ex) when (!MikroTikConnectionSupport.IsHardConnectFailure(ex) && IsMissingBackup(ex))
            {
                LoadBackup(connection, remoteName, backupPassword);
            }
        }
        catch (Exception ex) when (MikroTikConnectionSupport.IsHardConnectFailure(ex))
        {
            logger.LogInformation(ex, "انقطع الاتصال بعد أمر استعادة السيرفر {ServerId}، وهذا متوقع مع إعادة التشغيل", server.Id);
        }
        finally
        {
            try
            {
                connection.Dispose();
            }
            catch (SocketException)
            {
                // السيرفر يعيد التشغيل بعد تحميل النسخة.
            }
        }

        logger.LogInformation("بدأت استعادة نسخة على السيرفر {ServerId}", server.Id);
    }

    private void TryRemoveRemoteFile(MikroTikServer server, string remoteName)
    {
        try
        {
            ITikConnection connection = connections.CreateConnectionWithRetry(
                server,
                maxRetries: 1,
                verifyWithResourcePrint: false,
                sendTimeoutMs: 15_000,
                receiveTimeoutMs: 15_000);
            try
            {
                ITikCommand remove = connection.CreateCommand("/file/remove");
                remove.AddParameter("numbers", remoteName);
                remove.ExecuteNonQuery();
            }
            finally
            {
                connection.Dispose();
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "بقيت نسخة مؤقتة على السيرفر {ServerId} باسم {RemoteName}", server.Id, remoteName);
        }
    }

    private static (string User, string Password) Credentials(MikroTikServer server)
    {
        string user = SensitiveDataProtector.ToPlaintext(server.User) ?? server.User;
        string? password = SensitiveDataProtector.ToPlaintext(server.Pass);
        if (string.IsNullOrEmpty(password))
        {
            throw new InvalidOperationException("كلمة مرور السيرفر فارغة أو غير قابلة للفك.");
        }

        return (user, password);
    }

    private static string ReadBoardName(ITikConnection connection)
    {
        try
        {
            ITikCommand command = connection.CreateCommand("/system/resource/print");
            ITikReSentence? row = command.ExecuteList().FirstOrDefault();
            string board = row is null ? string.Empty : MikroTikApiSupport.GetSafeValue(row, "board-name");
            return string.IsNullOrWhiteSpace(board) ? MikroTikBackupNames.FallbackServerType : board.Trim();
        }
        catch (Exception ex) when (MikroTikApiSupport.IsEmptyResponse(ex))
        {
            return MikroTikBackupNames.FallbackServerType;
        }
    }

    private static void SaveBackup(ITikConnection connection, string stem)
    {
        try
        {
            ITikCommand command = connection.CreateCommand("/system/backup/save");
            command.AddParameter("name", stem);
            command.AddParameter("dont-encrypt", "yes");
            command.ExecuteNonQuery();
        }
        catch (Exception ex) when (IsUnknownParameter(ex))
        {
            ITikCommand command = connection.CreateCommand("/system/backup/save");
            command.AddParameter("name", stem);
            command.ExecuteNonQuery();
        }
    }

    private static void LoadBackup(ITikConnection connection, string stem, string? backupPassword)
    {
        ITikCommand command = connection.CreateCommand("/system/backup/load");
        command.AddParameter("name", stem);
        if (!string.IsNullOrWhiteSpace(backupPassword))
        {
            command.AddParameter("password", backupPassword.Trim());
        }

        command.ExecuteNonQuery();
    }

    private static async Task WaitForFileAsync(
        ITikConnection connection,
        string remoteName,
        CancellationToken cancellationToken)
    {
        for (int attempt = 0; attempt < 8; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (FileExists(connection, remoteName))
            {
                return;
            }

            await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken);
        }

        throw new InvalidOperationException("لم تظهر النسخة ضمن ملفات السيرفر بعد إنشائها.");
    }

    private static bool FileExists(ITikConnection connection, string remoteName)
    {
        try
        {
            ITikCommand command = connection.CreateCommand("/file/print");
            command.AddParameter("?name", remoteName);
            return command.ExecuteList().Any();
        }
        catch (Exception ex) when (MikroTikApiSupport.IsEmptyResponse(ex))
        {
            return false;
        }
    }

    private static bool IsUnknownParameter(Exception ex)
    {
        string message = ex.ToString();
        return message.Contains("unknown parameter", StringComparison.OrdinalIgnoreCase)
               || message.Contains("dont-encrypt", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsMissingBackup(Exception ex)
    {
        string message = ex.ToString();
        return message.Contains("no such", StringComparison.OrdinalIgnoreCase)
               || message.Contains("not found", StringComparison.OrdinalIgnoreCase)
               || message.Contains("could not", StringComparison.OrdinalIgnoreCase);
    }
}
