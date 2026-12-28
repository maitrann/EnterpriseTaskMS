using System.Data;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using EnterpriseTask.Application.Common;
using EnterpriseTask.Application.InterDepartmentRequests;
using EnterpriseTask.Infrastructure.Persistence;

namespace EnterpriseTask.Infrastructure.InterDepartmentRequests;

public sealed class PostgresInterDepartmentRequestQueries(ApplicationDbContext dbContext)
    : PostgresQueryBase(dbContext), IInterDepartmentRequestQueries
{
    private static string Predicate()
    {
        return $"""
            (@isElevated
               OR r.requester_user_id = @userId
               OR r.owner_id = @userId
               OR r.requester_department_id = @departmentId
               OR r.target_department_id = @departmentId
               OR EXISTS (
                    SELECT 1
                    FROM user_department_scopes uds
                    WHERE uds.user_id = @userId
                      AND uds.department_id IN (r.requester_department_id, r.target_department_id)
               ))
            AND (@id::uuid IS NULL OR r.id=@id)
            AND (@search::text IS NULL OR {ListQuerySql.Fold("r.title")} LIKE @search ESCAPE '\' OR {ListQuerySql.Fold("r.code")} LIKE @search ESCAPE '\' OR {ListQuerySql.Fold("r.description")} LIKE @search ESCAPE '\')
            AND (@filterDepartment::bigint IS NULL OR r.target_department_id=@filterDepartment)
            AND (@owner::uuid IS NULL OR r.owner_id=@owner)
            AND (@status::text IS NULL OR r.status::text=@status)
            AND (@type::text IS NULL OR r.type::text=@type)
            AND (@priority::text IS NULL OR r.priority::text=@priority)
            AND (@dueFrom::date IS NULL OR r.due_date>=@dueFrom) AND (@dueTo::date IS NULL OR r.due_date<=@dueTo)
            """;
    }
    private static (string Name,object? Value)[] Parameters(UserScope scope, ScopedListQuery query, Guid? id) => [("@id",id),("@userId",scope.UserId),("@departmentId",scope.DepartmentId),("@isElevated",scope.CanSeeAllData),("@isManager",scope.IsManager),
            ("@search",ListQuerySql.Search(query.Search)),("@filterDepartment",query.DepartmentId),("@owner",query.OwnerId),("@status",query.Status),
            ("@type",query.Type),("@priority",query.Priority),("@dueFrom",query.DueFrom),("@dueTo",query.DueTo),
            ("@take",query.PageSize),("@skip",((long)query.Page-1)*query.PageSize)];
    private static string BuildReadSql(ScopedListQuery query)
    {
        var predicate=Predicate();
        return $"""
            SELECT
              r.id::text AS id, r.code, r.type::text AS type, r.title, r.description,
              COALESCE(rd.name, '') AS requester_department,
              COALESCE(r.requester_department_id::text, '') AS requester_department_id,
              COALESCE(ru.full_name, ru.email, ru.employee_code, '') AS requester_name,
              r.requester_user_id,
              COALESCE(td.name, '') AS target_department,
              COALESCE(r.target_department_id::text, '') AS target_department_id,
              COALESCE(ou.full_name, ou.email, ou.employee_code) AS owner,
              r.owner_id::text AS owner_id,
              r.priority::text AS priority,
              r.status::text AS status,
              r.created_at, r.updated_at, r.received_at, r.closed_at, r.due_date,
              COALESCE(p.key::text, r.sla_policy_key::text, r.type::text) AS policy_key,
              COALESCE(p.label, r.type::text) AS policy_label,
              COALESCE(p.target_hours, 24) AS target_hours,
              COALESCE(p.warn_hours, 4) AS warn_hours,
              COALESCE(r.sla_started_at, r.created_at) AS sla_started_at,
              COALESCE(r.sla_due_at, r.due_date::timestamp with time zone) AS sla_due_at,
              r.sla_breached,
              r.form_values::text AS form_values,
              r.latest_message,
              r.note,
              COALESCE(@isElevated OR r.owner_id = @userId OR (@isManager AND (r.target_department_id = @departmentId
                OR EXISTS (SELECT 1 FROM user_department_scopes uds WHERE uds.user_id = @userId AND uds.department_id = r.target_department_id))), FALSE) AS can_coordinate
            FROM inter_department_requests r
            LEFT JOIN departments rd ON rd.id = r.requester_department_id
            LEFT JOIN departments td ON td.id = r.target_department_id
            LEFT JOIN profiles ru ON ru.id = r.requester_user_id
            LEFT JOIN profiles ou ON ou.id = r.owner_id
            LEFT JOIN inter_request_sla_policies p ON p.key = r.sla_policy_key
            WHERE {predicate}
            ORDER BY {ListQuerySql.Order(query,"r","title","due_date")} LIMIT @take OFFSET @skip;
            """;
    }

    public Task<ListPage<InterDepartmentRequestDto>> GetRequestsAsync(UserScope scope, ScopedListQuery query, CancellationToken cancellationToken)
        => GetPageAsync(scope, query, null, cancellationToken);

    // Same access rule and shape as the list.
    public async Task<InterDepartmentRequestDto?> GetRequestAsync(UserScope scope, Guid id, CancellationToken cancellationToken)
        => (await GetPageAsync(scope, new ScopedListQuery(), id, cancellationToken)).Items.SingleOrDefault();

    private async Task<ListPage<InterDepartmentRequestDto>> GetPageAsync(UserScope scope, ScopedListQuery query, Guid? id, CancellationToken cancellationToken)
    {
        ListQuerySql.Validate(query);
        await using var snapshot=await DbContext.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead,cancellationToken);
        var predicate=Predicate();
        var parameters=Parameters(scope,query,id);
        var count=await QueryAsync($"SELECT count(*) FROM inter_department_requests r WHERE {predicate};",r=>r.GetInt64(0),parameters,cancellationToken);
        var sql=BuildReadSql(query);

        var requests = (await QueryAsync(sql, reader =>
        {
            var dueAt = reader.GetDateTimeOffsetValue("sla_due_at");
            // The clock stops when the request is finished. There is no resolved-at column, so a request that is
            // done but not closed yet uses its last update.
            var stoppedAt = reader.GetNullableDateTimeOffset("closed_at")
                ?? (reader.GetStringValue("status") is "done" or "rejected" ? reader.GetNullableDateTimeOffset("updated_at") : null);
            var remainingHours = (int)Math.Round((dueAt - (stoppedAt ?? DateTimeOffset.UtcNow)).TotalHours);

            return new InterDepartmentRequestDto(
                reader.GetStringValue("id"),
                reader.GetStringValue("code"),
                reader.GetStringValue("type"),
                reader.GetStringValue("title"),
                reader.GetStringValue("description"),
                reader.GetStringValue("requester_department"),
                reader.GetStringValue("requester_department_id"),
                reader.GetStringValue("requester_name"),
                reader.GetNullableGuid("requester_user_id"),
                reader.GetStringValue("target_department"),
                reader.GetStringValue("target_department_id"),
                reader.GetNullableString("owner"),
                reader.GetNullableString("owner_id"),
                reader.GetStringValue("priority"),
                reader.GetStringValue("status"),
                FormatDateTime(reader.GetDateTimeOffsetValue("created_at")),
                FormatNullableDateTime(reader.GetNullableDateTimeOffset("updated_at")),
                FormatNullableDateTime(reader.GetNullableDateTimeOffset("received_at")),
                FormatNullableDateTime(reader.GetNullableDateTimeOffset("closed_at")),
                FormatDate(reader.GetNullableDateOnly("due_date")),
                new RequestSlaSnapshotDto(
                    reader.GetStringValue("policy_key"),
                    reader.GetStringValue("policy_label"),
                    reader.GetInt32Value("target_hours"),
                    reader.GetInt32Value("warn_hours"),
                    reader.GetDateTimeOffsetValue("sla_started_at").ToString("O"),
                    dueAt.ToString("O"),
                    remainingHours,
                    reader.GetBooleanValue("sla_breached") || remainingHours < 0),
                ParseFormValues(reader.GetStringValue("form_values")),
                reader.GetNullableString("latest_message"),
                reader.GetNullableString("note"),
                [],
                reader.GetBooleanValue("can_coordinate"));
        },
        parameters,
        cancellationToken)).ToList();

        var visibleIds = requests
            .Select(request => Guid.Parse(request.Id))
            .ToArray();
        var messages = visibleIds.Length == 0
            ? []
            : await GetMessagesAsync(visibleIds, cancellationToken);

        var items=requests
            .Select(request => request with
            {
                Messages = messages.Where(item => item.RequestId == request.Id).Select(item => item.Message).ToList()
            })
            .ToList();
        await snapshot.CommitAsync(cancellationToken);
        return new(items,count[0],query.Page,query.PageSize);
    }

    public Task<IReadOnlyList<RequestDepartmentRefDto>> GetDepartmentOptionsAsync(CancellationToken cancellationToken)
    {
        return QueryAsync(
            "SELECT id::text AS id, name FROM departments ORDER BY name;",
            reader => new RequestDepartmentRefDto(reader.GetStringValue("id"), reader.GetStringValue("name")),
            cancellationToken);
    }

    public Task<IReadOnlyList<RequestOwnerRefDto>> GetOwnerOptionsAsync(CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT u.id::text AS id, COALESCE(u.full_name, u.email, u.employee_code, u.id::text) AS name,
                   d.id::text AS department_id, d.name AS department_name
            FROM profiles u
            JOIN departments d ON d.id = u.department_id
            WHERE u.is_active = TRUE
            ORDER BY d.name, name;
            """;

        return QueryAsync(sql, reader => new RequestOwnerRefDto(
            reader.GetStringValue("id"),
            reader.GetStringValue("name"),
            reader.GetStringValue("department_id"),
            reader.GetStringValue("department_name")), cancellationToken);
    }

    public Task<IReadOnlyList<RequestSlaPolicyDto>> GetSlaPoliciesAsync(CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT key::text AS key, label, target_hours, warn_hours
            FROM inter_request_sla_policies
            ORDER BY label;
            """;

        return QueryAsync(sql, reader => new RequestSlaPolicyDto(
            reader.GetStringValue("key"),
            reader.GetStringValue("label"),
            reader.GetInt32Value("target_hours"),
            reader.GetInt32Value("warn_hours")), cancellationToken);
    }

    private async Task<IReadOnlyList<(string RequestId, RequestMessageDto Message)>> GetMessagesAsync(Guid[] requestIds, CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT m.request_id::text AS request_id, m.id::text AS id, m.author_name,
                   m.author_role::text AS author_role, m.author_department, m.created_at, m.body
            FROM inter_request_messages m
            WHERE m.request_id = ANY(@requestIds)
            ORDER BY m.created_at;
            """;

        return await QueryAsync(sql, reader => (
            reader.GetStringValue("request_id"),
            new RequestMessageDto(
                reader.GetStringValue("id"),
                reader.GetStringValue("author_name"),
                reader.GetStringValue("author_role"),
                reader.GetNullableString("author_department"),
                FormatDateTime(reader.GetDateTimeOffsetValue("created_at")),
                reader.GetStringValue("body"))),
            [("@requestIds", requestIds)],
            cancellationToken);
    }

    private static Dictionary<string, string> ParseFormValues(string value)
    {
        return JsonSerializer.Deserialize<Dictionary<string, string>>(value) ?? [];
    }

    private static string FormatDate(DateOnly? value)
    {
        return value is null ? string.Empty : $"{value.Value.Day:00}/{value.Value.Month:00}/{value.Value.Year}";
    }

    private static string FormatDateTime(DateTimeOffset value)
    {
        // Shown as is, so it must not depend on the time zone of the server.
        return BusinessDate.ToLocal(value).ToString("dd/MM/yyyy HH:mm");
    }

    private static string? FormatNullableDateTime(DateTimeOffset? value)
    {
        return value is null ? null : FormatDateTime(value.Value);
    }
}
