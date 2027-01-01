using EnterpriseTask.Domain.Tasks;
using Xunit;

namespace EnterpriseTask.Domain.Tests.Tasks;

/// <summary>P3-10: each rule at and just beside its limit.</summary>
public sealed class TaskSuggestionPolicyTests
{
    private static readonly DateOnly Today = new(2027, 1, 11);

    // Ten days in, ten to go, half done: on plan and nothing else the matter.
    private static readonly TaskRiskFacts OnPlan = new(Today, Today.AddDays(-10), Today.AddDays(10), TaskStatusIds.InProgress, 50, true);

    private static string[] Codes(IEnumerable<SuggestionReason> reasons) => reasons.Select(reason => reason.Code).ToArray();

    [Fact]
    public void Risk_IsLowWithoutSigns_AndUnknownWithoutDeadline()
    {
        Assert.Equal(TaskRiskLevel.Low, TaskRiskPolicy.Evaluate(OnPlan).Level);
        Assert.Empty(TaskRiskPolicy.Evaluate(OnPlan).Reasons);
        var open = TaskRiskPolicy.Evaluate(OnPlan with { DueDate = null, UnfinishedPredecessors = 3 });
        Assert.Equal(TaskRiskLevel.Unknown, open.Level);
        Assert.Equal(["noDeadline"], Codes(open.Reasons));
    }

    [Theory]
    [InlineData(26, TaskRiskLevel.Low, null)]
    [InlineData(25, TaskRiskLevel.Medium, 50)]
    [InlineData(1, TaskRiskLevel.Medium, 50)]
    [InlineData(0, TaskRiskLevel.Medium, 50)]
    public void Risk_ComparesProgressWithTimeUsed(int progress, TaskRiskLevel level, int? timeUsed)
    {
        var risk = TaskRiskPolicy.Evaluate(OnPlan with { Progress = progress });
        Assert.Equal(level, risk.Level);
        Assert.Equal(timeUsed, risk.Reasons.SingleOrDefault(reason => reason.Code == "behind")?.Value);
    }

    [Fact]
    public void Risk_FarBehindWeighsMoreThanBehind()
    {
        Assert.Equal(TaskRiskLevel.Medium, TaskRiskPolicy.Evaluate(OnPlan with { Progress = 1, ApprovedExtensions = 1 }).Level);
        Assert.Equal(TaskRiskLevel.High, TaskRiskPolicy.Evaluate(OnPlan with { Progress = 0, ApprovedExtensions = 1 }).Level);
    }

    [Theory]
    [InlineData(3, false)]
    [InlineData(2, true)]
    [InlineData(0, true)]
    public void Risk_NoticesANearDeadline(int daysLeft, bool noticed)
        => Assert.Equal(noticed, Codes(TaskRiskPolicy.Evaluate(OnPlan with { DueDate = Today.AddDays(daysLeft), Progress = 100 }).Reasons).Contains("dueSoon"));

    [Fact]
    public void Risk_OverdueIsHigh_AndNotAlsoCalledSoonOrBehind()
    {
        var late = TaskRiskPolicy.Evaluate(OnPlan with { DueDate = Today.AddDays(-3), Progress = 0 });
        Assert.Equal(TaskRiskLevel.High, late.Level);
        Assert.Equal(new SuggestionReason("overdue", 3), Assert.Single(late.Reasons));
        Assert.Equal(TaskRiskLevel.High, TaskRiskPolicy.Evaluate(OnPlan with { StatusId = TaskStatusIds.Overdue }).Level);
        Assert.Equal(TaskRiskLevel.High, TaskRiskPolicy.Evaluate(OnPlan with { StatusId = TaskStatusIds.Overdue, DueDate = null }).Level);
    }

    [Fact]
    public void Risk_WorkWaitingForApprovalIsNotBehind()
        => Assert.Equal(TaskRiskLevel.Low, TaskRiskPolicy.Evaluate(OnPlan with { StatusId = TaskStatusIds.PendingReview, Progress = 0 }).Level);

    [Fact]
    public void Risk_AddsUpSigns_TheHeaviestFirst()
    {
        var risk = TaskRiskPolicy.Evaluate(OnPlan with { UnfinishedPredecessors = 2, LaterPredecessors = 1, ApprovedExtensions = 1, AssigneeLoad = 5, StatusId = TaskStatusIds.OnHold });
        Assert.Equal(TaskRiskLevel.High, risk.Level);
        Assert.Equal(["blocked", "blockedPastDeadline", "onHold", "extended", "busyAssignee"], Codes(risk.Reasons));
        Assert.Equal(TaskRiskLevel.Medium, TaskRiskPolicy.Evaluate(OnPlan with { UnfinishedPredecessors = 1 }).Level);
        Assert.Equal(TaskRiskLevel.Low, TaskRiskPolicy.Evaluate(OnPlan with { AssigneeLoad = 4, ApprovedExtensions = 1 }).Level);
    }

