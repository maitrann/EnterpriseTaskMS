using System.Net;
using System.Text.Json;
using Xunit;

namespace EnterpriseTask.Api.Tests.Integration;

[Collection(PostgresCollection.Name)]
[Trait("Category","Integration")]
public sealed class MainListPagingTests(PostgresFixture postgres)
{
    [PostgresFact]
    public async Task ProjectAndRequestPagesPreserveScopeInTotals_FiltersAndStableOrdering()
    {
        await using var db=await postgres.CreateDatabaseAsync();
        await db.ExecuteAsync($$"""
            INSERT INTO departments(company_id,code,name) VALUES (1,'OTHER','Phòng khác');
            INSERT INTO projects(code,name,department_id,created_by,end_date,status,created_at)
            SELECT 'PR-'||i,'Dự án 100%_'||i,CASE WHEN i<=3 THEN 1 ELSE 2 END,'{{TestDatabase.Admin}}','2026-12-31','active','2026-10-21' FROM generate_series(1,7)i;
            INSERT INTO inter_department_requests(code,type,title,description,requester_department_id,target_department_id,requester_user_id,priority,due_date,created_at)
            SELECT 'REQ-'||i,'it-support','Yêu cầu 100%_'||i,'Mô tả',CASE WHEN i<=3 THEN 1 ELSE 2 END,2,'{{TestDatabase.Admin}}','medium','2026-12-31','2026-10-21' FROM generate_series(1,7)i;
            """);
        await using var factory=new ApiFactory(db);using var employee=factory.CreateApiClient(TestDatabase.Employee,"employee");
        foreach(var endpoint in new[]{"projects","inter-department-requests"})
        {
            var seen=new HashSet<string>();
            for(var page=1;page<=3;page++)
            {
                var response=await employee.GetAsync($"/api/{endpoint}?page={page}&pageSize=1&sort=createdAt&direction=asc");response.EnsureSuccessStatusCode();
                using var doc=JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                Assert.Equal(3,doc.RootElement.GetProperty("total").GetInt64());
                var item=Assert.Single(doc.RootElement.GetProperty("items").EnumerateArray());Assert.True(seen.Add(item.GetProperty("id").GetString()!));
            }
            var search=Uri.EscapeDataString(endpoint=="projects"?"DỰ ÁN 100%_1":"YÊU CẦU 100%_1");
            var filtered=await employee.GetAsync($"/api/{endpoint}?search={search}");filtered.EnsureSuccessStatusCode();
            using var body=JsonDocument.Parse(await filtered.Content.ReadAsStringAsync());Assert.Equal(1,body.RootElement.GetProperty("total").GetInt64());
            Assert.Equal(HttpStatusCode.BadRequest,(await employee.GetAsync($"/api/{endpoint}?pageSize=101")).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest,(await employee.GetAsync($"/api/{endpoint}?sort=unknown")).StatusCode);
        }
    }

    [PostgresFact]
    public async Task RequestSlaClockStopsWhenTheRequestIsFinished()
    {
        await using var db=await postgres.CreateDatabaseAsync();
        await db.ExecuteAsync($$"""
            INSERT INTO inter_department_requests(code,type,title,description,requester_department_id,target_department_id,requester_user_id,priority,status,due_date,sla_due_at,created_at,closed_at)
            VALUES ('CLOSED-ON-TIME','it-support','a','a',1,1,'{{TestDatabase.Admin}}','medium','closed','2026-01-10','2026-01-10T10:00Z','2026-01-08','2026-01-09T10:00Z'),
                   ('CLOSED-LATE','it-support','b','b',1,1,'{{TestDatabase.Admin}}','medium','closed','2026-01-10','2026-01-10T10:00Z','2026-01-08','2026-01-11T10:00Z'),
                   ('OPEN-LATE','it-support','c','c',1,1,'{{TestDatabase.Admin}}','medium','processing','2026-01-10','2026-01-10T10:00Z','2026-01-08',NULL);
            """);
        await using var factory=new ApiFactory(db);using var admin=factory.CreateApiClient(TestDatabase.Admin,"admin");
        var response=await admin.GetAsync("/api/inter-department-requests?pageSize=10");response.EnsureSuccessStatusCode();
        using var doc=JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var sla=doc.RootElement.GetProperty("items").EnumerateArray().ToDictionary(i=>i.GetProperty("code").GetString()!,i=>i.GetProperty("sla"));
        Assert.False(sla["CLOSED-ON-TIME"].GetProperty("breached").GetBoolean());Assert.Equal(24,sla["CLOSED-ON-TIME"].GetProperty("remainingHours").GetInt32());
        Assert.True(sla["CLOSED-LATE"].GetProperty("breached").GetBoolean());Assert.Equal(-24,sla["CLOSED-LATE"].GetProperty("remainingHours").GetInt32());
        Assert.True(sla["OPEN-LATE"].GetProperty("breached").GetBoolean());
    }
}
