using RadaTik.Security;
using RadaTik.Services.Notifications;
using Xunit;

namespace RadaTik.Tests.Services;

public sealed class NativePushOpenUrlTests
{
    [Fact]
    public void ClientRole_OpensSubscriberInbox()
    {
        Assert.Equal("/clientPortal/Notifications", NativePushOpenUrl.ForRoles([RoleNames.Client]));
    }

    [Fact]
    public void EmployeeRole_OpensEmployeeInbox()
    {
        Assert.Equal("/employee/notifications", NativePushOpenUrl.ForRoles([RoleNames.CompanyEmployee]));
    }
}
