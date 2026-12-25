using System.Globalization;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;

namespace RadaTik.Services.MikroTik;

/// <summary>تنزيل ورفع ملف ثنائي عبر FTP الخامل. منفذ البيانات يُؤخذ من PASV، والاتصال يبقى على نفس مضيف الـ API.</summary>
public static partial class MikroTikFtpTransfer
{
    public const int DefaultPort = 21;

    public static bool TryParsePassivePort(string? reply, out int port)
    {
        port = 0;
        if (string.IsNullOrWhiteSpace(reply))
        {
            return false;
        }

        Match match = PassiveModePattern().Match(reply);
        if (!match.Success)
        {
            return false;
        }

        if (!int.TryParse(match.Groups[5].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int high)
            || !int.TryParse(match.Groups[6].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int low))
        {
            return false;
        }

        port = (high * 256) + low;
        return port is > 0 and <= 65535;
    }

    public static async Task<byte[]> DownloadAsync(
        string host,
        string user,
        string password,
        string remoteName,
        int maxBytes,
        CancellationToken cancellationToken)
    {
        using FtpSession session = await FtpSession.OpenAsync(host, user, password, cancellationToken);
        using DataChannel data = await session.OpenPassiveAsync(cancellationToken);
        await session.ExpectAsync($"RETR {remoteName}", ["150", "125"], cancellationToken);

        using var buffer = new MemoryStream();
        var chunk = new byte[16 * 1024];
        while (true)
        {
            int read = await data.Stream.ReadAsync(chunk, cancellationToken);
            if (read == 0)
            {
                break;
            }

            if (buffer.Length + read > maxBytes)
            {
                throw new InvalidOperationException("حجم النسخة أكبر من الحد المسموح للتنزيل.");
            }

            buffer.Write(chunk, 0, read);
        }

        await session.ReadCompletionAsync(cancellationToken);
        return buffer.ToArray();
    }

    public static async Task UploadAsync(
        string host,
        string user,
        string password,
        string remoteName,
        ReadOnlyMemory<byte> content,
        CancellationToken cancellationToken)
    {
        using FtpSession session = await FtpSession.OpenAsync(host, user, password, cancellationToken);
        using DataChannel data = await session.OpenPassiveAsync(cancellationToken);
        await session.ExpectAsync($"STOR {remoteName}", ["150", "125"], cancellationToken);
        await data.Stream.WriteAsync(content, cancellationToken);
        data.Stream.Close();
        await session.ReadCompletionAsync(cancellationToken);
    }

    private sealed class FtpSession : IDisposable
    {
        private readonly TcpClient _client;
        private readonly StreamReader _reader;
        private readonly StreamWriter _writer;
        private readonly string _host;

        private FtpSession(TcpClient client, StreamReader reader, StreamWriter writer, string host)
        {
            _client = client;
            _reader = reader;
            _writer = writer;
            _host = host;
        }

        public static async Task<FtpSession> OpenAsync(
            string host,
            string user,
            string password,
            CancellationToken cancellationToken)
        {
            var client = new TcpClient();
            try
            {
                await client.ConnectAsync(host, DefaultPort, cancellationToken);
                NetworkStream stream = client.GetStream();
                stream.ReadTimeout = 20_000;
                stream.WriteTimeout = 20_000;
                var encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
                var reader = new StreamReader(stream, encoding, detectEncodingFromByteOrderMarks: false, leaveOpen: true);
                var writer = new StreamWriter(stream, encoding, leaveOpen: true) { NewLine = "\r\n", AutoFlush = true };
                var session = new FtpSession(client, reader, writer, host);
                string greeting = await session.ReadReplyAsync(cancellationToken);
                if (!greeting.StartsWith("220", StringComparison.Ordinal))
                {
                    throw new InvalidOperationException("خادم FTP على السيرفر لم يقبل الاتصال.");
                }

                string userReply = await session.CommandAsync($"USER {user}", cancellationToken);
                if (userReply.StartsWith("331", StringComparison.Ordinal))
                {
                    string passReply = await session.CommandAsync($"PASS {password}", cancellationToken);
                    if (!passReply.StartsWith("230", StringComparison.Ordinal))
                    {
                        throw new InvalidOperationException("رفض السيرفر دخول FTP. تأكد أن حساب الـ API يملك صلاحية ftp.");
                    }
                }
                else if (!userReply.StartsWith("230", StringComparison.Ordinal))
                {
                    throw new InvalidOperationException("رفض السيرفر اسم مستخدم FTP.");
                }

                await session.ExpectAsync("TYPE I", ["200"], cancellationToken);
                return session;
            }
            catch (SocketException ex)
            {
                client.Dispose();
                throw new InvalidOperationException(
                    "تعذر الوصول إلى منفذ FTP (21) على السيرفر. فعّل خدمة ftp من IP → Services ثم أعد المحاولة.",
                    ex);
            }
            catch
            {
                client.Dispose();
                throw;
            }
        }

