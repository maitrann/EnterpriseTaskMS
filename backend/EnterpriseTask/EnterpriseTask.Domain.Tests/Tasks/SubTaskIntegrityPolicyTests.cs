using EnterpriseTask.Domain.Tasks;
using Xunit;

namespace EnterpriseTask.Domain.Tests.Tasks;

public sealed class SubTaskIntegrityPolicyTests
{
    [Theory]
    [InlineData(null, "2026-07-10", false, true)]
    [InlineData("2026-07-10", null, false, true)]
    [InlineData("2026-07-10", "2026-07-09", false, true)]
    [InlineData("2026-07-10", "2026-07-10", false, true)]
    [InlineData("2026-07-10", "2026-07-11", false, false)]
    [InlineData("2026-07-10", "2026-07-11", true, true)]
    public void CanUseDueDate_RequiresParentBoundaryUnlessOverride(
        string? parentDueDateValue,
        string? subTaskDueDateValue,
        bool hasOverride,
        bool expected)
    {
        var parentDueDate = ParseDate(parentDueDateValue);
        var subTaskDueDate = ParseDate(subTaskDueDateValue);

        var canUseDueDate = SubTaskIntegrityPolicy.CanUseDueDate(parentDueDate, subTaskDueDate, hasOverride);

        Assert.Equal(expected, canUseDueDate);
    }

    private static DateOnly? ParseDate(string? value)
    {
        return value is null ? null : DateOnly.Parse(value);
    }
}
