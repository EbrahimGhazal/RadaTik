using RadaTik.Models;
using Xunit;

namespace RadaTik.Tests.Services;

public sealed class ProfileSubscriberVisibilityTests
{
    [Fact]
    public void NewProfile_IsVisibleToSubscriber_DefaultsToTrue()
    {
        Profile profile = new();
        Assert.True(profile.IsVisibleToSubscriber);
    }

    [Fact]
    public void ToggleVisibility_FlipsFlag()
    {
        Profile profile = new() { IsVisibleToSubscriber = true };
        profile.IsVisibleToSubscriber = !profile.IsVisibleToSubscriber;
        Assert.False(profile.IsVisibleToSubscriber);
        profile.IsVisibleToSubscriber = !profile.IsVisibleToSubscriber;
        Assert.True(profile.IsVisibleToSubscriber);
    }
}
