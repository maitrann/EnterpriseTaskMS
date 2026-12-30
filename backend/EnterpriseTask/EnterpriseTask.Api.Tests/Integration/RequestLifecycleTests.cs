using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace EnterpriseTask.Api.Tests.Integration;

/// <summary>An inter-department request from start to end, and an extension request: what is allowed, and who hears about it.</summary>
[Collection(PostgresCollection.Name)]
[Trait("Category", "Integration")]
public sealed class RequestLifecycleTests(PostgresFixture postgres)
{
    /// <summary>Who was told what since the last call, as "person: title".</summary>
    private static Task<string> SentAsync(TestDatabase db) => db.ScalarAsync<string>("""
        WITH fresh AS (UPDATE notifications SET is_read = true WHERE NOT is_read RETURNING user_id, title)
        SELECT coalesce(string_agg(split_part(p.email, '@', 1) || ': ' || title, '; ' ORDER BY p.email), '') FROM fresh JOIN profiles p ON p.id = user_id;
        """);

    private static async Task<(TestDatabase Db, ApiFactory Factory, long It, long Hr)> PrepareAsync(PostgresFixture postgres)
    {
        var db = await RoleWalkthroughTests.PrepareAsync(postgres);
        await db.ExecuteAsync($"UPDATE departments SET manager_id='{TestDatabase.Manager}' WHERE code='IT'; DELETE FROM notifications;");
        return (db, new ApiFactory(db), await db.ScalarAsync<long>("SELECT id FROM departments WHERE code='IT'"), await db.ScalarAsync<long>("SELECT id FROM departments WHERE code='HR'"));
    }

    private static object NewRequest(long target) => new { type = "it-support", title = "VPN bị ngắt", description = "Mô tả", targetDepartmentId = target, priority = "medium", dueDate = "2030-03-15" };

    [PostgresFact]
    public async Task RequestGoesFromNewToClosed_AndEachSideHearsTheOther()
    {
        var (db, factory, it, hr) = await PrepareAsync(postgres);
        await using var database = db; await using var api = factory;
        await db.ExecuteAsync($"DELETE FROM user_roles WHERE user_id='{RoleWalkthroughTests.Watcher}'; INSERT INTO user_roles SELECT '{RoleWalkthroughTests.Watcher}', id FROM roles WHERE code='employee'; UPDATE profiles SET department_id={hr} WHERE id='{RoleWalkthroughTests.Watcher}';");
        using var requester = factory.CreateApiClient(RoleWalkthroughTests.Watcher, "employee", hr);
        using var head = factory.CreateApiClient(TestDatabase.Manager, "manager", it);
        using var handler = factory.CreateApiClient(TestDatabase.Employee, "employee", it);
        using var stranger = factory.CreateApiClient(TestDatabase.Owner, "employee", await db.ScalarAsync<long>("SELECT id FROM departments WHERE code='ACC'"));

        var created = await requester.PostAsJsonAsync("/api/inter-department-requests", NewRequest(it));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var path = "/api/inter-department-requests/" + JsonDocument.Parse(await created.Content.ReadAsStringAsync()).RootElement.GetProperty("id").GetGuid();
        Assert.Equal("manager: Phòng của bạn có yêu cầu liên phòng mới", await SentAsync(db));
        async Task<HttpStatusCode> PostAsync(HttpClient client, string action, object? body = null) => (await client.PostAsJsonAsync($"{path}/{action}", body ?? new { })).StatusCode;
        Task<HttpStatusCode> StatusAsync(HttpClient client, string status) => PostAsync(client, "status", new { status });

        // Before anyone handles it, the head of the receiving department gets the messages.
        Assert.Equal(HttpStatusCode.OK, await PostAsync(requester, "messages", new { body = "Gấp giúp em" }));
        Assert.Equal("manager: Có trao đổi mới trên phiếu liên phòng", await SentAsync(db));
        Assert.Equal(HttpStatusCode.Forbidden, await PostAsync(stranger, "messages", new { body = "?" }));

        // Steps cannot be skipped, and the requester cannot process.
        Assert.Equal(HttpStatusCode.Conflict, await StatusAsync(head, "done"));
        Assert.Equal(HttpStatusCode.Conflict, await StatusAsync(head, "closed"));
        Assert.Equal(HttpStatusCode.Conflict, await StatusAsync(head, "không-có"));
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(requester, "received"));
        Assert.Equal(HttpStatusCode.Conflict, await PostAsync(head, "assign-owner", new { ownerId = TestDatabase.Employee }));
        Assert.Equal(HttpStatusCode.NoContent, await PostAsync(head, "acknowledge"));
        Assert.Equal(HttpStatusCode.Conflict, await PostAsync(head, "acknowledge"));
        Assert.Equal(HttpStatusCode.Forbidden, await PostAsync(head, "assign-owner", new { ownerId = TestDatabase.Admin }));
        Assert.Equal(HttpStatusCode.NoContent, await PostAsync(head, "assign-owner", new { ownerId = TestDatabase.Employee }));
        await SentAsync(db);

