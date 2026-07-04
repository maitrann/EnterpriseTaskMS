namespace EnterpriseTask.Domain.Tasks;

public static class SubTaskIntegrityPolicy
{
    public static bool CanUseDueDate(DateOnly? parentDueDate, DateOnly? subTaskDueDate, bool hasOverride)
    {
        return subTaskDueDate is null
            || parentDueDate is null
            || subTaskDueDate <= parentDueDate
            || hasOverride;
    }
}
