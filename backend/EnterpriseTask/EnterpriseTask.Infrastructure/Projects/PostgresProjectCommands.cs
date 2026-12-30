using EnterpriseTask.Application.Common;
using EnterpriseTask.Application.Projects;
using EnterpriseTask.Application.Tasks;
using EnterpriseTask.Infrastructure.Persistence;
using EnterpriseTask.Infrastructure.Tasks;

namespace EnterpriseTask.Infrastructure.Projects;

public sealed class PostgresProjectCommands(ApplicationDbContext dbContext, ITaskAccessReader access) : PostgresCommandBase(dbContext), IProjectCommands
{
    /// <summary>Who may change project p. Also what the list reports as canEdit.</summary>
    internal const string CanEditSql = """
        coalesce(@isElevated OR p.owner_id = @userId OR p.created_by = @userId
          OR (EXISTS (SELECT 1 FROM user_roles ur JOIN role_permissions rp ON rp.role_id = ur.role_id JOIN permissions pe ON pe.id = rp.permission_id
                      WHERE ur.user_id = @userId AND pe.code = 'project.create')
              AND (p.department_id = @departmentId OR EXISTS (SELECT 1 FROM user_department_scopes s WHERE s.user_id = @userId AND s.department_id = p.department_id))), false)
        """;

    public Task<bool> CanCreateAsync(Guid actorUserId, CancellationToken cancellationToken)
        => access.HasPermissionAsync(actorUserId, PermissionCodes.ProjectCreate, cancellationToken);

