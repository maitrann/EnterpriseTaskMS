using EnterpriseTask.Domain.Tasks;
using Xunit;

namespace EnterpriseTask.Domain.Tests.Tasks;

public sealed class TaskProgressPolicyTests
{
    [Theory]
    [InlineData(-1, 0)]
    [InlineData(0, 0)]
    [InlineData(50, 50)]
    [InlineData(100, 100)]
    [InlineData(101, 100)]
    public void Normalize_ClampsProgressToValidRange(int input, int expected)
    {
        var normalized = TaskProgressPolicy.Normalize(input);

        Assert.Equal(expected, normalized);
    }

    [Theory]
    [InlineData(new int[] { }, 0)]
    [InlineData(new[] { 0 }, 0)]
    [InlineData(new[] { 0, 50, 100 }, 50)]
    [InlineData(new[] { -20, 120 }, 50)]
    [InlineData(new[] { 0, 50 }, 25)]
    [InlineData(new[] { 50, 51 }, 51)]
    public void CalculateSubtaskProgress_AveragesNormalizedProgress(int[] progressValues, int expected)
    {
        var progress = TaskProgressPolicy.CalculateSubtaskProgress(progressValues);

        Assert.Equal(expected, progress);
    }

    [Theory]
    [InlineData(true, true, 100, false, true)]
    [InlineData(false, true, 100, false, false)]
    [InlineData(true, false, 100, false, false)]
    [InlineData(true, true, 99, false, false)]
    [InlineData(true, true, 100, true, false)]
    public void ShouldSuggestParentCompletion_RequiresCompleteNonTerminalSubtasks(
        bool hasSubtasks,
        bool allSubtasksDone,
        int progress,
        bool isTerminalStatus,
        bool expected)
    {
        var shouldSuggest = TaskProgressPolicy.ShouldSuggestParentCompletion(
            hasSubtasks,
            allSubtasksDone,
            progress,
            isTerminalStatus);

        Assert.Equal(expected, shouldSuggest);
    }
}
