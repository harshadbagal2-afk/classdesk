using ClassDesk.Application.Features.Marks;
using FluentAssertions;

namespace ClassDesk.UnitTests;

public sealed class Phase5UnitTests
{
    private static readonly List<GradeBandDto> Bands =
    [
        new(null, "A+", 90, 100, "Outstanding", true),
        new(null, "A", 80, 89.99m, "Excellent", true),
        new(null, "B", 60, 79.99m, "Good", true),
        new(null, "D", 35, 59.99m, "Pass", true),
        new(null, "F", 0, 34.99m, "Fail", false),
    ];

    [Theory]
    [InlineData(92, "A+", true)]
    [InlineData(80, "A", true)]
    [InlineData(35, "D", true)]
    [InlineData(20, "F", false)]
    public void GradeCalculator_MatchesCorrectBand(decimal pct, string expectedCode, bool expectedPass)
    {
        var band = GradeCalculator.MatchBand(pct, Bands);
        band.Code.Should().Be(expectedCode);
        band.IsPassing.Should().Be(expectedPass);
    }

    [Fact]
    public void GradeCalculator_CompetitionRanksHandleTiesProperly()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var c = Guid.NewGuid();
        var d = Guid.NewGuid();

        var ranks = GradeCalculator.ComputeRanks([(a, 95m), (b, 85m), (c, 95m), (d, 70m)]);
        ranks[a].Should().Be(1);
        ranks[c].Should().Be(1);
        ranks[b].Should().Be(3);
        ranks[d].Should().Be(4);
    }
}
