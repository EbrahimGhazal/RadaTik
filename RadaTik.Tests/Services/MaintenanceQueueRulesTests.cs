using RadaTik.Models;
using RadaTik.Services;
using Xunit;

namespace RadaTik.Tests.Services;

public sealed class MaintenanceQueueRulesTests
{
    [Fact]
    public void Apply_Unassigned_KeepsOnlyOpenRequestsWithoutAssignee()
    {
        DateTime today = new(2026, 12, 24);
        IQueryable<MaintenanceRequest> source = Sample().AsQueryable();

        List<int> ids = MaintenanceQueueRules.Apply(source, "unassigned", today)
            .Select(m => m.Id)
            .ToList();

        Assert.Equal([1], ids);
    }

    [Fact]
    public void Apply_Overdue_KeepsOnlyOpenRequestsPastVisitDate()
    {
        DateTime today = new(2026, 12, 24);
        IQueryable<MaintenanceRequest> source = Sample().AsQueryable();

        List<int> ids = MaintenanceQueueRules.Apply(source, "overdue", today)
            .Select(m => m.Id)
            .ToList();

        Assert.Equal([1], ids);
    }

    private static List<MaintenanceRequest> Sample() =>
    [
        new()
        {
            Id = 1,
            Client = new Client { Id = 1, NetworkId = 10 },
            AssignedToId = null,
            Status = MaintenanceRequestStatus.Accepted,
            ScheduledVisitDate = new DateTime(2026, 12, 23)
        },
        new()
        {
            Id = 2,
            Client = new Client { Id = 2, NetworkId = 10 },
            AssignedToId = "tech-1",
            Status = MaintenanceRequestStatus.InProgress,
            ScheduledVisitDate = new DateTime(2026, 12, 26)
        },
        new()
        {
            Id = 3,
            Client = new Client { Id = 3, NetworkId = 10 },
            AssignedToId = null,
            Status = MaintenanceRequestStatus.Completed,
            ScheduledVisitDate = new DateTime(2026, 12, 20)
        }
    ];
}
