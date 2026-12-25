using RadaTik.Services.MikroTik;
using Xunit;

namespace RadaTik.Tests.Services;

public sealed class MikroTikBackupNameTests
{
    [Fact]
    public void DownloadName_UsesTypeServerAndDate()
    {
        string name = MikroTikBackupNames.BuildDownloadFileName(
            "RB4011iGS+",
            "البرج الرئيسي",
            new DateTime(2026, 10, 10));

        Assert.Equal("RB4011iGS+_البرج_الرئيسي_2026-10-10.backup", name);
    }

    [Fact]
    public void DownloadName_FallsBackWhenTypeOrNameMissing()
    {
        string name = MikroTikBackupNames.BuildDownloadFileName("  ", null, new DateTime(2026, 1, 2));

        Assert.Equal("MikroTik_server_2026-01-02.backup", name);
    }

    [Fact]
    public void SanitizePart_DropsPathCharacters()
    {
        Assert.Equal("Tower_1", MikroTikBackupNames.SanitizePart("Tower/1", "server"));
        Assert.Equal("MikroTik", MikroTikBackupNames.SanitizePart("***", "MikroTik"));
    }

    [Fact]
    public void PassivePort_ReadsHighAndLowBytes()
    {
        bool parsed = MikroTikFtpTransfer.TryParsePassivePort(
            "227 Entering Passive Mode (10,0,0,1,4,20).",
            out int port);

        Assert.True(parsed);
        Assert.Equal(1044, port);
    }

    [Fact]
    public void PassivePort_RejectsReplyWithoutAddress()
    {
        Assert.False(MikroTikFtpTransfer.TryParsePassivePort("200 OK", out _));
    }
}