        public async Task<DataChannel> OpenPassiveAsync(CancellationToken cancellationToken)
        {
            string reply = await CommandAsync("PASV", cancellationToken);
            if (!TryParsePassivePort(reply, out int port))
            {
                throw new InvalidOperationException("تعذر فتح قناة نقل الملف من السيرفر.");
            }

            var dataClient = new TcpClient();
            try
            {
                await dataClient.ConnectAsync(_host, port, cancellationToken);
                NetworkStream stream = dataClient.GetStream();
                stream.ReadTimeout = 90_000;
                stream.WriteTimeout = 90_000;
                return new DataChannel(dataClient, stream);
            }
            catch
            {
                dataClient.Dispose();
                throw;
            }
        }

        public Task ExpectAsync(string command, string[] codes, CancellationToken cancellationToken)
        {
            return ExpectCoreAsync(command, codes, cancellationToken);
        }

        public async Task ReadCompletionAsync(CancellationToken cancellationToken)
        {
            string reply = await ReadReplyAsync(cancellationToken);
            if (!reply.StartsWith("226", StringComparison.Ordinal) && !reply.StartsWith("250", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("لم يكتمل نقل النسخة مع السيرفر.");
            }
        }

        public void Dispose()
        {
            try
            {
                _writer.Write("QUIT\r\n");
                _writer.Flush();
            }
            catch
            {
                // الإغلاق بعد النقل لا يغيّر نتيجة النسخة.
            }

            _reader.Dispose();
            _writer.Dispose();
            _client.Dispose();
        }

        private async Task ExpectCoreAsync(string command, string[] codes, CancellationToken cancellationToken)
        {
            string reply = await CommandAsync(command, cancellationToken);
            if (!codes.Any(code => reply.StartsWith(code, StringComparison.Ordinal)))
            {
                if (reply.StartsWith("550", StringComparison.Ordinal))
                {
                    throw new InvalidOperationException("الملف غير موجود على السيرفر أو لا يمكن كتابته.");
                }

                if (reply.StartsWith("530", StringComparison.Ordinal))
                {
                    throw new InvalidOperationException("حساب السيرفر لا يملك صلاحية نقل الملفات عبر FTP.");
                }

                throw new InvalidOperationException("رفض السيرفر نقل ملف النسخة.");
            }
        }

        private async Task<string> CommandAsync(string command, CancellationToken cancellationToken)
        {
            await _writer.WriteLineAsync(command.AsMemory(), cancellationToken);
            return await ReadReplyAsync(cancellationToken);
        }

        private async Task<string> ReadReplyAsync(CancellationToken cancellationToken)
        {
            string? line = await _reader.ReadLineAsync(cancellationToken);
            if (string.IsNullOrEmpty(line) || line.Length < 3)
            {
                throw new InvalidOperationException("انقطع الرد من خدمة FTP على السيرفر.");
            }

            if (line.Length >= 4 && line[3] == '-')
            {
                string code = line[..3];
                while (true)
                {
                    string? next = await _reader.ReadLineAsync(cancellationToken);
                    if (next is null)
                    {
                        break;
                    }

                    line = next;
                    if (next.StartsWith(code + " ", StringComparison.Ordinal))
                    {
                        break;
                    }
                }
            }

            return line;
        }
    }

    private sealed class DataChannel : IDisposable
    {
        private readonly TcpClient _client;

        public DataChannel(TcpClient client, NetworkStream stream)
        {
            _client = client;
            Stream = stream;
        }

        public NetworkStream Stream { get; }

        public void Dispose()
        {
            Stream.Dispose();
            _client.Dispose();
        }
    }

    [GeneratedRegex(@"\((\d+),(\d+),(\d+),(\d+),(\d+),(\d+)\)")]
    private static partial Regex PassiveModePattern();
}
