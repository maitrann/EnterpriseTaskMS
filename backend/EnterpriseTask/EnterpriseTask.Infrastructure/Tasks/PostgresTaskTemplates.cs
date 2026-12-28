using System.Text.Json;
using EnterpriseTask.Application.Common;
using EnterpriseTask.Application.Tasks;
using EnterpriseTask.Infrastructure.Persistence;
using Microsoft.Extensions.Logging;

namespace EnterpriseTask.Infrastructure.Tasks;

public sealed class PostgresTaskTemplates(ApplicationDbContext dbContext, ITaskAccessReader access, ITaskCommands tasks, ILogger<PostgresTaskTemplates> logger)
    : PostgresCommandBase(dbContext), ITaskTemplates
{
    private sealed class RunRefusedException : Exception;

    public async Task<IReadOnlyList<TaskTemplateDto>> GetAsync(Guid actorUserId, DateOnly today, CancellationToken cancellationToken)
    {
        // The same departments as CanUseDepartmentAsync.
        var canManage = await access.HasPermissionAsync(actorUserId, PermissionCodes.TaskAssign, cancellationToken);
        return await QueryAsync(
            """
            SELECT t.id, t.name, t.department_id, d.name AS department_name, t.content::text AS content, t.repeat_kind, t.repeat_day, t.repeat_since,
                   p.full_name AS saved_by_name, r.run_date, r.failed, r.task_id
            FROM task_templates t JOIN departments d ON d.id = t.department_id LEFT JOIN profiles p ON p.id = t.saved_by
            LEFT JOIN LATERAL (SELECT run_date, failed, task_id FROM task_template_runs WHERE template_id = t.id ORDER BY run_date DESC LIMIT 1) r ON true
            WHERE d.is_active AND (
              EXISTS (SELECT 1 FROM user_roles ur JOIN roles ro ON ro.id = ur.role_id WHERE ur.user_id = @actor AND ro.code IN ('admin', 'director'))
              OR t.department_id IN (SELECT department_id FROM profiles WHERE id = @actor UNION SELECT department_id FROM user_department_scopes WHERE user_id = @actor))
            ORDER BY t.name, t.id;
            """,
            reader =>
            {
                var content = Read(reader.GetStringValue("content"));
                var request = content.ToRequest(reader.GetInt64Value("department_id"), today, today);
                var kind = reader.GetNullableString("repeat_kind");
                var lastDate = reader.GetNullableDateOnly("run_date");
                DateOnly? next = null;
                if (kind is not null)
                {
                    var since = reader.GetNullableDateOnly("repeat_since")!.Value;
                    // A day still waiting for the next round counts as next.
                    var latest = TaskSchedule.Latest(kind, reader.GetInt32Value("repeat_day"), today);
                    next = latest >= since && (lastDate is null || lastDate < latest) ? latest
                        : TaskSchedule.Next(kind, reader.GetInt32Value("repeat_day"), since > today ? since : today.AddDays(1));
                }
                return new TaskTemplateDto(reader.GetGuidValue("id"), reader.GetStringValue("name"), reader.GetInt64Value("department_id"), reader.GetStringValue("department_name"),
                    canManage, content, new(request.Title, today, request.DueDate), kind, kind is null ? null : reader.GetInt32Value("repeat_day"), next,
                    reader.GetNullableString("saved_by_name"),
                    lastDate is { } date ? new(date, reader.GetBoolean(reader.GetOrdinal("failed")), reader.GetNullableGuid("task_id")) : null);
            },
            [("@actor", actorUserId)], cancellationToken);
    }

    // Whoever hands out a department's work writes its templates.
    private async Task<bool> CanManageAsync(Guid actorUserId, long? departmentId, CancellationToken cancellationToken)
        => await access.HasPermissionAsync(actorUserId, PermissionCodes.TaskAssign, cancellationToken)
           && await access.HasPermissionAsync(actorUserId, PermissionCodes.TaskCreate, cancellationToken)
           && await access.CanUseDepartmentAsync(actorUserId, departmentId, cancellationToken);

    public Task<TaskCreateResult> SaveAsync(Guid actorUserId, Guid? id, SaveTaskTemplateRequest request, DateOnly today, CancellationToken cancellationToken)
        => ExecuteInTransactionAsync(async () =>
        {
            if (id is not null)
            {
                var department = await DepartmentAsync(id.Value, cancellationToken);
                if (department is null) return new TaskCreateResult(TaskCommandResult.NotFound);
                if (!await CanManageAsync(actorUserId, department, cancellationToken)) return new TaskCreateResult(TaskCommandResult.Forbidden);
            }
            if (!await CanManageAsync(actorUserId, request.DepartmentId, cancellationToken)) return new TaskCreateResult(TaskCommandResult.Forbidden);
            if (await tasks.HasInvalidReferencesAsync(actorUserId, request.Content.ToRequest(request.DepartmentId!.Value, today, today), cancellationToken))
                return new TaskCreateResult(TaskCommandResult.Conflict);

            IReadOnlyList<(string, object?)> parameters =
            [
                ("@id", id ?? Guid.NewGuid()), ("@department", request.DepartmentId), ("@name", request.Name.Trim()), ("@content", JsonSerializer.Serialize(request.Content)),
                ("@kind", request.RepeatKind), ("@day", request.RepeatDay), ("@today", today), ("@actor", actorUserId), ("@action", id is null ? "task_template.created" : "task_template.updated")
            ];
            var saved = await ExecuteScalarAsync<Guid>(id is null
                ? """
                  INSERT INTO task_templates(id, department_id, name, content, repeat_kind, repeat_day, repeat_since, saved_by)
                  VALUES (@id, @department, @name, @content::jsonb, @kind::varchar, @day::int, CASE WHEN @kind::varchar IS NOT NULL THEN @today::date END, @actor) RETURNING id;
                  """
                : """
                  UPDATE task_templates SET department_id = @department, name = @name, content = @content::jsonb, saved_by = @actor, updated_at = now(),
                    repeat_since = CASE WHEN @kind::varchar IS NULL THEN NULL WHEN (repeat_kind, repeat_day) IS NOT DISTINCT FROM (@kind::varchar, @day::int) THEN repeat_since ELSE @today::date END,
                    repeat_kind = @kind::varchar, repeat_day = @day::int
                  WHERE id = @id RETURNING id;
                  """, parameters, cancellationToken);
            await ExecuteAsync(
                """
                -- Saving is how a refused day is tried again.
                DELETE FROM task_template_runs WHERE template_id = @id AND failed;
                INSERT INTO audit_logs(actor_id, action, entity_name, entity_id, new_value, department_id)
                VALUES (@actor, @action, 'task_template', @id::text, jsonb_build_object('name', @name::text, 'repeat', @kind::text, 'day', @day::int), @department);
                """, parameters, cancellationToken);
            return new TaskCreateResult(TaskCommandResult.Success, saved);
        }, cancellationToken);

    public Task<TaskCommandResult> DeleteAsync(Guid actorUserId, Guid id, CancellationToken cancellationToken)
        => ExecuteInTransactionAsync(async () =>
        {
            var department = await DepartmentAsync(id, cancellationToken);
            if (department is null) return TaskCommandResult.NotFound;
            if (!await CanManageAsync(actorUserId, department, cancellationToken)) return TaskCommandResult.Forbidden;
            await ExecuteAsync(
                """
                INSERT INTO audit_logs(actor_id, action, entity_name, entity_id, old_value, department_id)
                SELECT @actor, 'task_template.deleted', 'task_template', id::text, jsonb_build_object('name', name), department_id FROM task_templates WHERE id = @id;
                DELETE FROM task_templates WHERE id = @id;
                """, [("@actor", actorUserId), ("@id", id)], cancellationToken);
            return TaskCommandResult.Success;
        }, cancellationToken);

    private Task<long?> DepartmentAsync(Guid id, CancellationToken cancellationToken)
        => ExecuteScalarAsync<long?>("SELECT department_id FROM task_templates WHERE id = @id FOR UPDATE;", [("@id", id)], cancellationToken);

    public async Task<int> RunAsync(DateOnly today, CancellationToken cancellationToken)
    {
        var schedules = await QueryAsync(
            """
            SELECT t.id, t.department_id, t.content::text AS content, t.repeat_kind, t.repeat_day, t.repeat_since, p.id AS owner,
                   (SELECT max(run_date) FROM task_template_runs r WHERE r.template_id = t.id) AS last_run
            FROM task_templates t LEFT JOIN profiles p ON p.id = t.saved_by AND p.is_active
            WHERE t.repeat_kind IS NOT NULL AND t.repeat_since <= @today ORDER BY t.id;
            """,
            reader => (Id: reader.GetGuidValue("id"), Department: reader.GetInt64Value("department_id"), Content: reader.GetStringValue("content"),
                Day: TaskSchedule.Latest(reader.GetStringValue("repeat_kind"), reader.GetInt32Value("repeat_day"), today),
                Since: reader.GetNullableDateOnly("repeat_since")!.Value, Owner: reader.GetNullableGuid("owner"), LastRun: reader.GetNullableDateOnly("last_run")),
            [("@today", today)], cancellationToken);

        var created = 0;
        foreach (var item in schedules.Where(item => item.Day >= item.Since && (item.LastRun is null || item.LastRun < item.Day)))
        {
            try
            {
                if (await RunOneAsync(item.Id, item.Day, item.Owner, Read(item.Content).ToRequest(item.Department, item.Day, today), cancellationToken)) created++;
            }
            catch (RunRefusedException)
            {
                // The person lost the right, or someone in the template left. Shown on the template until it is saved again.
                await ExecuteAsync("INSERT INTO task_template_runs(template_id, run_date, failed) SELECT id, @day, true FROM task_templates WHERE id = @id ON CONFLICT DO NOTHING;",
                    [("@id", item.Id), ("@day", item.Day)], cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // Nothing was stored for this day, so the next round tries again. The other templates still run.
                logger.LogWarning(exception, "Recurring task of template {Template} failed; retrying at the next interval.", item.Id);
            }
        }
        return created;
    }

    // The day is claimed and the task created together: a second instance waits here, then finds the day taken.
    private Task<bool> RunOneAsync(Guid template, DateOnly day, Guid? owner, CreateTaskRequest request, CancellationToken cancellationToken)
        => ExecuteInTransactionAsync(async () =>
        {
            if (await ExecuteAsync("INSERT INTO task_template_runs(template_id, run_date) SELECT id, @day FROM task_templates WHERE id = @id ON CONFLICT DO NOTHING;",
                    [("@id", template), ("@day", day)], cancellationToken) == 0) return false;
            var result = owner is null ? new TaskCreateResult(TaskCommandResult.Forbidden) : await tasks.CreateAsync(owner.Value, request, cancellationToken);
            if (result.Result != TaskCommandResult.Success) throw new RunRefusedException();
            await ExecuteAsync("UPDATE task_template_runs SET task_id = @task WHERE template_id = @id AND run_date = @day;",
                [("@task", result.Id), ("@id", template), ("@day", day)], cancellationToken);
            return true;
        }, cancellationToken);

    private static TaskTemplateContent Read(string json) => JsonSerializer.Deserialize<TaskTemplateContent>(json)!;
}
