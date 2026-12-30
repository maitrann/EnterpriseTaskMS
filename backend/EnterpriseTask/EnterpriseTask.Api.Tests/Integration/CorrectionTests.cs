using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using EnterpriseTask.Application.Notifications;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EnterpriseTask.Api.Tests.Integration;

/// <summary>Putting right what went wrong: comments, archived tasks and inter-department requests.</summary>
[Collection(PostgresCollection.Name)]
[Trait("Category", "Integration")]
public sealed class CorrectionTests(PostgresFixture postgres)
{
    private static async Task<JsonElement> ReadAsync(HttpClient client, string path) => JsonDocument.Parse(await client.GetStringAsync(path)).RootElement.Clone();
    private static async Task<string> IdAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("id").GetString()!;
    }

    [PostgresFact]
    public async Task AuthorsCorrectAndDeleteTheirComments_AndRepliesSurvive()
    {
        await using var db = await RoleWalkthroughTests.PrepareAsync(postgres);
        await using var factory = new ApiFactory(db);
        var it = await db.ScalarAsync<long>("SELECT id FROM departments WHERE code='IT'");
        using var employee = factory.CreateApiClient(TestDatabase.Employee, "employee", it);
        using var colleague = factory.CreateApiClient(TestDatabase.Owner, "employee", it);
        using var manager = factory.CreateApiClient(TestDatabase.Manager, "manager", it);
        using var admin = factory.CreateApiClient(TestDatabase.Admin, "admin");
        var url = $"/api/tasks/{RoleWalkthroughTests.ItTask}/comments";
        var id = await IdAsync(await employee.PostAsJsonAsync(url, new { content = "Số liệu sai", mentionedUserIds = new[] { TestDatabase.Owner } }));
        var reply = await IdAsync(await colleague.PostAsJsonAsync(url, new { content = "Đã xem", parentCommentId = id }));
        await db.ExecuteAsync("DELETE FROM notifications");

        // Nobody else changes the words; an administrator may only take a comment away.
        foreach (var client in new[] { colleague, manager, admin })
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync($"{url}/{id}", new { content = "Chen vào" })).StatusCode);
        foreach (var client in new[] { colleague, manager })
            Assert.Equal(HttpStatusCode.Forbidden, (await client.DeleteAsync($"{url}/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await employee.PutAsJsonAsync($"{url}/{id}", new { content = "   " })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await employee.PutAsJsonAsync($"/api/tasks/{RoleWalkthroughTests.AccountingTask}/comments/{id}", new { content = "Sai việc" })).StatusCode);

        // Only the newly named person hears about the correction.
        Assert.Equal(HttpStatusCode.NoContent, (await employee.PutAsJsonAsync($"{url}/{id}", new { content = "Số liệu đúng", mentionedUserIds = new[] { TestDatabase.Owner, TestDatabase.Manager } })).StatusCode);
        Assert.Equal(TestDatabase.Manager, await db.ScalarAsync<Guid>("SELECT user_id FROM notifications WHERE type='task_mention'"));
        JsonElement Find(JsonElement page, string comment) => page.GetProperty("items").EnumerateArray().Single(item => item.GetProperty("id").GetString() == comment);
        var shown = Find(await ReadAsync(employee, url), id);
        Assert.Equal(("Số liệu đúng", true, true), (shown.GetProperty("content").GetString(), shown.GetProperty("canEdit").GetBoolean(), shown.GetProperty("canDelete").GetBoolean()));
        Assert.NotEqual(JsonValueKind.Null, shown.GetProperty("editedAt").ValueKind);
        shown = Find(await ReadAsync(admin, url), id);
        Assert.Equal((false, true), (shown.GetProperty("canEdit").GetBoolean(), shown.GetProperty("canDelete").GetBoolean()));

        // The text is gone everywhere, also from the task itself; the reply keeps its place.
        Assert.Equal(HttpStatusCode.NoContent, (await employee.DeleteAsync($"{url}/{id}")).StatusCode);
        var page = await ReadAsync(colleague, url);
        Assert.Equal(2, page.GetProperty("total").GetInt32());
        shown = Find(page, id);
        Assert.Equal(("", true, false), (shown.GetProperty("content").GetString(), shown.GetProperty("isDeleted").GetBoolean(), shown.GetProperty("canDelete").GetBoolean()));
        Assert.Equal("Đã xem", Assert.Single((await ReadAsync(employee, $"/api/tasks/{RoleWalkthroughTests.ItTask}")).GetProperty("processingNotes").EnumerateArray()).GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await employee.PutAsJsonAsync($"{url}/{id}", new { content = "Hồi sinh" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await colleague.PostAsJsonAsync(url, new { content = "Trả lời", parentCommentId = id })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"{url}/{reply}")).StatusCode);
        Assert.Equal(0, (await ReadAsync(employee, url)).GetProperty("total").GetInt32());
        Assert.Equal(3L, await db.ScalarAsync<long>("SELECT count(*) FROM audit_logs WHERE action IN ('task.comment_edited','task.comment_deleted')"));
    }

    [PostgresFact]
    public async Task ArchivedTasksComeBack_UnlessWhatTheyBelongToIsGone()
    {
        await using var db = await RoleWalkthroughTests.PrepareAsync(postgres);
        await using var factory = new ApiFactory(db);
        using var admin = factory.CreateApiClient(TestDatabase.Admin, "admin");
        using var director = factory.CreateApiClient(RoleWalkthroughTests.Director, "director");
        var closed = Guid.Parse("a0000000-0000-0000-0000-000000000003");
        async Task<string> RestoreAsync(Guid id)
        {
            var response = await admin.PostAsJsonAsync($"/api/tasks/{id}/restore", new { });
            return response.StatusCode == HttpStatusCode.Conflict ? JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("type").GetString()! : response.StatusCode.ToString();
        }
        // The IT task is a part of the accounting one, and the closed one is on its own.
        await db.ExecuteAsync($"UPDATE tasks SET parent_task_id='{RoleWalkthroughTests.AccountingTask}' WHERE id='{RoleWalkthroughTests.ItTask}'");
        foreach (var id in new[] { RoleWalkthroughTests.ItTask, RoleWalkthroughTests.AccountingTask, closed })
            Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsJsonAsync($"/api/tasks/{id}/archive", new { })).StatusCode);

        Assert.Equal(HttpStatusCode.Forbidden, (await director.GetAsync("/api/tasks/archived")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await director.PostAsJsonAsync($"/api/tasks/{closed}/restore", new { })).StatusCode);
        Assert.Equal(3, (await ReadAsync(admin, "/api/tasks/archived")).GetProperty("total").GetInt32());
        var found = Assert.Single((await ReadAsync(admin, "/api/tasks/archived?search=" + Uri.EscapeDataString("KẾ TOÁN"))).GetProperty("items").EnumerateArray());
        Assert.Equal(("CV-2", "Nhân Viên Một", "Chị Quản Trị"), (found.GetProperty("code").GetString(), found.GetProperty("assigneeName").GetString(), found.GetProperty("archivedByName").GetString()));

        Assert.Equal("restore:ParentArchived", await RestoreAsync(RoleWalkthroughTests.ItTask));
        Assert.Equal("NoContent", await RestoreAsync(RoleWalkthroughTests.AccountingTask));
        Assert.Equal("NotFound", await RestoreAsync(RoleWalkthroughTests.AccountingTask));
        await db.ExecuteAsync("UPDATE projects SET status='completed'");
        Assert.Equal("restore:ProjectEnded", await RestoreAsync(RoleWalkthroughTests.ItTask));
        await db.ExecuteAsync("UPDATE projects SET status='active'; UPDATE departments SET is_active=false WHERE code='IT'");
        Assert.Equal("restore:DepartmentInactive", await RestoreAsync(RoleWalkthroughTests.ItTask));
        // Finished work may return to a department that has closed.
        Assert.Equal("NoContent", await RestoreAsync(closed));
        await db.ExecuteAsync("UPDATE departments SET is_active=true");
        Assert.Equal("NoContent", await RestoreAsync(RoleWalkthroughTests.ItTask));
        Assert.Equal("Việc phòng CNTT", (await ReadAsync(admin, $"/api/tasks/{RoleWalkthroughTests.ItTask}")).GetProperty("title").GetString());
        Assert.Equal(3L, await db.ScalarAsync<long>("SELECT count(*) FROM audit_logs WHERE action='task.restored'"));
    }

    [PostgresFact]
    public async Task RequestersCorrectANewRequest_AndWithdrawItUntilWorkStarts()
    {
        await using var db = await RoleWalkthroughTests.PrepareAsync(postgres);
        await db.ExecuteAsync($"UPDATE departments SET manager_id='{TestDatabase.Manager}' WHERE code='IT'");
        await using var factory = new ApiFactory(db);
        long it = await db.ScalarAsync<long>("SELECT id FROM departments WHERE code='IT'"), hr = await db.ScalarAsync<long>("SELECT id FROM departments WHERE code='HR'");
        using var requester = factory.CreateApiClient(RoleWalkthroughTests.Director, "director", hr);
        using var admin = factory.CreateApiClient(TestDatabase.Admin, "admin", hr);
        using var head = factory.CreateApiClient(TestDatabase.Manager, "manager", it);
        async Task<string> NewAsync() => "/api/inter-department-requests/" + await IdAsync(await requester.PostAsJsonAsync("/api/inter-department-requests",
            new { type = "it-support", title = "VPN", description = "Mô tả", targetDepartmentId = it, priority = "medium", dueDate = "2030-03-15" }));
        object Edit(string title = "VPN bị ngắt", string description = "Mô tả mới", string priority = "high") => new { title, description, priority, dueDate = "2030-03-20", formValues = new Dictionary<string, string> { ["Mô tả lỗi"] = "Mất mạng" } };

        var path = await NewAsync();
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.PutAsJsonAsync(path, Edit())).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await requester.PutAsJsonAsync(path, Edit(priority: "gấp"))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await requester.PutAsJsonAsync(path, Edit())).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await requester.PutAsJsonAsync(path, Edit(description: "Chỉ đổi mô tả"))).StatusCode);
        var shown = await ReadAsync(head, path);
        Assert.Equal(("VPN bị ngắt", "high", "Chỉ đổi mô tả", "20/03/2030"), (shown.GetProperty("title").GetString(), shown.GetProperty("priority").GetString(), shown.GetProperty("latestMessage").GetString(), shown.GetProperty("dueDate").GetString()));
        Assert.Equal(DateTime.Parse("2030-03-20T10:00:00"), await db.ScalarAsync<DateTime>("SELECT sla_due_at AT TIME ZONE 'UTC' FROM inter_department_requests"));
        Assert.Equal(2L, await db.ScalarAsync<long>("SELECT count(*) FROM audit_logs WHERE action='inter_request.updated'"));

        // Once received it can no longer be rewritten, but still withdrawn.
        Assert.Equal(HttpStatusCode.NoContent, (await head.PostAsJsonAsync(path + "/acknowledge", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await requester.PutAsJsonAsync(path, Edit())).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.PostAsJsonAsync(path + "/withdraw", new { })).StatusCode);
        await db.ExecuteAsync("DELETE FROM notifications");
        Assert.Equal(HttpStatusCode.NoContent, (await requester.PostAsJsonAsync(path + "/withdraw", new { })).StatusCode);
        Assert.Equal("Bên gửi đã rút phiếu liên phòng", await db.ScalarAsync<string>($"SELECT string_agg(title, ';') FROM notifications WHERE user_id='{TestDatabase.Manager}'"));
        Assert.Equal("cancelled", (await ReadAsync(head, path)).GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await requester.PostAsJsonAsync(path + "/withdraw", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await head.PostAsJsonAsync(path + "/assign-owner", new { ownerId = TestDatabase.Employee })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await head.PostAsJsonAsync(path + "/status", new { status = "processing" })).StatusCode);
        await using (var scope = factory.Services.CreateAsyncScope())
            Assert.Equal(0, await scope.ServiceProvider.GetRequiredService<IDeadlineReminderService>().SendForRequestsAsync(DateTimeOffset.Parse("2031-01-01T00:00:00Z"), default));

        // Someone is working on it: too late.
        path = await NewAsync();
        await head.PostAsJsonAsync(path + "/acknowledge", new { });
        Assert.Equal(HttpStatusCode.NoContent, (await head.PostAsJsonAsync(path + "/assign-owner", new { ownerId = TestDatabase.Employee })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await requester.PostAsJsonAsync(path + "/withdraw", new { })).StatusCode);
    }
}