    public Task<SaveProjectResult> SaveAsync(UserScope scope, Guid? id, SaveProjectRequest request, CancellationToken cancellationToken)
        => ExecuteInTransactionAsync(async () =>
        {
            static SaveProjectResult Refuse(SaveProjectOutcome outcome) => new(outcome);

            // The lock of the task commands: no task can join the project while its open tasks are counted, and no two projects get one code.
            await ExecuteAsync("SELECT pg_advisory_xact_lock(7312404);", [], cancellationToken);

            var members = (request.MemberIds ?? []).Distinct().ToArray();
            var project = id ?? Guid.NewGuid();
            var code = string.IsNullOrWhiteSpace(request.Code) ? null : request.Code.Trim();
            IReadOnlyList<(string, object?)> parameters =
            [
                ("@id", project), ("@code", code), ("@name", request.Name.Trim()), ("@description", string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim()),
                ("@department", request.DepartmentId), ("@owner", request.OwnerId), ("@start", request.StartDate), ("@end", request.EndDate), ("@status", request.Status),
                ("@members", members), ("@userId", scope.UserId), ("@departmentId", scope.DepartmentId), ("@isElevated", scope.CanSeeAllData)
            ];

            long? department = null;
            if (id is not null)
            {
                var current = (await QueryAsync($"SELECT p.department_id, p.xmin::text AS revision, {CanEditSql} AS can_edit FROM projects p WHERE p.id = @id FOR UPDATE OF p;",
                    reader => (Department: reader.GetNullableInt64("department_id"), Revision: reader.GetStringValue("revision"), CanEdit: reader.GetBoolean(reader.GetOrdinal("can_edit"))),
                    parameters.ToArray(), cancellationToken)).Cast<(long? Department, string Revision, bool CanEdit)?>().SingleOrDefault();
                if (current is null) return Refuse(SaveProjectOutcome.NotFound);
                if (!current.Value.CanEdit) return Refuse(SaveProjectOutcome.Forbidden);
                if (current.Value.Revision != request.ExpectedRevision) return Refuse(SaveProjectOutcome.Changed);
                department = current.Value.Department;
            }
            // Leading a project does not allow moving it to another department.
            if (department != request.DepartmentId)
            {
                if (!await CanCreateAsync(scope.UserId, cancellationToken) || !await access.CanUseDepartmentAsync(scope.UserId, request.DepartmentId, cancellationToken))
                    return Refuse(SaveProjectOutcome.Forbidden);
                if (!await ExecuteScalarAsync<bool>("SELECT EXISTS (SELECT 1 FROM departments WHERE id = @department AND is_active);", parameters, cancellationToken))
                    return Refuse(SaveProjectOutcome.UnknownDepartment);
            }
            // People who have left may stay on the project, but cannot be added.
            if (await ExecuteScalarAsync<bool>(
                    """
                    SELECT EXISTS (
                      SELECT 1 FROM unnest(@members::uuid[] || @owner::uuid) person
                      WHERE person IS NOT NULL
                        AND NOT EXISTS (SELECT 1 FROM profiles WHERE id = person AND is_active)
                        AND NOT EXISTS (SELECT 1 FROM project_members WHERE project_id = @id AND user_id = person)
                        AND NOT EXISTS (SELECT 1 FROM projects WHERE id = @id AND owner_id = person));
                    """, parameters, cancellationToken)) return Refuse(SaveProjectOutcome.UnknownPerson);
            if (code is not null && await ExecuteScalarAsync<bool>("SELECT EXISTS (SELECT 1 FROM projects WHERE lower(code) = lower(@code) AND id <> @id);", parameters, cancellationToken))
                return Refuse(SaveProjectOutcome.CodeTaken);
            if (request.IsEnded && await ExecuteScalarAsync<bool>(
                    $"SELECT EXISTS (SELECT 1 FROM tasks t LEFT JOIN task_statuses ts ON ts.id = t.status_id WHERE t.project_id = @id AND t.archived_at IS NULL AND {TaskMetricSql.Open});",
                    parameters, cancellationToken)) return Refuse(SaveProjectOutcome.OpenTasks);

            var before = await SnapshotAsync(project, cancellationToken);
            const string nextCode = "coalesce(@code::text, {0}(SELECT 'DA-' || lpad((coalesce(max(substring(code FROM '^DA-([0-9]{{1,9}})$')::bigint), 0) + 1)::text, 3, '0') FROM projects))";
            await ExecuteAsync(id is null
                ? $"""
                  INSERT INTO projects(id, code, name, description, department_id, owner_id, start_date, end_date, status, created_by)
                  VALUES (@id, {string.Format(nextCode, "")}, @name, @description, @department, @owner, @start, @end, @status::project_status_code, @userId);
                  """
                : $"""
                  UPDATE projects SET code = {string.Format(nextCode, "projects.code, ")}, name = @name, description = @description, department_id = @department, owner_id = @owner,
                    start_date = @start, end_date = @end, status = @status::project_status_code, updated_at = now() WHERE id = @id;
                  """, parameters, cancellationToken);
            await ExecuteAsync(
                """
                DELETE FROM project_members WHERE project_id = @id AND user_id <> ALL(@members);
                INSERT INTO project_members(project_id, user_id) SELECT @id, person FROM unnest(@members::uuid[]) person ON CONFLICT DO NOTHING;
                """, parameters, cancellationToken);
            await ExecuteAsync(
                """
                INSERT INTO audit_logs(actor_id, action, entity_name, entity_id, old_value, new_value, department_id)
                VALUES (@actor, @action, 'project', @id::text, @before::jsonb, @after::jsonb, @department);
                """,
                [("@actor", scope.UserId), ("@action", id is null ? "project.created" : "project.updated"), ("@id", project), ("@before", before),
                 ("@after", await SnapshotAsync(project, cancellationToken)), ("@department", request.DepartmentId)], cancellationToken);
            return new SaveProjectResult(SaveProjectOutcome.Saved, project);
        }, cancellationToken);

    private Task<string?> SnapshotAsync(Guid project, CancellationToken cancellationToken)
        => ExecuteScalarAsync<string>(
            """
            SELECT jsonb_build_object('code', p.code, 'name', p.name, 'status', p.status, 'start_date', p.start_date, 'end_date', p.end_date, 'department_id', p.department_id,
              'projectOwnerId', p.owner_id, 'memberCount', (SELECT count(*) FROM project_members m WHERE m.project_id = p.id))::text
            FROM projects p WHERE p.id = @id;
            """, [("@id", project)], cancellationToken);
}