        Assert.Equal(HttpStatusCode.OK, await PostAsync(handler, "messages", new { body = "Em đang kiểm tra" }));
        Assert.Equal("watcher: Có trao đổi mới trên phiếu liên phòng", await SentAsync(db));
        Assert.Equal(HttpStatusCode.NoContent, await StatusAsync(handler, "waiting-requester"));
        Assert.Equal(HttpStatusCode.Conflict, await StatusAsync(handler, "done"));
        Assert.Equal(HttpStatusCode.NoContent, await StatusAsync(handler, "processing"));
        Assert.Equal(HttpStatusCode.Conflict, await PostAsync(requester, "close"));
        Assert.Equal(HttpStatusCode.NoContent, await StatusAsync(handler, "done"));
        Assert.Equal(HttpStatusCode.Forbidden, await PostAsync(stranger, "close"));
        Assert.Equal(HttpStatusCode.NoContent, await PostAsync(requester, "close"));
        Assert.Equal(HttpStatusCode.Conflict, await PostAsync(requester, "close"));
        Assert.Equal(HttpStatusCode.Conflict, await StatusAsync(head, "processing"));

        var final = JsonDocument.Parse(await requester.GetStringAsync(path)).RootElement;
        Assert.Equal("closed", final.GetProperty("status").GetString());
        Assert.Equal(["requester", "processor"], final.GetProperty("messages").EnumerateArray().Select(message => message.GetProperty("authorRole").GetString()));
    }

    [PostgresFact]
    public async Task RequestsOfTheSameSecondGetDifferentCodes_AndOnlyOneOfTwoChangesWins()
    {
        var (db, factory, it, hr) = await PrepareAsync(postgres);
        await using var database = db; await using var api = factory;
        using var director = factory.CreateApiClient(RoleWalkthroughTests.Director, "director", hr);
        var created = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => director.PostAsJsonAsync("/api/inter-department-requests", NewRequest(it))));
        Assert.All(created, response => Assert.Equal(HttpStatusCode.Created, response.StatusCode));

        await db.ExecuteAsync("UPDATE inter_department_requests SET status='processing'");
        var id = await db.ScalarAsync<Guid>("SELECT id FROM inter_department_requests LIMIT 1");
        var changes = await Task.WhenAll(new[] { "done", "rejected" }.Select(status => director.PostAsJsonAsync($"/api/inter-department-requests/{id}/status", new { status })));
        Assert.Equal([HttpStatusCode.NoContent, HttpStatusCode.Conflict], changes.Select(response => response.StatusCode).Order());
    }

    [PostgresFact]
    public async Task ExtensionRequest_ReachesWhoeverDecides_ThenThePersonWhoAsked()
    {
        var (db, factory, it, hr) = await PrepareAsync(postgres);
        await using var database = db; await using var api = factory;
        // Given by the director, so both the director and the head of IT may decide.
        await db.ExecuteAsync($"UPDATE tasks SET created_by='{RoleWalkthroughTests.Director}', reporter_id='{RoleWalkthroughTests.Director}' WHERE id='{RoleWalkthroughTests.ItTask}'");
        using var employee = factory.CreateApiClient(TestDatabase.Employee, "employee", it);
        using var head = factory.CreateApiClient(TestDatabase.Manager, "manager", it);
        var path = $"/api/tasks/{RoleWalkthroughTests.ItTask}/extension-requests";
        async Task AskAsync() => Assert.True((await employee.PostAsJsonAsync(path, new { requestedDueDate = "2030-05-01", reason = "Chờ thiết bị" })).IsSuccessStatusCode);
        async Task ReviewAsync(bool approved)
        {
            var id = await db.ScalarAsync<Guid>("SELECT id FROM task_extension_requests WHERE status='pending'");
            Assert.Equal(HttpStatusCode.NoContent, (await head.PostAsJsonAsync($"{path}/{id}/review", new { approved })).StatusCode);
        }

        await AskAsync();
        Assert.Equal("director: Có yêu cầu gia hạn chờ bạn duyệt; manager: Có yêu cầu gia hạn chờ bạn duyệt", await SentAsync(db));
        await ReviewAsync(false);
        Assert.Equal("employee: Yêu cầu gia hạn của bạn bị từ chối", await SentAsync(db));
        await AskAsync(); await SentAsync(db);
        await ReviewAsync(true);
        Assert.Equal("employee: Yêu cầu gia hạn của bạn đã được duyệt", await SentAsync(db));
        var note = JsonDocument.Parse(await employee.GetStringAsync("/api/notifications")).RootElement.GetProperty("items")[0];
        Assert.Equal(RoleWalkthroughTests.ItTask, note.GetProperty("taskId").GetGuid());

        // A head who cannot assign work does not decide, and is not asked.
        await db.ExecuteAsync("DELETE FROM role_permissions WHERE role_id=(SELECT id FROM roles WHERE code='manager') AND permission_id=(SELECT id FROM permissions WHERE code='task.assign')");
        await AskAsync();
        Assert.Equal("director: Có yêu cầu gia hạn chờ bạn duyệt", await SentAsync(db));
    }
}
