using EnterpriseTask.Application.Common;
using EnterpriseTask.Application.Tasks;
using EnterpriseTask.Domain.Tasks;
using EnterpriseTask.Infrastructure.Persistence;
using Npgsql;

namespace EnterpriseTask.Infrastructure.Tasks;

public sealed partial class PostgresTaskCommands(ApplicationDbContext dbContext, ITaskAccessReader taskAccessReader)
    : PostgresCommandBase(dbContext), ITaskCommands
{

    private async Task<T> ExecuteTaskAsync<T>(Guid actor, Func<Task<T>> operation, CancellationToken cancellationToken)
    {
        try { return await ExecuteInTransactionAsync(async () =>
        {
            await ExecuteAsync("SELECT set_config('request.jwt.claim.sub', @actor::text, true); SELECT pg_advisory_xact_lock(7312404);",
                [("@actor", actor)], cancellationToken);
            return await operation();
        }, cancellationToken); }
        catch(PostgresException e) when(e.SqlState is "23514" or "23503" or "42501")
        {
            var result=e.SqlState=="42501"?TaskCommandResult.Forbidden:TaskCommandResult.Conflict;
            if(typeof(T)==typeof(TaskCommandResult)) return (T)(object)result;
            if(typeof(T)==typeof(TaskCreateResult)) return (T)(object)new TaskCreateResult(result);
            throw;
        }
    }

    public Task<TaskCommandResult> SetProgressModeAsync(Guid actorUserId,Guid taskId,SetTaskProgressModeRequest request,CancellationToken token)
        => ExecuteTaskAsync(actorUserId,async () => {
            var access=await taskAccessReader.GetTaskAccessAsync(actorUserId,taskId,PermissionCodes.TaskUpdate,token);
            if(!access.Exists) return TaskCommandResult.NotFound;
            if(!access.CanAccess || !access.HasPermission) return TaskCommandResult.Forbidden;
            if(await IsChecklistLockedAsync(taskId,token)) return TaskCommandResult.Conflict;
            var affected=await ExecuteAsync("UPDATE tasks SET subtask_progress_auto_sync=@mode,updated_at=now() WHERE id=@id AND revision=@revision;",
                [("@mode",request.AutoSync),("@id",taskId),("@revision",request.ExpectedRevision)],token);
            return affected>0?TaskCommandResult.Success:TaskCommandResult.Conflict;
        },token);

    private Task<bool> IsChecklistLockedAsync(Guid task,CancellationToken token)
        => ExecuteScalarAsync<bool>("SELECT archived_at IS NOT NULL OR closed_at IS NOT NULL OR coalesce(status_id,0) IN (6,8) FROM tasks WHERE id=@id;",[("@id",task)],token);

    public Task<TaskCommandResult> ArchiveAsync(Guid actorUserId, Guid taskId, CancellationToken cancellationToken)
        => ExecuteTaskAsync(actorUserId, async () =>
        {
            var access = await taskAccessReader.GetTaskAccessAsync(actorUserId, taskId, "task.archive", cancellationToken);
            if (!access.Exists) return TaskCommandResult.NotFound;
            if (!access.HasPermission || !access.CanAccess) return TaskCommandResult.Forbidden;
            if (await ExecuteScalarAsync<bool>("SELECT EXISTS(SELECT 1 FROM tasks WHERE parent_task_id=@id AND archived_at IS NULL);", [("@id", taskId)], cancellationToken)) return TaskCommandResult.Conflict;
            await ExecuteAsync("""
                UPDATE tasks SET archived_at=now(), archived_by=@actor, updated_at=now() WHERE id=@id;
                INSERT INTO audit_logs(actor_id,action,entity_name,entity_id,new_value)
                VALUES (@actor,'task.archived','task',@id::text,jsonb_build_object('archived',true));
                """, [("@actor",actorUserId),("@id",taskId)],cancellationToken);
            return TaskCommandResult.Success;
        },cancellationToken);

    private async Task<bool> InvalidReferencesAsync(Guid actor, Guid? project, long? department, long? priority,
        Guid? assignee, Guid[]? collaborators, Guid[]? watchers, CancellationToken token)
    {
        var people=(collaborators ?? []).Concat(watchers ?? []).Concat(assignee is {} id ? [id] : []).Distinct().ToArray();
        if(people.Contains(Guid.Empty)) return true;
        if(people.Length>0 && await ExecuteScalarAsync<int>("SELECT count(*)::int FROM profiles WHERE id=ANY(@ids) AND is_active;",[("@ids",people)],token)!=people.Length) return true;
        if(department is not null && !await ExecuteScalarAsync<bool>("SELECT EXISTS(SELECT 1 FROM departments WHERE id=@id AND is_active);",[("@id",department)],token)) return true;
        if(priority is not null && !await ExecuteScalarAsync<bool>("SELECT EXISTS(SELECT 1 FROM task_priorities WHERE id=@id);",[("@id",priority)],token)) return true;
        return project is not null && !await ExecuteScalarAsync<bool>("""
            SELECT EXISTS(SELECT 1 FROM projects p WHERE p.id=@project AND p.status NOT IN ('completed','cancelled') AND (
              p.owner_id=@actor OR p.created_by=@actor OR EXISTS(SELECT 1 FROM project_members m WHERE m.project_id=p.id AND m.user_id=@actor)
              OR EXISTS(SELECT 1 FROM user_roles ur JOIN roles r ON r.id=ur.role_id WHERE ur.user_id=@actor AND r.code IN ('admin','director'))
              OR p.department_id IN (SELECT department_id FROM profiles WHERE id=@actor UNION SELECT department_id FROM user_department_scopes WHERE user_id=@actor)
            ));
            """,[("@project",project),("@actor",actor)],token);
    }

    public Task<bool> HasInvalidReferencesAsync(Guid actorUserId, CreateTaskRequest request, CancellationToken cancellationToken)
        => InvalidReferencesAsync(actorUserId, request.ProjectId, request.DepartmentId, request.PriorityId, request.AssigneeId, request.CollaboratorIds, request.WatcherIds, cancellationToken);

    private async Task<bool> InvalidParentAsync(Guid actor, Guid? parent, Guid? task, CancellationToken token)
    {
        if (parent is null) return false;
        if (parent == task || !await taskAccessReader.CanAccessTaskAsync(actor,parent.Value,token)) return true;
        return task is not null && await ExecuteScalarAsync<bool>("""
            WITH RECURSIVE ancestors AS (
              SELECT id,parent_task_id FROM tasks WHERE id=@parent
              UNION SELECT t.id,t.parent_task_id FROM tasks t JOIN ancestors a ON t.id=a.parent_task_id
            ) SELECT EXISTS(SELECT 1 FROM ancestors WHERE id=@task);
            """, [("@parent",parent),("@task",task)],token);
    }

    // Someone given work by another department may save it, as long as it stays in that department.
    private Task<bool> CanKeepDepartmentAsync(Guid actorUserId, Guid taskId, long? departmentId, CancellationToken cancellationToken)
        => ExecuteScalarAsync<bool>("""
            SELECT EXISTS(SELECT 1 FROM tasks t JOIN task_assignments a ON a.task_id = t.id
                          WHERE t.id = @id AND t.department_id = @department AND a.user_id = @actor AND a.assignment_type IN ('assignee', 'co_assignee'));
            """, [("@id", taskId), ("@department", departmentId), ("@actor", actorUserId)], cancellationToken);

    // Whoever gave the work, or may assign it, decides its deadline; the person who only works on it asks for more time.
    private async Task<bool> CanChangeDeadlineAsync(Guid actorUserId, Guid taskId, CancellationToken cancellationToken)
        => await ExecuteScalarAsync<bool>("SELECT COALESCE(created_by=@actor,FALSE) OR COALESCE(reporter_id=@actor,FALSE) FROM tasks WHERE id=@id;",
               [("@actor", actorUserId), ("@id", taskId)], cancellationToken)
           || await taskAccessReader.HasPermissionAsync(actorUserId, PermissionCodes.TaskAssign, cancellationToken);

    // Task commands run one at a time (advisory lock in ExecuteTaskAsync), so two tasks cannot get the same number.
    // Archived tasks keep theirs. Longer codes from before 2026-12-26 are left alone and not counted.
    private async Task<string> NextTaskCodeAsync(CancellationToken cancellationToken)
        => await ExecuteScalarAsync<string>("""
            SELECT 'CV-' || CASE WHEN n < 1000000 THEN lpad(n::text, 6, '0') ELSE n::text END
            FROM (SELECT COALESCE(max(substring(code FROM '^CV-([0-9]{1,9})$')::bigint), 0) + 1 AS n FROM tasks) next;
            """, [], cancellationToken)
           ?? throw new InvalidOperationException("No task code was generated.");

    private async Task<bool> HasAssignmentChangesAsync(Guid taskId, UpdateTaskRequest request, CancellationToken cancellationToken)
    {
        var assignments = await QueryAsync("SELECT user_id, assignment_type::text FROM task_assignments WHERE task_id=@taskId;",
            reader => (UserId:reader.GetGuid(0), Type:reader.GetString(1)), [("@taskId",taskId)],cancellationToken);
        bool Matches(string type,IEnumerable<Guid> requested) => assignments.Where(a=>a.Type==type).Select(a=>a.UserId).ToHashSet().SetEquals(requested);
        return !Matches("assignee",request.AssigneeId is {} assignee ? [assignee]:[])
            || !Matches("co_assignee",NormalizeUserIds(request.CollaboratorIds))
            || !Matches("watcher",NormalizeUserIds(request.WatcherIds));
    }

    public Task<TaskCreateResult> CreateAsync(Guid actorUserId, CreateTaskRequest request, CancellationToken cancellationToken)
        => ExecuteTaskAsync(actorUserId, () => CreateCoreAsync(actorUserId, request, cancellationToken), cancellationToken);

    private async Task<TaskCreateResult> CreateCoreAsync(Guid actorUserId, CreateTaskRequest request, CancellationToken cancellationToken)
    {
        if (!await taskAccessReader.HasPermissionAsync(actorUserId, PermissionCodes.TaskCreate, cancellationToken))
        {
            return new TaskCreateResult(TaskCommandResult.Forbidden);
        }

        if (!await taskAccessReader.CanUseDepartmentAsync(actorUserId, request.DepartmentId, cancellationToken))
        {
            return new TaskCreateResult(TaskCommandResult.Forbidden);
        }

        if (request.AssigneeId is not null
            && request.AssigneeId.Value != actorUserId
            && !await taskAccessReader.HasPermissionAsync(actorUserId, PermissionCodes.TaskAssign, cancellationToken))
        {
            return new TaskCreateResult(TaskCommandResult.Forbidden);
        }

        if (await InvalidReferencesAsync(actorUserId, request.ProjectId, request.DepartmentId, request.PriorityId,
            request.AssigneeId, request.CollaboratorIds, request.WatcherIds, cancellationToken)) return new TaskCreateResult(TaskCommandResult.Conflict);
        if (await InvalidParentAsync(actorUserId, request.ParentTaskId, null, cancellationToken))
            return new TaskCreateResult(TaskCommandResult.Conflict);
        if (((request.CollaboratorIds?.Length ?? 0) > 0 || (request.WatcherIds?.Length ?? 0) > 0)
            && !await taskAccessReader.HasPermissionAsync(actorUserId, PermissionCodes.TaskAssign, cancellationToken))
            return new TaskCreateResult(TaskCommandResult.Forbidden);
        var collaborators = NormalizeUserIds(request.CollaboratorIds);
        var watchers = NormalizeUserIds(request.WatcherIds);
        // Work with everything the assigned state requires goes straight to its assignee; otherwise it waits as new.
        var statusId = request.AssigneeId is not null && !string.IsNullOrWhiteSpace(request.TaskType) && request.PriorityId is not null && request.DueDate is not null
            ? TaskStatusIds.Assigned : TaskStatusIds.New;
        var code = await NextTaskCodeAsync(cancellationToken);
        const string sql = """
            INSERT INTO tasks (code, project_id, parent_task_id, title, description, task_type, department_id,
                               status_id, priority_id, reporter_id, created_by, start_date, due_date, progress,
                               source, urgency_level, security_level, is_confidential, estimated_hours, actual_hours)
            VALUES (@code, @projectId, @parentTaskId, @title, @description, @taskType, @departmentId,
                    @statusId, @priorityId, @actorUserId, @actorUserId, @startDate, @dueDate, 0,
                    @source, @urgencyLevel, @securityLevel, @isConfidential, @estimatedHours, 0)
            RETURNING id;
            """;

        return await ExecuteInTransactionAsync(async () =>
        {
            var taskId = await ExecuteScalarAsync<Guid>(sql,
                [
                    ("@code", code),
                    ("@projectId", request.ProjectId),
                    ("@parentTaskId", request.ParentTaskId),
                    ("@title", request.Title.Trim()),
                    ("@description", request.Description?.Trim()),
                    ("@taskType", request.TaskType?.Trim()),
                    ("@departmentId", request.DepartmentId),
                    ("@statusId", statusId),
                    ("@priorityId", request.PriorityId),
                    ("@actorUserId", actorUserId),
                    ("@startDate", request.StartDate),
                    ("@dueDate", request.DueDate),
                    ("@source", request.Source?.Trim()),
                    ("@urgencyLevel", request.UrgencyLevel?.Trim()),
                    ("@securityLevel", request.SecurityLevel?.Trim()),
                    ("@isConfidential", IsConfidential(request.SecurityLevel)),
                    ("@estimatedHours", request.EstimatedHours)
                ],
                cancellationToken);

            if (request.AssigneeId is not null)
            {
                await AddTaskAssignmentAsync(taskId, request.AssigneeId.Value, "assignee", actorUserId, cancellationToken);
            }

            foreach (var userId in collaborators)
            {
                await AddTaskAssignmentAsync(taskId, userId, "co_assignee", actorUserId, cancellationToken);
            }

            foreach (var userId in watchers)
            {
                await AddTaskAssignmentAsync(taskId, userId, "watcher", actorUserId, cancellationToken);
            }

            foreach (var tag in NormalizeTags(request.Tags))
            {
                await AddTaskTagAsync(taskId, tag, cancellationToken);
            }

            return new TaskCreateResult(TaskCommandResult.Success, taskId);
        }, cancellationToken);
    }

    public Task<TaskCommandResult> UpdateAsync(Guid actorUserId, Guid taskId, UpdateTaskRequest request, CancellationToken cancellationToken)
        => ExecuteTaskAsync(actorUserId, () => UpdateCoreAsync(actorUserId, taskId, request, cancellationToken), cancellationToken);

    private async Task<TaskCommandResult> UpdateCoreAsync(Guid actorUserId, Guid taskId, UpdateTaskRequest request, CancellationToken cancellationToken)
    {
        var access = await taskAccessReader.GetTaskAccessAsync(actorUserId, taskId, PermissionCodes.TaskUpdate, cancellationToken);
        if (!access.Exists)
        {
            return TaskCommandResult.NotFound;
        }

        if (!access.CanAccess || !access.HasPermission)
        {
            return TaskCommandResult.Forbidden;
        }

        if (!await taskAccessReader.CanUseDepartmentAsync(actorUserId, request.DepartmentId, cancellationToken)
            && !await CanKeepDepartmentAsync(actorUserId, taskId, request.DepartmentId, cancellationToken))
        {
            return TaskCommandResult.Forbidden;
        }

        // A project or parent the task already has may stay, even when the editor cannot browse it.
        var current = (await QueryAsync("SELECT project_id, parent_task_id, due_date FROM tasks WHERE id=@id;",
            reader => (Project: reader.GetNullableGuid("project_id"), Parent: reader.GetNullableGuid("parent_task_id"), DueDate: reader.GetNullableDateOnly("due_date")), [("@id", taskId)], cancellationToken)).Single();
        if (await InvalidReferencesAsync(actorUserId, request.ProjectId == current.Project ? null : request.ProjectId, request.DepartmentId, request.PriorityId,
            request.AssigneeId, request.CollaboratorIds, request.WatcherIds, cancellationToken)) return TaskCommandResult.Conflict;
        var revision = await ExecuteScalarAsync<long>("SELECT revision FROM tasks WHERE id = @id FOR UPDATE;", [("@id", taskId)], cancellationToken);
        if (request.ExpectedRevision != revision) return TaskCommandResult.Conflict;
        if (request.ParentTaskId != current.Parent && await InvalidParentAsync(actorUserId, request.ParentTaskId, taskId, cancellationToken)) return TaskCommandResult.Conflict;
        if (await GetTaskStatusIdAsync(taskId, cancellationToken) == TaskStatusIds.Closed) return TaskCommandResult.Conflict;
        // Otherwise the extension request could be skipped by editing the form.
        if (request.DueDate != current.DueDate && !await CanChangeDeadlineAsync(actorUserId, taskId, cancellationToken)) return TaskCommandResult.Forbidden;
        if (await HasAssignmentChangesAsync(taskId, request, cancellationToken)
            && !await taskAccessReader.HasPermissionAsync(actorUserId, PermissionCodes.TaskAssign, cancellationToken))
            return TaskCommandResult.Forbidden;

        var currentStatusId = await GetTaskStatusIdAsync(taskId, cancellationToken);
        if (request.StatusId is not null
            && request.StatusId != currentStatusId)
        {
            var transitionResult = await ValidateStatusTransitionAsync(
                actorUserId,
                currentStatusId,
                request.StatusId.Value,
                cancellationToken);

            if (transitionResult != TaskCommandResult.Success)
            {
                return transitionResult;
            }
        }

        var progress = TaskProgressPolicy.Normalize(request.Progress);
        if (request.StatusId == TaskStatusIds.Assigned &&
            (string.IsNullOrWhiteSpace(request.TaskType) || request.PriorityId is null || request.DueDate is null || request.AssigneeId is null))
            return TaskCommandResult.Conflict;

        return await ExecuteInTransactionAsync(async () =>
        {
            // The assigned-state BEFORE UPDATE trigger must see the requested people.
            // These changes roll back with the task update if any later write fails.
            await ReplaceSingleAssignmentAsync(taskId, request.AssigneeId, "assignee", actorUserId, cancellationToken);
            await ReplaceAssignmentsAsync(taskId, request.CollaboratorIds, "co_assignee", actorUserId, cancellationToken);
            await ReplaceAssignmentsAsync(taskId, request.WatcherIds, "watcher", actorUserId, cancellationToken);
            var affected = await ExecuteAsync(
                """
                UPDATE tasks
                SET title = @title,
                    description = @description,
                    task_type = @taskType,
                    project_id = @projectId,
                    parent_task_id = @parentTaskId,
                    department_id = @departmentId,
                    status_id = @statusId,
                    priority_id = @priorityId,
                    start_date = @startDate,
                    due_date = @dueDate,
                    progress = @progress,
                    estimated_hours = @estimatedHours,
                    actual_hours = @actualHours,
                    completed_at = CASE
                        WHEN @statusId IN (@completedStatusId, @closedStatusId) THEN COALESCE(completed_at, now())
                        WHEN @statusId IS NOT NULL THEN NULL
                        ELSE completed_at
                    END,
                    closed_at = CASE
                        WHEN @statusId = @closedStatusId THEN COALESCE(closed_at, now())
                        WHEN @statusId IS NOT NULL THEN NULL
                        ELSE closed_at
                    END,
                    source = @source,
                    urgency_level = @urgencyLevel,
                    security_level = @securityLevel,
                    is_confidential = @isConfidential,
                    updated_at = now()
                WHERE id = @taskId;
                """,
                [
                    ("@title", request.Title.Trim()),
                    ("@description", request.Description?.Trim()),
                    ("@taskType", request.TaskType?.Trim()),
                    ("@projectId", request.ProjectId),
                    ("@parentTaskId", request.ParentTaskId),
                    ("@departmentId", request.DepartmentId),
                    ("@statusId", request.StatusId),
                    ("@priorityId", request.PriorityId),
                    ("@startDate", request.StartDate),
                    ("@dueDate", request.DueDate),
                    ("@progress", progress),
                    ("@estimatedHours", request.EstimatedHours),
                    ("@actualHours", request.ActualHours),
                    ("@completedStatusId", TaskStatusIds.Completed),
                    ("@closedStatusId", TaskStatusIds.Closed),
                    ("@source", request.Source?.Trim()),
                    ("@urgencyLevel", request.UrgencyLevel?.Trim()),
                    ("@securityLevel", request.SecurityLevel?.Trim()),
                    ("@isConfidential", IsConfidential(request.SecurityLevel)),
                    ("@taskId", taskId)
                ],
                cancellationToken);

            if (affected == 0)
            {
                return TaskCommandResult.NotFound;
            }

            await ReplaceTagsAsync(taskId, request.Tags, cancellationToken);

            return TaskCommandResult.Success;
        }, cancellationToken);
    }

    public Task<TaskCommandResult> SetDueDateAsync(Guid actorUserId, Guid taskId, SetTaskDueDateRequest request, CancellationToken cancellationToken)
        => ExecuteTaskAsync(actorUserId, async () =>
        {
            var access = await taskAccessReader.GetTaskAccessAsync(actorUserId, taskId, PermissionCodes.TaskUpdate, cancellationToken);
            if (!access.Exists) return TaskCommandResult.NotFound;
            if (!access.CanAccess || !access.HasPermission || !await CanChangeDeadlineAsync(actorUserId, taskId, cancellationToken)) return TaskCommandResult.Forbidden;
            // Finished work keeps the deadline its on-time figure was measured against.
            var affected = await ExecuteAsync("UPDATE tasks SET due_date = @due, updated_at = now() WHERE id = @id AND revision = @revision AND COALESCE(status_id, 0) <> ALL(@finished);",
                [("@due", request.DueDate), ("@id", taskId), ("@revision", request.ExpectedRevision), ("@finished", new[] { TaskStatusIds.Completed, TaskStatusIds.Closed, TaskStatusIds.Cancelled })], cancellationToken);
            return affected > 0 ? TaskCommandResult.Success : TaskCommandResult.Conflict;
        }, cancellationToken);

    public Task<TaskCommandResult> UpdateStatusAsync(Guid actorUserId, Guid taskId, UpdateTaskStatusRequest request, CancellationToken cancellationToken)
        => ExecuteTaskAsync(actorUserId, () => UpdateStatusCoreAsync(actorUserId, taskId, request, cancellationToken), cancellationToken);

    private async Task<TaskCommandResult> UpdateStatusCoreAsync(Guid actorUserId, Guid taskId, UpdateTaskStatusRequest request, CancellationToken cancellationToken)
    {
        var access = await taskAccessReader.GetTaskAccessAsync(actorUserId, taskId, PermissionCodes.TaskUpdate, cancellationToken);
        if (!access.Exists)
        {
            return TaskCommandResult.NotFound;
        }

        if (!access.CanAccess || !access.HasPermission)
        {
            return TaskCommandResult.Forbidden;
        }

        var currentStatusId = await GetTaskStatusIdAsync(taskId, cancellationToken);
        var transitionResult = await ValidateStatusTransitionAsync(
            actorUserId,
            currentStatusId,
            request.StatusId,
            cancellationToken);

        if (transitionResult != TaskCommandResult.Success)
        {
            return transitionResult;
        }

        if (request.StatusId == TaskStatusIds.Assigned && !await ExecuteScalarAsync<bool>("""
            SELECT task_type IS NOT NULL AND length(trim(task_type))>0 AND priority_id IS NOT NULL AND due_date IS NOT NULL
              AND EXISTS(SELECT 1 FROM task_assignments a WHERE a.task_id=t.id AND a.assignment_type='assignee')
            FROM tasks t WHERE id=@id;
            """, [("@id",taskId)], cancellationToken)) return TaskCommandResult.Conflict;

        return await ExecuteInTransactionAsync(async () =>
        {
            var affected = await ExecuteAsync(
                """
                UPDATE tasks
                SET status_id = @statusId,
                    completed_at = CASE
                        WHEN @statusId IN (@completedStatusId, @closedStatusId) THEN COALESCE(completed_at, now())
                        WHEN @statusId <> @closedStatusId THEN NULL
                        ELSE completed_at
                    END,
                    closed_at = CASE
                        WHEN @statusId = @closedStatusId THEN COALESCE(closed_at, now())
                        WHEN @statusId <> @closedStatusId THEN NULL
                        ELSE closed_at
                    END,
                    updated_at = now()
                WHERE id = @taskId;
                """,
                [
                    ("@statusId", request.StatusId),
                    ("@completedStatusId", TaskStatusIds.Completed),
                    ("@closedStatusId", TaskStatusIds.Closed),
                    ("@taskId", taskId)
                ],
                cancellationToken);

            if (affected > 0 && !string.IsNullOrWhiteSpace(request.Note))
            {
                await InsertNoteAsync(actorUserId, taskId, request.Note, cancellationToken);
            }

            return affected > 0 ? TaskCommandResult.Success : TaskCommandResult.NotFound;
        }, cancellationToken);
    }

    public Task<TaskCommandResult> TransferAssigneeAsync(Guid actorUserId, Guid taskId, TransferTaskAssigneeRequest request, CancellationToken cancellationToken)
        => ExecuteTaskAsync(actorUserId, () => TransferAssigneeCoreAsync(actorUserId, taskId, request, cancellationToken), cancellationToken);

    private async Task<TaskCommandResult> TransferAssigneeCoreAsync(Guid actorUserId, Guid taskId, TransferTaskAssigneeRequest request, CancellationToken cancellationToken)
    {
        var access = await taskAccessReader.GetTaskAccessAsync(actorUserId, taskId, PermissionCodes.TaskUpdate, cancellationToken);
        if (!access.Exists)
        {
            return TaskCommandResult.NotFound;
        }

        if (!access.CanAccess || !access.HasPermission || !await taskAccessReader.HasPermissionAsync(actorUserId, PermissionCodes.TaskAssign, cancellationToken))
        {
            return TaskCommandResult.Forbidden;
        }

        return await ExecuteInTransactionAsync(async () =>
        {
            await ReplaceSingleAssignmentAsync(taskId, request.AssigneeId, "assignee", actorUserId, cancellationToken);

            if (!string.IsNullOrWhiteSpace(request.Reason))
            {
                await InsertNoteAsync(actorUserId, taskId, request.Reason, cancellationToken);
            }

            await TouchTaskAsync(taskId, cancellationToken);
            return TaskCommandResult.Success;
        }, cancellationToken);
    }

    public Task<TaskCreateResult> DuplicateAsync(Guid actorUserId, Guid taskId, DuplicateTaskRequest request, CancellationToken cancellationToken)
        => ExecuteTaskAsync(actorUserId, () => DuplicateCoreAsync(actorUserId, taskId, request, cancellationToken), cancellationToken);

    private async Task<TaskCreateResult> DuplicateCoreAsync(Guid actorUserId, Guid taskId, DuplicateTaskRequest request, CancellationToken cancellationToken)
    {
        if (!await taskAccessReader.HasPermissionAsync(actorUserId, PermissionCodes.TaskCreate, cancellationToken))
        {
            return new TaskCreateResult(TaskCommandResult.Forbidden);
        }

        if (!await taskAccessReader.CanAccessTaskAsync(actorUserId, taskId, cancellationToken))
        {
            return new TaskCreateResult(TaskCommandResult.NotFound);
        }

        if (!request.ResetAttachments) return new TaskCreateResult(TaskCommandResult.Conflict);
        if (!request.ResetPeople && !await taskAccessReader.HasPermissionAsync(actorUserId, PermissionCodes.TaskAssign, cancellationToken))
            return new TaskCreateResult(TaskCommandResult.Forbidden);
        var code = await NextTaskCodeAsync(cancellationToken);
        const string sql = """
            INSERT INTO tasks (code, project_id, parent_task_id, title, description, task_type, source,
                               department_id, status_id, priority_id, urgency_level, security_level,
                               reporter_id, created_by, start_date, due_date, progress,
                               subtask_progress_auto_sync, estimated_hours, actual_hours, is_confidential)
            SELECT @code, project_id, NULL, COALESCE(NULLIF(@title, ''), left(title, 289) || ' (bản sao)'),
                   description, task_type, source, department_id,
                   COALESCE((SELECT id FROM task_statuses WHERE code = 'new'), status_id),
                   priority_id, urgency_level, security_level, @actorUserId, @actorUserId,
                   start_date, due_date, 0, subtask_progress_auto_sync, estimated_hours, 0, is_confidential
            FROM tasks
            WHERE id = @taskId
            RETURNING id;
            """;

        return await ExecuteInTransactionAsync(async () =>
        {
            var duplicatedId = await ExecuteScalarAsync<Guid>(sql,
                [
                    ("@code", code),
                    ("@title", request.Title?.Trim()),
                    ("@actorUserId", actorUserId),
                    ("@taskId", taskId)
                ],
                cancellationToken);

            if (duplicatedId == Guid.Empty)
            {
                return new TaskCreateResult(TaskCommandResult.NotFound);
            }

            if (!request.ResetPeople)
            {
                await ExecuteAsync(
                    """
                    INSERT INTO task_assignments (task_id, user_id, assignment_type, assigned_by)
                    SELECT @duplicatedId, user_id, assignment_type, @actorUserId
                    FROM task_assignments
                    WHERE task_id = @taskId
                    ON CONFLICT DO NOTHING;
                    """,
                    [("@duplicatedId", duplicatedId), ("@actorUserId", actorUserId), ("@taskId", taskId)],
                    cancellationToken);

            }
            await ExecuteAsync(
                """
                INSERT INTO subtasks(task_id, title, assignee_id, status, due_date, progress, done, sort_order)
                SELECT @newId, title, CASE WHEN @reset THEN NULL ELSE assignee_id END, 'todo', due_date, 0, FALSE, sort_order
                FROM subtasks WHERE task_id = @source;
                """, [("@newId", duplicatedId), ("@source", taskId), ("@reset", request.ResetPeople)], cancellationToken);

            await ExecuteAsync(
                """
                INSERT INTO task_tags (task_id, tag_id)
                SELECT @duplicatedId, tag_id
                FROM task_tags
                WHERE task_id = @taskId
                ON CONFLICT DO NOTHING;
                """,
                [("@duplicatedId", duplicatedId), ("@taskId", taskId)],
                cancellationToken);

            return new TaskCreateResult(TaskCommandResult.Success, duplicatedId);
        }, cancellationToken);
    }

    public Task<TaskCreateResult> AddCommentAsync(Guid actorUserId, Guid taskId, AddTaskCommentRequest request, CancellationToken cancellationToken)
        => ExecuteTaskAsync(actorUserId, () => AddCommentCoreAsync(actorUserId, taskId, request, cancellationToken), cancellationToken);


    public Task<TaskCreateResult> RequestExtensionAsync(Guid actorUserId, Guid taskId, CreateTaskExtensionRequest request, CancellationToken cancellationToken)
        => ExecuteTaskAsync(actorUserId, () => RequestExtensionCoreAsync(actorUserId, taskId, request, cancellationToken), cancellationToken);

    private async Task<TaskCreateResult> RequestExtensionCoreAsync(Guid actorUserId, Guid taskId, CreateTaskExtensionRequest request, CancellationToken cancellationToken)
    {
        var access = await taskAccessReader.GetTaskAccessAsync(actorUserId, taskId, PermissionCodes.TaskUpdate, cancellationToken);
        if (!access.Exists || !access.CanAccess)
        {
            return new TaskCreateResult(TaskCommandResult.NotFound);
        }
        if (!access.HasPermission) return new TaskCreateResult(TaskCommandResult.Forbidden);

        if (await ExecuteScalarAsync<bool>("SELECT EXISTS(SELECT 1 FROM task_extension_requests WHERE task_id=@id AND status='pending');", [("@id", taskId)], cancellationToken))
            return new TaskCreateResult(TaskCommandResult.Conflict);
        const string sql = """
            INSERT INTO task_extension_requests (task_id, requested_due_date, reason, requested_by_user_id)
            VALUES (@taskId, @requestedDueDate, @reason, @actorUserId)
            RETURNING id;
            """;

        var id = await ExecuteScalarAsync<Guid>(sql,
            [
                ("@taskId", taskId),
                ("@requestedDueDate", request.RequestedDueDate),
                ("@reason", request.Reason.Trim()),
                ("@actorUserId", actorUserId)
            ],
            cancellationToken);

        return new TaskCreateResult(TaskCommandResult.Success, id);
    }

    public Task<TaskCommandResult> ReviewExtensionAsync(Guid actorUserId, Guid taskId, Guid requestId, ReviewTaskExtensionRequest request, CancellationToken cancellationToken)
        => ExecuteTaskAsync(actorUserId, () => ReviewExtensionCoreAsync(actorUserId, taskId, requestId, request, cancellationToken), cancellationToken);

    private async Task<TaskCommandResult> ReviewExtensionCoreAsync(Guid actorUserId, Guid taskId, Guid requestId, ReviewTaskExtensionRequest request, CancellationToken cancellationToken)
    {
        var access = await taskAccessReader.GetTaskAccessAsync(actorUserId, taskId, PermissionCodes.TaskUpdate, cancellationToken);
        if (!access.Exists || !await ExtensionRequestExistsAsync(taskId, requestId, cancellationToken))
        {
            return TaskCommandResult.NotFound;
        }

        if (!access.CanAccess || !access.HasPermission)
        {
            return TaskCommandResult.Forbidden;
        }

        if (!await CanChangeDeadlineAsync(actorUserId, taskId, cancellationToken))
        {
            return TaskCommandResult.Forbidden;
        }

        return await ExecuteInTransactionAsync(async () =>
        {
            var affected = await ExecuteAsync(
                """
                UPDATE task_extension_requests
                SET status = CASE WHEN @approved THEN 'approved'::public.extension_request_status ELSE 'rejected'::public.extension_request_status END,
                    reviewed_by_user_id = @actorUserId,
                    reviewed_at = now(),
                    review_note = @reviewNote
                WHERE id = @requestId AND task_id = @taskId AND status = 'pending';
                """,
                [
                    ("@approved", request.Approved),
                    ("@actorUserId", actorUserId),
                    ("@reviewNote", request.ReviewNote?.Trim()),
                    ("@requestId", requestId),
                    ("@taskId", taskId)
                ],
                cancellationToken);

            if (affected == 0)
            {
                return TaskCommandResult.NotFound;
            }

            if (request.Approved)
            {
                await ExecuteAsync(
                    """
                    UPDATE tasks
                    SET due_date = (
                        SELECT requested_due_date
                        FROM task_extension_requests
                        WHERE id = @requestId AND task_id = @taskId
                    ),
                    updated_at = now()
                    WHERE id = @taskId;
                    """,
                    [("@requestId", requestId), ("@taskId", taskId)],
                    cancellationToken);
            }
            else
            {
                await TouchTaskAsync(taskId, cancellationToken);
            }

            return TaskCommandResult.Success;
        }, cancellationToken);
    }

    public Task<TaskCreateResult> CreateSubTaskAsync(Guid actorUserId, Guid taskId, CreateSubTaskRequest request, CancellationToken cancellationToken)
        => ExecuteTaskAsync(actorUserId, () => CreateSubTaskCoreAsync(actorUserId, taskId, request, cancellationToken), cancellationToken);

    private async Task<TaskCreateResult> CreateSubTaskCoreAsync(Guid actorUserId, Guid taskId, CreateSubTaskRequest request, CancellationToken cancellationToken)
    {
        var access = await taskAccessReader.GetTaskAccessAsync(actorUserId, taskId, PermissionCodes.TaskUpdate, cancellationToken);
        if (!access.Exists)
        {
            return new TaskCreateResult(TaskCommandResult.NotFound);
        }

        if (!access.CanAccess || !access.HasPermission)
        {
            return new TaskCreateResult(TaskCommandResult.Forbidden);
        }

        if (await IsChecklistLockedAsync(taskId,cancellationToken)) return new TaskCreateResult(TaskCommandResult.Conflict);

        const string sql = """
            INSERT INTO subtasks (task_id, title, assignee_id, due_date, progress, done, sort_order)
            VALUES (@taskId, @title, @assigneeId, @dueDate, @progress, @done,
                    COALESCE((SELECT MAX(sort_order) + 1 FROM subtasks WHERE task_id = @taskId), 1))
            RETURNING id;
            """;
        var progress = TaskProgressPolicy.Normalize(request.Progress ?? 0);

        var id = await ExecuteScalarAsync<Guid>(sql,
            [
                ("@taskId", taskId),
                ("@title", request.Title.Trim()),
                ("@assigneeId", request.AssigneeId),
                ("@dueDate", request.DueDate),
                ("@progress", progress),
                ("@done", progress == 100)
            ],
            cancellationToken);

        return new TaskCreateResult(TaskCommandResult.Success, id);
    }

    public Task<TaskCommandResult> UpdateSubTaskAsync(Guid actorUserId, Guid taskId, Guid subTaskId, UpdateSubTaskRequest request, CancellationToken cancellationToken)
        => ExecuteTaskAsync(actorUserId, () => UpdateSubTaskCoreAsync(actorUserId, taskId, subTaskId, request, cancellationToken), cancellationToken);

    private async Task<TaskCommandResult> UpdateSubTaskCoreAsync(Guid actorUserId, Guid taskId, Guid subTaskId, UpdateSubTaskRequest request, CancellationToken cancellationToken)
    {
        var access = await taskAccessReader.GetTaskAccessAsync(actorUserId, taskId, PermissionCodes.TaskUpdate, cancellationToken);
        if (!access.Exists || !await SubTaskExistsAsync(taskId, subTaskId, cancellationToken))
        {
            return TaskCommandResult.NotFound;
        }

        if (!access.CanAccess || !access.HasPermission)
        {
            return TaskCommandResult.Forbidden;
        }

        if (await IsChecklistLockedAsync(taskId,cancellationToken)) return TaskCommandResult.Conflict;

        int? progress = request.Progress is null ? null : TaskProgressPolicy.Normalize(request.Progress.Value);
        var affected = await ExecuteAsync(
            """
            UPDATE subtasks
            SET title = COALESCE(@title, title),
                assignee_id = CASE WHEN @clearAssignee THEN NULL ELSE COALESCE(@assigneeId, assignee_id) END,
                due_date = CASE WHEN @clearDueDate THEN NULL ELSE COALESCE(@dueDate, due_date) END,
                progress = COALESCE(@progress, progress),
                done = COALESCE(@done, done),
                updated_at = now()
            WHERE id = @subTaskId AND task_id = @taskId;
            """,
            [
                ("@clearAssignee", request.ClearAssignee), ("@clearDueDate", request.ClearDueDate),
                ("@title", request.Title?.Trim()),
                ("@assigneeId", request.AssigneeId),
                ("@dueDate", request.DueDate),
                ("@progress", progress),
                ("@done", request.Done),
                ("@subTaskId", subTaskId),
                ("@taskId", taskId)
            ],
            cancellationToken);

        return affected > 0 ? TaskCommandResult.Success : TaskCommandResult.NotFound;
    }

    public Task<TaskCommandResult> DeleteSubTaskAsync(Guid actorUserId, Guid taskId, Guid subTaskId, CancellationToken cancellationToken)
        => ExecuteTaskAsync(actorUserId, () => DeleteSubTaskCoreAsync(actorUserId, taskId, subTaskId, cancellationToken), cancellationToken);

    private async Task<TaskCommandResult> DeleteSubTaskCoreAsync(Guid actorUserId, Guid taskId, Guid subTaskId, CancellationToken cancellationToken)
    {
        var access = await taskAccessReader.GetTaskAccessAsync(actorUserId, taskId, PermissionCodes.TaskUpdate, cancellationToken);
        if (!access.Exists || !await SubTaskExistsAsync(taskId, subTaskId, cancellationToken))
        {
            return TaskCommandResult.NotFound;
        }

        if (!access.CanAccess || !access.HasPermission)
        {
            return TaskCommandResult.Forbidden;
        }

        if (await IsChecklistLockedAsync(taskId,cancellationToken)) return TaskCommandResult.Conflict;

        var affected = await ExecuteAsync(
            "DELETE FROM subtasks WHERE id = @subTaskId AND task_id = @taskId;",
            [("@subTaskId", subTaskId), ("@taskId", taskId)],
            cancellationToken);

        return affected > 0 ? TaskCommandResult.Success : TaskCommandResult.NotFound;
    }

    // Both replace helpers leave unchanged people alone, so the audit log and notifications only report real changes.
    private async Task ReplaceSingleAssignmentAsync(
        Guid taskId,
        Guid? userId,
        string assignmentType,
        Guid actorUserId,
        CancellationToken cancellationToken)
    {
        await ExecuteAsync(
            "DELETE FROM task_assignments WHERE task_id = @taskId AND assignment_type = CAST(@assignmentType AS public.task_assignment_type) AND user_id <> ALL(@keep);",
            [("@taskId", taskId), ("@assignmentType", assignmentType), ("@keep", userId is null ? Array.Empty<Guid>() : new[] { userId.Value })],
            cancellationToken);

        if (userId is null)
        {
            return;
        }

        await ExecuteAsync(
            """
            INSERT INTO task_assignments (task_id, user_id, assignment_type, assigned_by)
            VALUES (@taskId, @userId, CAST(@assignmentType AS public.task_assignment_type), @actorUserId)
            ON CONFLICT DO NOTHING;
            """,
            [("@taskId", taskId), ("@userId", userId.Value), ("@assignmentType", assignmentType), ("@actorUserId", actorUserId)],
            cancellationToken);
    }

    private async Task AddTaskAssignmentAsync(
        Guid taskId,
        Guid userId,
        string assignmentType,
        Guid actorUserId,
        CancellationToken cancellationToken)
    {
        await ExecuteAsync(
            """
            INSERT INTO task_assignments (task_id, user_id, assignment_type, assigned_by)
            VALUES (@taskId, @userId, @assignmentType::task_assignment_type, @actorUserId)
            ON CONFLICT DO NOTHING;
            """,
            [
                ("@taskId", taskId),
                ("@userId", userId),
                ("@assignmentType", assignmentType),
                ("@actorUserId", actorUserId)
            ],
            cancellationToken);
    }

    private async Task AddTaskTagAsync(Guid taskId, string tagName, CancellationToken cancellationToken)
    {
        const string sql = """
            WITH inserted_tag AS (
                INSERT INTO tags (name)
                VALUES (@tagName)
                ON CONFLICT (name) DO UPDATE SET name = EXCLUDED.name
                RETURNING id
            )
            INSERT INTO task_tags (task_id, tag_id)
            SELECT @taskId, id FROM inserted_tag
            ON CONFLICT DO NOTHING;
            """;

        await ExecuteAsync(sql, [("@taskId", taskId), ("@tagName", tagName)], cancellationToken);
    }

    private static Guid[] NormalizeUserIds(Guid[]? userIds)
    {
        return (userIds ?? [])
            .Where(id => id != Guid.Empty)
            .Distinct()
            .ToArray();
    }

    private static string[] NormalizeTags(string[]? tags)
    {
        return (tags ?? [])
            .Select(tag => tag.Trim())
            .Where(tag => !string.IsNullOrWhiteSpace(tag))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static bool IsConfidential(string? securityLevel)
    {
        return securityLevel?.Trim().Equals("internal", StringComparison.OrdinalIgnoreCase) == false;
    }

    private async Task ReplaceAssignmentsAsync(
        Guid taskId,
        IReadOnlyCollection<Guid>? userIds,
        string assignmentType,
        Guid actorUserId,
        CancellationToken cancellationToken)
    {
        await ExecuteAsync(
            "DELETE FROM task_assignments WHERE task_id = @taskId AND assignment_type = CAST(@assignmentType AS public.task_assignment_type) AND user_id <> ALL(@keep);",
            [("@taskId", taskId), ("@assignmentType", assignmentType), ("@keep", NormalizeUserIds(userIds?.ToArray()))],
            cancellationToken);

        foreach (var userId in (userIds ?? []).Distinct())
        {
            await ExecuteAsync(
                """
                INSERT INTO task_assignments (task_id, user_id, assignment_type, assigned_by)
                VALUES (@taskId, @userId, CAST(@assignmentType AS public.task_assignment_type), @actorUserId)
                ON CONFLICT DO NOTHING;
                """,
                [("@taskId", taskId), ("@userId", userId), ("@assignmentType", assignmentType), ("@actorUserId", actorUserId)],
                cancellationToken);
        }
    }

    private async Task ReplaceTagsAsync(Guid taskId, IReadOnlyCollection<string>? tags, CancellationToken cancellationToken)
    {
        await ExecuteAsync("DELETE FROM task_tags WHERE task_id = @taskId;", [("@taskId", taskId)], cancellationToken);

        foreach (var tag in (tags ?? []).Select(item => item.Trim()).Where(item => !string.IsNullOrWhiteSpace(item)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var tagId = await ExecuteScalarAsync<long>(
                """
                INSERT INTO tags (name)
                VALUES (@name)
                ON CONFLICT (name) DO UPDATE SET name = EXCLUDED.name
                RETURNING id;
                """,
                [("@name", tag)],
                cancellationToken);

            await ExecuteAsync(
                """
                INSERT INTO task_tags (task_id, tag_id)
                VALUES (@taskId, @tagId)
                ON CONFLICT DO NOTHING;
                """,
                [("@taskId", taskId), ("@tagId", tagId)],
                cancellationToken);
        }
    }

    private Task<int> InsertNoteAsync(Guid actor, Guid task, string note, CancellationToken token)
        => ExecuteAsync("INSERT INTO task_comments(task_id,user_id,content) VALUES (@task,@actor,@note);",
            [("@task",task),("@actor",actor),("@note",note.Trim())],token);

    private async Task TouchTaskAsync(Guid taskId, CancellationToken cancellationToken)
    {
        await ExecuteAsync("UPDATE tasks SET updated_at = now() WHERE id = @taskId;", [("@taskId", taskId)], cancellationToken);
    }

    private async Task<bool> ExtensionRequestExistsAsync(Guid taskId, Guid requestId, CancellationToken cancellationToken)
    {
        const string sql = "SELECT EXISTS (SELECT 1 FROM task_extension_requests WHERE id = @requestId AND task_id = @taskId);";
        return await ExecuteScalarAsync<bool>(sql,
            [("@requestId", requestId), ("@taskId", taskId)],
            cancellationToken);
    }

    private async Task<long?> GetTaskStatusIdAsync(Guid taskId, CancellationToken cancellationToken)
    {
        const string sql = "SELECT status_id FROM tasks WHERE id = @taskId;";
        return await ExecuteScalarAsync<long?>(sql, [("@taskId", taskId)], cancellationToken);
    }

    private async Task<TaskCommandResult> ValidateStatusTransitionAsync(
        Guid actorUserId,
        long? currentStatusId,
        long nextStatusId,
        CancellationToken cancellationToken)
    {
        var isClosedReopen = currentStatusId == TaskStatusIds.Closed && nextStatusId == TaskStatusIds.InProgress;
        var allowClosedReopen = isClosedReopen
            && await taskAccessReader.HasPermissionAsync(actorUserId, PermissionCodes.TaskReopen, cancellationToken);

        if (!TaskWorkflowPolicy.CanTransition(currentStatusId, nextStatusId, allowClosedReopen))
        {
            return TaskCommandResult.Conflict;
        }

        if (nextStatusId == TaskStatusIds.Closed
            && !await taskAccessReader.HasPermissionAsync(actorUserId, PermissionCodes.TaskClose, cancellationToken))
        {
            return TaskCommandResult.Forbidden;
        }

        return TaskCommandResult.Success;
    }

    private async Task<bool> SubTaskExistsAsync(Guid taskId, Guid subTaskId, CancellationToken cancellationToken)
    {
        const string sql = "SELECT EXISTS (SELECT 1 FROM subtasks WHERE id = @subTaskId AND task_id = @taskId);";
        return await ExecuteScalarAsync<bool>(sql,
            [("@subTaskId", subTaskId), ("@taskId", taskId)],
            cancellationToken);
    }
}
