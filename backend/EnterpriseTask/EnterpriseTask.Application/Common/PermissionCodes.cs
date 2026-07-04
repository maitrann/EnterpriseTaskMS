namespace EnterpriseTask.Application.Common;

public static class PermissionCodes
{
    public const string TaskCreate = "task.create";
    public const string TaskUpdate = "task.update";
    public const string TaskAssign = "task.assign";
    public const string TaskOverrideSubtaskDueDate = "task.override_subtask_due_date";
    public const string TaskClose = "task.close";
    public const string TaskReopen = "task.reopen";
    public const string CommentCreate = "comment.create";
    public const string InterRequestCreate = "inter_request.create";
    public const string InterRequestProcess = "inter_request.process";
    public const string DashboardViewPersonal = "dashboard.view.personal";
    public const string DashboardViewDepartment = "dashboard.view.department";
    public const string ReportView = "report.view";
}
