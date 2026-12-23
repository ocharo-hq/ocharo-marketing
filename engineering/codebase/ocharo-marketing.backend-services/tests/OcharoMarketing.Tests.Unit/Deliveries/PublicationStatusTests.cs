using AwesomeAssertions;
using OcharoMarketing.Domain.Core.Extensions;
using OcharoMarketing.Domain.Deliveries;
using OcharoMarketing.Domain.Deliveries.Enums;
using OcharoMarketing.Domain.Posts.Enums;
using Xunit;

namespace OcharoMarketing.Tests.Unit.Deliveries;

/// <summary>What the calendar shows for each state of a publication operation.</summary>
public sealed class PublicationStatusTests
{
    [Fact]
    public void ToScheduleStatus_ShouldLeaveAHeldPlanPlannedAndMirrorTheRest()
    {
        PublicationStatus.Held.ToScheduleStatus().Should().Be(ScheduleStatus.Planned);
        foreach (var status in Enum.GetValues<PublicationStatus>().Where(status => status != PublicationStatus.Held))
            status.ToScheduleStatus().ToText().Should().Be(status.ToText());
    }
}
