using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using EnterpriseTask.Application.Common;
using EnterpriseTask.Application.Projects;
using EnterpriseTask.Infrastructure.Persistence;
using EnterpriseTask.Infrastructure.Tasks;

namespace EnterpriseTask.Infrastructure.Projects;

public sealed class PostgresProjectQueries(ApplicationDbContext dbContext) : PostgresQueryBase(dbContext), IProjectQueries
{
    private static string Predicate()
    {
        return $"""
            (@isElevated OR p.department_id=@departmentId OR p.owner_id=@userId OR p.created_by=@userId
              OR EXISTS(SELECT 1 FROM project_members m WHERE m.project_id=p.id AND m.user_id=@userId)
              OR EXISTS(SELECT 1 FROM user_department_scopes s WHERE s.user_id=@userId AND s.department_id=p.department_id))
            AND (@search::text IS NULL OR {ListQuerySql.Fold("p.name")} LIKE @search ESCAPE '\' OR {ListQuerySql.Fold("p.code")} LIKE @search ESCAPE '\' OR {ListQuerySql.Fold("p.description")} LIKE @search ESCAPE '\')
            AND (@filterDepartment::bigint IS NULL OR p.department_id=@filterDepartment)
            AND (@owner::uuid IS NULL OR p.owner_id=@owner)
            AND (@status::text IS NULL OR p.status::text=@status)
            AND (@dueFrom::date IS NULL OR p.end_date>=@dueFrom) AND (@dueTo::date IS NULL OR p.end_date<=@dueTo)
            """;
    }
    private static (string Name,object? Value)[] Parameters(UserScope scope, ScopedListQuery query) => [("@userId",scope.UserId),("@departmentId",scope.DepartmentId),("@isElevated",scope.CanSeeAllData),
            ("@search",ListQuerySql.Search(query.Search)),("@filterDepartment",query.DepartmentId),("@owner",query.OwnerId),("@status",query.Status),
            ("@dueFrom",query.DueFrom),("@dueTo",query.DueTo),("@actorUserId",scope.UserId),("@today",BusinessDate.Today()),("@take",query.PageSize),("@skip",((long)query.Page-1)*query.PageSize)];
    private static string BuildReadSql(ScopedListQuery query)
    {
        var predicate=Predicate();
        var order=ListQuerySql.Order(query,"p","name","end_date");
        return $"""
            WITH page AS (
              SELECT p.*, p.xmin::text AS revision FROM projects p
              WHERE {predicate}
              ORDER BY {order} LIMIT @take OFFSET @skip
            )
            SELECT p.id, p.code, p.name, p.description, p.department_id, p.owner_id, p.start_date, p.end_date,
                   p.status::text AS status, p.created_by, p.created_at, p.updated_at,
                   load.task_count, load.active_tasks, load.completed_tasks, load.overdue_tasks, load.progress,
                   (SELECT full_name FROM profiles WHERE id = p.owner_id) AS owner_name, p.revision, {PostgresProjectCommands.CanEditSql} AS can_edit,
                   (SELECT coalesce(json_agg(json_build_object('Id', u.id, 'Name', coalesce(u.full_name, u.email, '')) ORDER BY u.full_name, u.id), '[]')
                    FROM project_members m JOIN profiles u ON u.id = m.user_id WHERE m.project_id = p.id)::text AS members
            FROM page p
            CROSS JOIN LATERAL (
              SELECT count(*)::int AS task_count,
                (count(*) FILTER (WHERE {TaskMetricSql.Open}))::int AS active_tasks,
                (count(*) FILTER (WHERE {TaskMetricSql.Completed}))::int AS completed_tasks,
                (count(*) FILTER (WHERE {TaskMetricSql.Overdue}))::int AS overdue_tasks,
                round(avg(CASE WHEN {TaskMetricSql.Completed} THEN 100 ELSE t.progress END) FILTER (WHERE NOT {TaskMetricSql.Cancelled}))::int AS progress
              FROM tasks t
              LEFT JOIN task_statuses ts ON ts.id = t.status_id
              WHERE t.project_id = p.id AND ({PostgresTaskQueries.ScopeSql})
            ) load
            ORDER BY {order};
            """;
    }

    public async Task<ListPage<ProjectDto>> GetProjectsAsync(UserScope scope, ScopedListQuery query, CancellationToken cancellationToken)
    {
        ListQuerySql.Validate(query);
        await using var snapshot=await DbContext.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead,cancellationToken);
        var predicate=Predicate();
        var parameters=Parameters(scope,query);
        var count=await QueryAsync($"SELECT count(*) FROM projects p WHERE {predicate};",r=>r.GetInt64(0),parameters,cancellationToken);
        var sql=BuildReadSql(query);

        var items=await QueryAsync(sql, reader => new ProjectDto(
            reader.GetGuidValue("id"),
            reader.GetNullableString("code"),
            reader.GetStringValue("name"),
            reader.GetNullableString("description"),
            reader.GetNullableInt64("department_id"),
            reader.GetNullableGuid("owner_id"),
            reader.GetNullableDateOnly("start_date"),
            reader.GetNullableDateOnly("end_date"),
            reader.GetNullableString("status"),
            reader.GetNullableGuid("created_by"),
            reader.GetDateTimeOffsetValue("created_at"),
            reader.GetNullableDateTimeOffset("updated_at"),
            reader.GetInt32Value("task_count"),
            reader.GetInt32Value("active_tasks"),
            reader.GetInt32Value("completed_tasks"),
            reader.GetInt32Value("overdue_tasks"),
            reader["progress"] is int progress ? progress : null,
            reader.GetNullableString("owner_name"),
            JsonSerializer.Deserialize<ProjectMemberDto[]>(reader.GetStringValue("members"))!,
            reader.GetBoolean(reader.GetOrdinal("can_edit")),
            reader.GetStringValue("revision")),
            parameters,
            cancellationToken);
        await snapshot.CommitAsync(cancellationToken);
        return new(items,count[0],query.Page,query.PageSize);
    }
}
