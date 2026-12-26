using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace EnterpriseTask.Api.Tests.Integration;

[Collection(PostgresCollection.Name)]
[Trait("Category", "Integration")]
public sealed class RequestAccessTests(PostgresFixture postgres)
{
    private const string RequestId = "bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb";

    [PostgresFact]
    public async Task CanCoordinateMatchesWhatTheCommandsAllow()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await db.ExecuteAsync($$"""
            INSERT INTO departments(company_id,code,name) VALUES (1,'IT','Công nghệ');
            UPDATE profiles SET department_id=2 WHERE id IN ('{{TestDatabase.Manager}}','{{TestDatabase.Owner}}');
            INSERT INTO inter_department_requests(id,code,type,title,description,requester_department_id,target_department_id,requester_user_id,priority,due_date)
            VALUES ('{{RequestId}}','REQ-1','it-support','a','a',1,2,'{{TestDatabase.Employee}}','medium','2026-12-31');
            """);
        await using var factory = new ApiFactory(db);
        async Task<bool> CanCoordinateAsync(HttpClient client)
        {
            using var doc = JsonDocument.Parse(await client.GetStringAsync("/api/inter-department-requests"));
            return Assert.Single(doc.RootElement.GetProperty("items").EnumerateArray()).GetProperty("canCoordinate").GetBoolean();
        }

        // The requester, and a colleague in the receiving department, see the request but may not process it.
        using var requester = factory.CreateApiClient(TestDatabase.Employee, "employee");
        using var colleague = factory.CreateApiClient(TestDatabase.Owner, "employee", 2);
        foreach (var client in new[] { requester, colleague })
        {
            Assert.False(await CanCoordinateAsync(client));
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync($"/api/inter-department-requests/{RequestId}/acknowledge", new { })).StatusCode);
        }

        // The manager of the receiving department may.
        using var manager = factory.CreateApiClient(TestDatabase.Manager, "manager", 2);
        Assert.True(await CanCoordinateAsync(manager));
        Assert.Equal(HttpStatusCode.NoContent, (await manager.PostAsJsonAsync($"/api/inter-department-requests/{RequestId}/acknowledge", new { })).StatusCode);

        // So may the person it is assigned to.
        Assert.Equal(HttpStatusCode.NoContent, (await manager.PostAsJsonAsync($"/api/inter-department-requests/{RequestId}/assign-owner", new { ownerId = TestDatabase.Owner })).StatusCode);
        Assert.True(await CanCoordinateAsync(colleague));
        Assert.False(await CanCoordinateAsync(requester));
    }

    [PostgresFact]
    public async Task MutationLimitIsCountedPerUser_NotPerAddress()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var factory = new ApiFactory(db);
        using var busy = factory.CreateApiClient(TestDatabase.Employee, "employee");
        using var other = factory.CreateApiClient(TestDatabase.Manager, "manager");
        var path = $"/api/inter-department-requests/{Guid.NewGuid()}/acknowledge";

        // Both clients share one address. The window may roll over once, so allow for two of them.
        var limited = false;
        for (var i = 0; i < 242 && !limited; i++)
            limited = (await busy.PostAsJsonAsync(path, new { })).StatusCode == HttpStatusCode.TooManyRequests;

        Assert.True(limited);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PostAsJsonAsync(path, new { })).StatusCode);
    }
}