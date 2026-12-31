using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Xunit;

namespace EnterpriseTask.Api.Tests.Integration;

/// <summary>Files on inter-department requests. What a file may contain is covered by TaskAttachmentTests: the code is the same.</summary>
[Collection(PostgresCollection.Name)]
[Trait("Category", "Integration")]
public sealed class RequestAttachmentTests(PostgresFixture postgres)
{
    private static async Task<JsonElement> BodyAsync(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone();
    }

    private static async Task<HttpResponseMessage> UploadAsync(HttpClient client, string url, string name = "báo giá.txt")
    {
        using var form = new MultipartFormDataContent();
        using var content = new ByteArrayContent(Encoding.UTF8.GetBytes("Nội dung có dấu"));
        content.Headers.ContentType = new MediaTypeHeaderValue("text/plain");
        form.Add(content, "file", name);
        return await client.PostAsync(url, form);
    }

    [PostgresFact]
    public async Task BothDepartmentsShareFiles_OthersSeeNothing_AndOnlyTheUploaderRemovesOne()
    {
        await using var db = await RoleWalkthroughTests.PrepareAsync(postgres);
        await db.ExecuteAsync($"UPDATE profiles SET department_id=(SELECT id FROM departments WHERE code='ACC') WHERE id='{TestDatabase.Owner}'; UPDATE profiles SET department_id=(SELECT id FROM departments WHERE code='MKT') WHERE id='{RoleWalkthroughTests.Watcher}'; UPDATE departments SET manager_id='{TestDatabase.Manager}' WHERE code='ACC';");
        long it = await db.ScalarAsync<long>("SELECT id FROM departments WHERE code='IT'"), acc = await db.ScalarAsync<long>("SELECT id FROM departments WHERE code='ACC'"), mkt = await db.ScalarAsync<long>("SELECT id FROM departments WHERE code='MKT'");
        var storage = new TaskAttachmentTests.Storage();
        await using var factory = new ApiFactory(db, storage);
        using var sender = factory.CreateApiClient(TestDatabase.Employee, "employee", it);
        using var receiver = factory.CreateApiClient(TestDatabase.Owner, "employee", acc);
        using var outsider = factory.CreateApiClient(RoleWalkthroughTests.Watcher, "watcher", mkt);
        using var admin = factory.CreateApiClient(TestDatabase.Admin, "admin");

        var request = (await BodyAsync(await sender.PostAsJsonAsync("/api/inter-department-requests", new { type = "payment", title = "Thanh toán", description = "Ba hóa đơn", targetDepartmentId = acc, priority = "medium", dueDate = "2027-02-01" }))).GetProperty("id").GetGuid();
        var url = $"/api/inter-department-requests/{request}/attachments";
        Task<long> ToldAsync(Guid user) => db.ScalarAsync<long>($"SELECT count(*) FROM notifications WHERE user_id='{user}' AND title='Có tệp mới trên phiếu liên phòng'");

        var first = await BodyAsync(await UploadAsync(sender, url));
        var id = first.GetProperty("id").GetGuid();
        Assert.Equal(request, first.GetProperty("requestId").GetGuid());
        Assert.Equal(JsonValueKind.Null, first.GetProperty("taskId").ValueKind);
        Assert.Matches($"^requests/{request:N}/{id:N}/[0-9a-f]{{32}}$", Assert.Single(storage.Objects).Key);
        Assert.Equal(0L, await ToldAsync(TestDatabase.Manager)); // came with the new request

        // The other department reads it but cannot remove it; its own file is announced to the sender.
        var page = await BodyAsync(await receiver.GetAsync(url));
        Assert.True(page.GetProperty("canUpload").GetBoolean());
        Assert.False(page.GetProperty("items")[0].GetProperty("canDelete").GetBoolean());
        Assert.Equal("Nội dung có dấu", await (await receiver.GetAsync($"{url}/{id}/download")).Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Forbidden, (await receiver.DeleteAsync($"{url}/{id}")).StatusCode);
        await db.ExecuteAsync("UPDATE inter_department_requests SET created_at = now() - interval '1 hour'");
        Assert.Equal(HttpStatusCode.Created, (await UploadAsync(receiver, url, "phiếu chi.txt")).StatusCode);
        Assert.Equal((1L, 1L, 0L), (await ToldAsync(TestDatabase.Employee), await ToldAsync(TestDatabase.Manager), await ToldAsync(TestDatabase.Owner)));

        // Someone else learns nothing, and a request file is not reachable as a task file.
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync($"{url}/{id}/download")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await UploadAsync(outsider, url)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.DeleteAsync($"{url}/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/tasks/{RoleWalkthroughTests.ItTask}/attachments/{id}/download")).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await sender.DeleteAsync($"{url}/{id}")).StatusCode);
        Assert.Single(storage.Objects);
        Assert.Equal("inter_request.attachment_added,inter_request.attachment_added,inter_request.attachment_deleted", await db.ScalarAsync<string>("SELECT string_agg(action, ',' ORDER BY created_at) FROM audit_logs WHERE action LIKE 'inter_request.attachment%'"));
        Assert.Equal(0L, await db.ScalarAsync<long>("SELECT count(*) FROM audit_logs WHERE new_value::text LIKE '%báo giá%'"));

        // A finished request is a record: its files stay readable and stay as they are.
        await db.ExecuteAsync("UPDATE inter_department_requests SET status='closed'");
        page = await BodyAsync(await receiver.GetAsync(url));
        Assert.False(page.GetProperty("canUpload").GetBoolean());
        var kept = page.GetProperty("items")[0];
        Assert.False(kept.GetProperty("canDelete").GetBoolean());
        Assert.Equal(HttpStatusCode.OK, (await sender.GetAsync($"{url}/{kept.GetProperty("id").GetGuid()}/download")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await UploadAsync(sender, url)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await receiver.DeleteAsync($"{url}/{kept.GetProperty("id").GetGuid()}")).StatusCode);
    }

    [PostgresFact]
    public async Task ARequestClosedDuringTheUpload_KeepsNoFile()
    {
        await using var db = await RoleWalkthroughTests.PrepareAsync(postgres);
        var storage = new TaskAttachmentTests.Storage();
        await using var factory = new ApiFactory(db, storage);
        long it = await db.ScalarAsync<long>("SELECT id FROM departments WHERE code='IT'"), hr = await db.ScalarAsync<long>("SELECT id FROM departments WHERE code='HR'");
        using var sender = factory.CreateApiClient(TestDatabase.Employee, "employee", it);
        var request = (await BodyAsync(await sender.PostAsJsonAsync("/api/inter-department-requests", new { type = "legal", title = "Hợp đồng", description = "Rà soát", targetDepartmentId = hr, priority = "low", dueDate = "2027-02-01" }))).GetProperty("id").GetGuid();
        storage.AfterPut = () => db.ExecuteAsync("UPDATE inter_department_requests SET status='rejected'");
        Assert.Equal(HttpStatusCode.Conflict, (await UploadAsync(sender, $"/api/inter-department-requests/{request}/attachments")).StatusCode);
        Assert.Empty(storage.Objects);
        Assert.Equal(0L, await db.ScalarAsync<long>("SELECT count(*) FROM attachments"));
    }

    [PostgresFact]
    public async Task AuditDaysFollowTheClockOfTheReader()
    {
        await using var db = await RoleWalkthroughTests.PrepareAsync(postgres);
        // 00:30 on 11 December in Vietnam is still 10 December in UTC.
        // (The log stamps rows itself, so that trigger rests for this one.)
        await db.ExecuteAsync("ALTER TABLE audit_logs DISABLE TRIGGER trg_audit_logs_normalize; INSERT INTO audit_logs(action, entity_name, entity_id, created_at) VALUES ('user.locked', 'user', 'midnight', '2026-12-10T17:30:00Z'); ALTER TABLE audit_logs ENABLE TRIGGER trg_audit_logs_normalize;");
        await using var factory = new ApiFactory(db);
        using var admin = factory.CreateApiClient(TestDatabase.Admin, "admin");
        async Task<int> CountAsync(string day) => (await BodyAsync(await admin.GetAsync($"/api/audit-logs?entityId=midnight&from={Uri.EscapeDataString(day + "T00:00:00+07:00")}&to={Uri.EscapeDataString(day + "T23:59:59.999+07:00")}"))).GetProperty("totalItems").GetInt32();
        Assert.Equal((0, 1, 0), (await CountAsync("2026-12-10"), await CountAsync("2026-12-11"), await CountAsync("2026-12-12")));
    }
}