    [Theory]
    [InlineData(7, TaskRiskLevel.Medium)]
    [InlineData(8, TaskRiskLevel.Low)]
    public void Risk_MissingAssigneeMattersMoreInTheLastWeek(int daysLeft, TaskRiskLevel level)
        => Assert.Equal(level, TaskRiskPolicy.Evaluate(OnPlan with { HasAssignee = false, DueDate = Today.AddDays(daysLeft), Progress = 100 }).Level);

    [Theory]
    [InlineData(0, 0, 0)]   // starts today
    [InlineData(-1, 0, 100)] // one-day work, a day later
    [InlineData(-5, 5, 50)]
    [InlineData(3, 9, 0)]   // not started yet
    public void Risk_ElapsedTimeStaysInRange(int start, int due, int percent)
        => Assert.Equal(percent, TaskRiskPolicy.ElapsedPercent(Today.AddDays(start), Today.AddDays(due == 0 ? start : due), Today));

    private static AssigneeFacts Person(string name, int open = 0, int overdue = 0, int around = 0, int same = 0, int judged = 0, int onTime = 0)
        => new(Guid.NewGuid(), name, open, overdue, around, same, judged, onTime);
    private static string[] Names(params AssigneeFacts[] people) => AssigneeSuggestionPolicy.Rank(people).Select(person => person.Name).ToArray();

    [Fact]
    public void Assignees_FreePeopleComeFirst_ThenExperienceAndPunctuality()
    {
        Assert.Equal(["Rảnh", "Bận"], Names(Person("Bận", open: 4), Person("Rảnh", open: 1)));
        Assert.Equal(["Quen việc", "Mới"], Names(Person("Mới", open: 2), Person("Quen việc", open: 2, same: 3)));
        Assert.Equal(["Đúng hạn", "Hay trễ"], Names(Person("Hay trễ", judged: 4, onTime: 1), Person("Đúng hạn", judged: 4, onTime: 4)));
        Assert.Equal(["Không trễ", "Đang trễ"], Names(Person("Đang trễ", open: 2, overdue: 1), Person("Không trễ", open: 2)));
        Assert.Equal(["Trống lịch", "Trùng hạn"], Names(Person("Trùng hạn", open: 2, around: 2), Person("Trống lịch", open: 2)));
        // Experience does not outweigh a full desk.
        Assert.Equal(["Rảnh", "Giỏi mà bận"], Names(Person("Giỏi mà bận", open: 10, same: 5, judged: 9, onTime: 9), Person("Rảnh")));
    }

    [Fact]
    public void Assignees_AtMostThree_EqualPeopleByName_AndTooFewResultsGiveNoRate()
    {
        Assert.Equal(["A", "B", "C"], Names(Person("D"), Person("C"), Person("B"), Person("A")));
        Assert.Empty(AssigneeSuggestionPolicy.Rank([]));
        Assert.DoesNotContain("onTimeRate", Codes(AssigneeSuggestionPolicy.Rank([Person("A", judged: 2, onTime: 0)])[0].Reasons));
        Assert.Equal(66, AssigneeSuggestionPolicy.Rank([Person("A", judged: 3, onTime: 2)])[0].Reasons.Single(reason => reason.Code == "onTimeRate").Value);
    }

    [Theory]
    [InlineData(8, null, 0, 1L)]
    [InlineData(7, null, 0, 2L)]
    [InlineData(3, null, 0, 2L)]
    [InlineData(1, null, 0, 3L)]
    [InlineData(-2, "high", 0, 4L)]
    [InlineData(8, "critical", 0, 3L)]
    [InlineData(8, "low", 0, 1L)]
    [InlineData(3, "medium", 0, 3L)]
    [InlineData(3, "medium", 3, 4L)]
    [InlineData(null, null, 2, 2L)]
    [InlineData(null, "khác", 0, null)]
    [InlineData(null, null, 0, null)]
    public void Priority_FollowsDeadlineUrgencyAndWaitingWork(int? daysLeft, string? urgency, int waiting, long? expected)
        => Assert.Equal(expected, PrioritySuggestionPolicy.Suggest(Today, daysLeft is { } days ? Today.AddDays(days) : null, urgency, waiting)?.PriorityId);

    [Fact]
    public void Priority_SaysWhy()
        => Assert.Equal([new("overdue", 2), new("urgency", 2), new("waitingTasks", 1)], PrioritySuggestionPolicy.Suggest(Today, Today.AddDays(-2), "high", 1)!.Reasons);
}
