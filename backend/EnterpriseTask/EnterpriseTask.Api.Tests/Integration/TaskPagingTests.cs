using System.Net;
using System.Text.Json;
using Xunit;

namespace EnterpriseTask.Api.Tests.Integration;

[Collection(PostgresCollection.Name)]
[Trait("Category", "Integration")]
public sealed class TaskPagingTests(PostgresFixture postgres)
{
    private static async Task SeedAsync(TestDatabase db)
    {
        await TaskLifecycleTests.PrepareAsync(db);
        await db.ExecuteAsync($$"""
            INSERT INTO tasks(code,title,description,department_id,created_by,status_id,priority_id,due_date,is_confidential,created_at)
            SELECT 'PAGE-'||i, CASE WHEN i=1 THEN 'Báo cáo 100%_chính xác' ELSE 'Báo cáo '||i END,
              'Nội dung kiểm thử',1,'{{TestDatabase.Admin}}',1,CASE WHEN i%2=0 THEN 2 ELSE 3 END,
              '2026-12-01'::date+i, i>12, '2026-10-21T00:00:00Z' FROM generate_series(1,20) i;
            INSERT INTO task_assignments(task_id,user_id,assignment_type)
            SELECT id,'{{TestDatabase.Employee}}','assignee' FROM tasks WHERE code IN ('PAGE-1','PAGE-2');
            """);
    }
    private static async Task<JsonElement> Page(HttpClient client,string query)
    {
        var response=await client.GetAsync("/api/tasks?"+query);
        response.EnsureSuccessStatusCode();using var document=JsonDocument.Parse(await response.Content.ReadAsStringAsync());return document.RootElement.Clone();
    }
    [PostgresFact]
    public async Task StablePagesApplyScopeBeforePagingAndCount_AndDoNotLeakConfidentialTotals()
    {
        await using var db=await postgres.CreateDatabaseAsync();await SeedAsync(db);
        await using var factory=new ApiFactory(db);using var manager=factory.CreateApiClient(TestDatabase.Manager,"manager");
        var ids=new HashSet<Guid>();
        for(var page=1;page<=4;page++)
        {
            var result=await Page(manager,$"page={page}&pageSize=3&sort=createdAt&direction=asc");
            Assert.Equal(12,result.GetProperty("total").GetInt64());
            Assert.Equal(page,result.GetProperty("page").GetInt32());
            Assert.Equal(3,result.GetProperty("items").GetArrayLength());
            foreach(var item in result.GetProperty("items").EnumerateArray()) Assert.True(ids.Add(item.GetProperty("id").GetGuid()));
        }
        Assert.Equal(12,ids.Count);
        Assert.Equal(0,(await Page(manager,"page=5&pageSize=3")).GetProperty("items").GetArrayLength());
        using var employee=factory.CreateApiClient(TestDatabase.Employee,"employee");
        Assert.Equal(2,(await Page(employee,"pageSize=1")).GetProperty("total").GetInt64());
        Assert.Equal(0,(await Page(employee,"search=PAGE-20")).GetProperty("total").GetInt64());
        await db.ExecuteAsync("UPDATE tasks SET archived_at=now() WHERE code='PAGE-1';");
        Assert.Equal(1,(await Page(employee,"pageSize=1")).GetProperty("total").GetInt64());
    }
    [PostgresFact]
    public async Task CombinedFiltersLiteralWildcardSearchAndNullLastSortAreServerSide()
    {
        await using var db=await postgres.CreateDatabaseAsync();await SeedAsync(db);
        await using var factory=new ApiFactory(db);using var client=factory.CreateApiClient(TestDatabase.Admin,"admin");
        var query=$"search={Uri.EscapeDataString("BÁO CÁO")}&departmentId=1&assigneeId={TestDatabase.Employee}&priorityId=2&statusIds=1&dueFrom=2026-12-02&dueTo=2026-12-04&sort=dueDate&direction=asc";
        var result=await Page(client,query);
        Assert.Equal(1,result.GetProperty("total").GetInt64());
        Assert.Equal("PAGE-2",Assert.Single(result.GetProperty("items").EnumerateArray()).GetProperty("code").GetString());
        result=await Page(client,"search="+Uri.EscapeDataString("100%_"));
        Assert.Equal(1,result.GetProperty("total").GetInt64());
        Assert.Equal(0,(await Page(client,"search="+Uri.EscapeDataString("%' OR true --"))).GetProperty("total").GetInt64());
        Assert.Equal(0,(await Page(client,"projectId="+Guid.NewGuid())).GetProperty("total").GetInt64());
        await db.ExecuteAsync("UPDATE tasks SET due_date=NULL WHERE code='PAGE-1';");
        result=await Page(client,"search=PAGE-&pageSize=100&sort=dueDate&direction=desc");
        Assert.Equal("PAGE-1",result.GetProperty("items").EnumerateArray().Last().GetProperty("code").GetString());
    }
    [PostgresFact]
    public async Task InvalidBoundsSortDatesAndStatusesReturn400_AndDefaultIsBounded()
    {
        await using var db=await postgres.CreateDatabaseAsync();await SeedAsync(db);
        await using var factory=new ApiFactory(db);using var client=factory.CreateApiClient(TestDatabase.Admin,"admin");
        foreach(var query in new[]{"page=0","page=-1","pageSize=0","pageSize=101","sort=title;drop table tasks","direction=up","statusIds=10","dueFrom=2026-12-31&dueTo=2026-12-01","assigneeId=not-a-uuid","search="+new string('x',201)})
            Assert.Equal(HttpStatusCode.BadRequest,(await client.GetAsync("/api/tasks?"+query.Replace(" ","%20"))).StatusCode);
        var result=await Page(client,"");Assert.Equal(25,result.GetProperty("pageSize").GetInt32());
        result=await Page(client,"page=2147483647&pageSize=100");Assert.Equal(0,result.GetProperty("items").GetArrayLength());
    }
}
