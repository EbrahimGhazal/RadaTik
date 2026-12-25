using RadaTik.Services.Traffic;
using Xunit;

namespace RadaTik.Tests.Services.Traffic;

public sealed class ClientDownloadUsageSamplePickerTests
{
    [Fact]
    public void Pick_PrefersServingServerWhenSessionAppearsTwice()
    {
        ClientDownloadMatchTarget[] clients =
        [
            new()
            {
                ClientId = 7,
                UserName = "user7",
                PreferredServerId = 2,
                PresenceServerIds = [1, 2],
            },
        ];
        ClientServerDownloadSample[] samples =
        [
            new(1, "user7", 1000),
            new(2, "user7", 5000),
        ];

        IReadOnlyList<(int ClientId, long DownloadBytes)> picked =
            ClientDownloadUsageSamplePicker.Pick(clients, samples);

        Assert.Single(picked);
        Assert.Equal(7, picked[0].ClientId);
        Assert.Equal(5000, picked[0].DownloadBytes);
    }

    [Fact]
    public void Pick_MatchesQuotedUserName()
    {
        ClientDownloadMatchTarget[] clients =
        [
            new() { ClientId = 3, UserName = "ahmad", PreferredServerId = 9 },
        ];
        ClientServerDownloadSample[] samples = [new(9, "\"ahmad\"", 42)];

        IReadOnlyList<(int ClientId, long DownloadBytes)> picked =
            ClientDownloadUsageSamplePicker.Pick(clients, samples);

        Assert.Single(picked);
        Assert.Equal(42, picked[0].DownloadBytes);
    }
}
