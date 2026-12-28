using ClassDesk.Application.Features.Exams;
using ClassDesk.Domain.Enums;
using FluentAssertions;

namespace ClassDesk.UnitTests;

public sealed class Phase6UnitTests
{
    [Fact]
    public void ExamGrader_ScoresSingleMultipleTrueFalse_WithOptionalNegativeMarking()
    {
        var opts = new List<OptionSnapshot>
        {
            new("a", "A", true),
            new("b", "B", false),
            new("c", "C", true),
        };

        // SingleChoice correct
        ExamGrader.ScoreAnswer(QuestionType.SingleChoice, 4m, 1m, true, [opts[0], opts[1]], ["a"]).Should().Be(4m);
        // SingleChoice wrong with negative marking
        ExamGrader.ScoreAnswer(QuestionType.SingleChoice, 4m, 1m, true, [opts[0], opts[1]], ["b"]).Should().Be(-1m);
        // SingleChoice skipped
        ExamGrader.ScoreAnswer(QuestionType.SingleChoice, 4m, 1m, true, [opts[0], opts[1]], []).Should().Be(0m);
        // MultipleChoice exact match vs partial
        ExamGrader.ScoreAnswer(QuestionType.MultipleChoice, 5m, 1m, false, opts, ["a", "c"]).Should().Be(5m);
        ExamGrader.ScoreAnswer(QuestionType.MultipleChoice, 5m, 1m, false, opts, ["a"]).Should().Be(0m);
        // Subjective requires manual grading
        ExamGrader.ScoreAnswer(QuestionType.ShortAnswer, 10m, 0m, false, [], []).Should().BeNull();
    }

    [Fact]
    public void DeterministicShuffle_ProducesStableOrderPerSeed()
    {
        var input = Enumerable.Range(1, 10).ToList();
        var run1 = ExamGrader.DeterministicShuffle(input, "seed-xyz");
        var run2 = ExamGrader.DeterministicShuffle(input, "seed-xyz");
        run1.Should().Equal(run2);
    }
}
