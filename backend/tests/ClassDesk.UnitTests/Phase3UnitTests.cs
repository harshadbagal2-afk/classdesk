using ClassDesk.Application.Features.Attendance;
using ClassDesk.Application.Features.Timetable;
using FluentAssertions;

namespace ClassDesk.UnitTests;

public sealed class Phase3UnitTests
{
    [Theory]
    [InlineData(10, 0, 10, 100.0)]
    [InlineData(7, 1, 10, 80.0)]
    [InlineData(6, 1, 10, 70.0)]
    [InlineData(0, 0, 0, 0.0)]
    public void AttendanceCalculator_ComputesAccuratePercentage(int present, int late, int total, decimal expected)
    {
        AttendanceCalculator.ComputePercentage(present, late, total).Should().Be(expected);
    }

    [Fact]
    public void AttendanceCalculator_IsLow_RespectsThresholdAndEmptyTotal()
    {
        AttendanceCalculator.IsLow(74.9m, 75m, 10).Should().BeTrue();
        AttendanceCalculator.IsLow(75.0m, 75m, 10).Should().BeFalse();
        AttendanceCalculator.IsLow(0m, 75m, 0).Should().BeFalse();
    }

    [Theory]
    [InlineData(8, 30, 9, 15, 9, 15, 10, 0, false)] // touching boundary = no overlap
    [InlineData(8, 30, 9, 15, 9, 0, 9, 45, true)]   // partial overlap
    [InlineData(8, 30, 10, 0, 9, 0, 9, 30, true)]   // contained
    [InlineData(8, 30, 9, 15, 10, 0, 10, 45, false)] // disjoint
    public void TimeOverlapHelper_DetectsOverlaps(int s1h, int s1m, int e1h, int e1m, int s2h, int s2m, int e2h, int e2m, bool expected)
    {
        TimeOverlapHelper.Overlaps(
            new TimeOnly(s1h, s1m), new TimeOnly(e1h, e1m),
            new TimeOnly(s2h, s2m), new TimeOnly(e2h, e2m)).Should().Be(expected);
    }
}
