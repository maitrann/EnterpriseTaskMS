namespace EnterpriseTask.Domain.Tasks;

public static class TaskProgressPolicy
{
    public static int Normalize(int progress)
    {
        return Math.Clamp(progress, 0, 100);
    }

    public static int CalculateSubtaskProgress(IEnumerable<int> progressValues)
    {
        var normalized = progressValues.Select(Normalize).ToArray();
        if (normalized.Length == 0)
        {
            return 0;
        }

        return (int)Math.Round(normalized.Average(), MidpointRounding.AwayFromZero);
    }

    public static bool ShouldSuggestParentCompletion(bool hasSubtasks, bool allSubtasksDone, int progress, bool isTerminalStatus)
    {
        return hasSubtasks
            && allSubtasksDone
            && Normalize(progress) == 100
            && !isTerminalStatus;
    }
}
