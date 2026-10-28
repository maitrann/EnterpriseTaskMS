using System.Data;
using Microsoft.EntityFrameworkCore;
using EnterpriseTask.Application.Common;
using EnterpriseTask.Application.Projects;
using EnterpriseTask.Infrastructure.Persistence;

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
            ("@dueFrom",query.DueFrom),("@dueTo",query.DueTo),("@take",query.PageSize),("@skip",((long)query.Page-1)*query.PageSize)];
    private static string BuildReadSql(ScopedListQuery query)
    {
        var predicate=Predicate();
        return $"""
            SELECT p.id, code, name, description, department_id, owner_id, start_date, end_date,
                   status::text AS status, created_by, created_at, updated_at
            FROM projects p
            WHERE {predicate}
            ORDER BY {ListQuerySql.Order(query,"p","name","end_date")} LIMIT @take OFFSET @skip;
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
            reader.GetNullableDateTimeOffset("updated_at")),
            parameters,
            cancellationToken);
        await snapshot.CommitAsync(cancellationToken);
        return new(items,count[0],query.Page,query.PageSize);
    }
}
