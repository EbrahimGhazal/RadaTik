using RadaTik.Services.Clients;
using Xunit;

namespace RadaTik.Tests.Services;

public sealed class CollectionPointProximityTests
{
    [Fact]
    public void OrderNearestFirst_SortsByDistanceThenName()
    {
        var items = new[]
        {
            new Sample("بعيد", 5000),
            new Sample("بدون موقع", null),
            new Sample("قريب ب", 100),
            new Sample("قريب أ", 100),
            new Sample("متوسط", 1200)
        };

        IReadOnlyList<Sample> ordered = CollectionPointProximity.OrderNearestFirst(
            items,
            x => x.DistanceMeters,
            x => x.Name);

        Assert.Equal(["قريب أ", "قريب ب", "متوسط", "بعيد", "بدون موقع"], ordered.Select(x => x.Name).ToArray());
    }

    [Fact]
    public void DistanceMeters_ReturnsNull_WhenCoordinatesMissing()
    {
        Assert.Null(CollectionPointProximity.DistanceMeters(33.5, 36.3, null, 36.3));
        Assert.Null(CollectionPointProximity.DistanceMeters(0, 0, 33.5, 36.3));
    }

    [Fact]
    public void DistanceMeters_IsSmallerForCloserPoint()
    {
        double? near = CollectionPointProximity.DistanceMeters(33.5138, 36.2765, 33.5140, 36.2767);
        double? far = CollectionPointProximity.DistanceMeters(33.5138, 36.2765, 33.5500, 36.3100);

        Assert.NotNull(near);
        Assert.NotNull(far);
        Assert.True(near < far);
    }

    [Theory]
    [InlineData(250, " (~250 م)")]
    [InlineData(2500, " (~2.5 كم)")]
    public void FormatDistanceLabel_UsesMetersOrKilometers(double meters, string expected)
    {
        Assert.Equal(expected, CollectionPointProximity.FormatDistanceLabel(meters));
    }

    private sealed record Sample(string Name, double? DistanceMeters);
}
