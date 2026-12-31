using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using EnterpriseTask.Application.Users;
using EnterpriseTask.Infrastructure.Auth;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace EnterpriseTask.Api.Tests.Integration;

/// <summary>Creating and changing accounts, with a stand-in for Supabase Auth.</summary>
[Collection(PostgresCollection.Name)]
[Trait("Category", "Integration")]
public sealed class UserAccountTests(PostgresFixture postgres)
{
    private sealed class FakeIdentity(TestDatabase db) : IIdentityProvider
    {
        public readonly Dictionary<Guid, string> Passwords = [];
        public IdentityOutcome Next = IdentityOutcome.Done;
        public string? AfterCreate;

        public async Task<Guid?> VerifyPasswordAsync(string email, string password, CancellationToken cancellationToken)
        {
            var id = await db.ScalarAsync<Guid>($"SELECT coalesce((SELECT id FROM profiles WHERE email='{email}'), '{Guid.Empty}')");
            return Passwords.TryGetValue(id, out var known) && known == password ? id : null;
        }
        public async Task<(IdentityOutcome Outcome, Guid Id)> CreateAsync(string email, string password, string fullName, CancellationToken cancellationToken)
        {
            if (Next != IdentityOutcome.Done) return (Next, Guid.Empty);
            var id = Guid.NewGuid();
            // As in production, the new row makes a profile through on_auth_user_created.
            await db.ExecuteAsync($"INSERT INTO auth.users(id,email) VALUES ('{id}','{email}');{AfterCreate}");
            Passwords[id] = password;
            return (IdentityOutcome.Done, id);
        }
        public Task<IdentityOutcome> SetPasswordAsync(Guid userId, string password, CancellationToken cancellationToken)
        {
            if (Next == IdentityOutcome.Done) Passwords[userId] = password;
            return Task.FromResult(Next);
        }
        public Task DeleteAsync(Guid userId, CancellationToken cancellationToken) { Passwords.Remove(userId); return db.ExecuteAsync($"DELETE FROM auth.users WHERE id='{userId}'"); }
    }

    private static async Task RefusedAsync(string reason, HttpResponseMessage response, HttpStatusCode status = HttpStatusCode.Conflict)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.Equal((status, "account:" + reason), (response.StatusCode, JsonDocument.Parse(body).RootElement.GetProperty("type").GetString()));
    }

    private static async Task<(string Access, string Refresh)> SignInAsync(HttpClient client, string email, string password)
    {
        var response = await client.PostAsJsonAsync("/api/auth/login", new { email, password });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        return (body.GetProperty("accessToken").GetString()!, body.GetProperty("refreshToken").GetString()!);
    }

    [PostgresFact]
    public async Task AdministratorCreatesAnAccount_ThatCanSignInAndChangeItsPassword()
    {
        await using var db = await RoleWalkthroughTests.PrepareAsync(postgres);
        var identity = new FakeIdentity(db);
        await using var factory = new ApiFactory(db, identity: identity);
        long it = await db.ScalarAsync<long>("SELECT id FROM departments WHERE code='IT'"), role = await db.ScalarAsync<long>("SELECT id FROM roles WHERE code='employee'");
        using var admin = factory.CreateApiClient(TestDatabase.Admin, "admin");
        object New(string email = "Moi@Test.invalid", string? code = "NV-100", string password = "matkhau-dau") => new { email, fullName = "Người Mới", employeeCode = code, jobTitle = "Kỹ sư", departmentId = it, roleId = role, password };

        using (var manager = factory.CreateApiClient(TestDatabase.Manager, "manager", it))
            Assert.Equal(HttpStatusCode.Forbidden, (await manager.PostAsJsonAsync("/api/users", New())).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/users", New(password: "ngan"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/users", New("khong-phai-email"))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await admin.PostAsJsonAsync("/api/users", New())).StatusCode);
        var id = await db.ScalarAsync<Guid>("SELECT id FROM profiles WHERE email='moi@test.invalid' AND full_name='Người Mới' AND job_title='Kỹ sư'");
        await RefusedAsync("EmailTaken", await admin.PostAsJsonAsync("/api/users", New(code: null)));
        await RefusedAsync("EmployeeCodeTaken", await admin.PostAsJsonAsync("/api/users", New("khac@test.invalid", "nv-100")));

        using var person = factory.CreateApiClient();
        var here = await SignInAsync(person, "moi@test.invalid", "matkhau-dau");
        var elsewhere = await SignInAsync(person, "moi@test.invalid", "matkhau-dau");
        person.DefaultRequestHeaders.Authorization = new("Bearer", here.Access);
        // The temporary password opens nothing but the way to replace it.
        async Task<bool> MustChangeAsync() => JsonDocument.Parse(await person.GetStringAsync("/api/auth/me")).RootElement.GetProperty("mustChangePassword").GetBoolean();
        Assert.True(await MustChangeAsync());
        foreach (var path in new[] { "/api/tasks", "/api/projects", "/api/notifications", "/api/inter-department-requests" })
            await RefusedAsync("MustChangePassword", await person.GetAsync(path), HttpStatusCode.Forbidden);
        Task<HttpResponseMessage> ChangeAsync(string current, string next) => person.PostAsJsonAsync("/api/auth/password", new { currentPassword = current, newPassword = next, refreshToken = here.Refresh });
        await RefusedAsync("WrongPassword", await ChangeAsync("sai-mat-khau", "matkhau-moi"));
        await RefusedAsync("SamePassword", await ChangeAsync("matkhau-dau", "matkhau-dau"));
        identity.Next = IdentityOutcome.Unavailable;
        await RefusedAsync("Unavailable", await ChangeAsync("matkhau-dau", "matkhau-moi"), HttpStatusCode.ServiceUnavailable);
        Assert.Equal(2L, await db.ScalarAsync<long>($"SELECT count(*) FROM auth_refresh_sessions WHERE user_id='{id}' AND revoked_at IS NULL"));
        identity.Next = IdentityOutcome.Done;
        Assert.Equal(HttpStatusCode.NoContent, (await ChangeAsync("matkhau-dau", "matkhau-moi")).StatusCode);

        Assert.False(await MustChangeAsync());
        Assert.Equal(HttpStatusCode.OK, (await person.GetAsync("/api/tasks")).StatusCode);

        // This session goes on; the other one, and the old password, no longer work.
        Assert.Equal(HttpStatusCode.OK, (await person.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = here.Refresh })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await person.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = elsewhere.Refresh })).StatusCode);
        Assert.Equal("matkhau-moi", identity.Passwords[id]);
        Assert.Equal(0L, await db.ScalarAsync<long>("SELECT count(*) FROM audit_logs WHERE coalesce(old_value::text,'')||coalesce(new_value::text,'') LIKE '%matkhau%'"));
        Assert.Equal("user.created,user.password_changed", await db.ScalarAsync<string>($"SELECT string_agg(action, ',' ORDER BY created_at) FROM audit_logs WHERE entity_id='{id}' AND action <> 'user.role_assigned'"));
    }

    [PostgresFact]
    public async Task AnAccountThatCannotBeCompletedIsTakenBack()
    {
        await using var db = await RoleWalkthroughTests.PrepareAsync(postgres);
        // Someone else takes the employee code between the check and the save.
        var identity = new FakeIdentity(db) { AfterCreate = $"UPDATE profiles SET employee_code='NV-7' WHERE id='{TestDatabase.Owner}'" };
        await using var factory = new ApiFactory(db, identity: identity);
        using var admin = factory.CreateApiClient(TestDatabase.Admin, "admin");
        var role = await db.ScalarAsync<long>("SELECT id FROM roles WHERE code='employee'");
        object New(string? code) => new { email = "moi@test.invalid", fullName = "Người Mới", employeeCode = code, roleId = role, password = "matkhau-dau" };
        await RefusedAsync("EmployeeCodeTaken", await admin.PostAsJsonAsync("/api/users", New("NV-7")));
        Assert.Empty(identity.Passwords);
        Assert.Equal(0L, await db.ScalarAsync<long>("SELECT count(*) FROM profiles WHERE email='moi@test.invalid'"));
        identity.Next = IdentityOutcome.PasswordRefused;
        await RefusedAsync("PasswordRefused", await admin.PostAsJsonAsync("/api/users", New(null)));
    }

    [PostgresFact]
    public async Task ProfileChangesAndPasswordResets_EndTheSessionsTheyMust()
    {
        await using var db = await RoleWalkthroughTests.PrepareAsync(postgres);
        var identity = new FakeIdentity(db);
        await using var factory = new ApiFactory(db, identity: identity);
        long it = await db.ScalarAsync<long>("SELECT id FROM departments WHERE code='IT'"), hr = await db.ScalarAsync<long>("SELECT id FROM departments WHERE code='HR'");
        await db.ExecuteAsync($"UPDATE departments SET manager_id='{TestDatabase.Manager}' WHERE code='IT'");
        using var admin = factory.CreateApiClient(TestDatabase.Admin, "admin");
        Task SessionAsync() => db.ExecuteAsync($"INSERT INTO auth_refresh_sessions(user_id,token_hash,family_id,expires_at) VALUES ('{TestDatabase.Employee}','{Guid.NewGuid():N}',gen_random_uuid(),now()+interval '1 day')");
        Task<long> OpenAsync() => db.ScalarAsync<long>($"SELECT count(*) FROM auth_refresh_sessions WHERE user_id='{TestDatabase.Employee}' AND revoked_at IS NULL");
        object Profile(long department, string name = "Tên Mới") => new { fullName = name, employeeCode = "NV-1", jobTitle = "", departmentId = department };

        await SessionAsync();
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PutAsJsonAsync($"/api/users/{TestDatabase.Employee}", Profile(it))).StatusCode);
        Assert.Equal(1L, await OpenAsync());
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PutAsJsonAsync($"/api/users/{TestDatabase.Employee}", Profile(hr))).StatusCode);
        Assert.Equal(0L, await OpenAsync());
        await RefusedAsync("HeadsDepartment", await admin.PutAsJsonAsync($"/api/users/{TestDatabase.Manager}", new { fullName = "Anh Trưởng Phòng", departmentId = hr }));
        await RefusedAsync("EmployeeCodeTaken", await admin.PutAsJsonAsync($"/api/users/{TestDatabase.Owner}", Profile(it)));
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PutAsJsonAsync($"/api/users/{Guid.NewGuid()}", Profile(it))).StatusCode);

        await SessionAsync();
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsJsonAsync($"/api/users/{TestDatabase.Employee}/password", new { newPassword = "tam-thoi-123" })).StatusCode);
        Assert.Equal((0L, "tam-thoi-123"), (await OpenAsync(), identity.Passwords[TestDatabase.Employee]));
        using (var reset = factory.CreateApiClient(TestDatabase.Employee, "employee", hr))
            await RefusedAsync("MustChangePassword", await reset.GetAsync("/api/tasks"), HttpStatusCode.Forbidden);
        await db.ExecuteAsync("UPDATE profiles SET must_change_password = FALSE");
        await RefusedAsync("OwnAccount", await admin.PostAsJsonAsync($"/api/users/{TestDatabase.Admin}/password", new { newPassword = "tam-thoi-123" }));
        using var employee = factory.CreateApiClient(TestDatabase.Employee, "employee", hr);
        Assert.Equal(HttpStatusCode.Forbidden, (await employee.PostAsJsonAsync($"/api/users/{TestDatabase.Owner}/password", new { newPassword = "tam-thoi-123" })).StatusCode);
    }

    private sealed class Handler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public HttpRequestMessage? Request; public string Sent = "";
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Request = request; Sent = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
            return new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }

    [Fact]
    public async Task SupabaseAnswersAreRead_AndTheAdministratorKeyIsUsedOnlyWhereNeeded()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            { ["Supabase:Url"] = "https://auth.test/", ["Supabase:AnonKey"] = "anon", ["Supabase:ServiceRoleKey"] = "sb_secret_x" }).Build();
        var id = Guid.NewGuid();
        var handler = new Handler(HttpStatusCode.OK, $$"""{"id":"{{id}}"}""");
        Assert.Equal((IdentityOutcome.Done, id), await new SupabaseIdentityProvider(new(handler), configuration).CreateAsync("a@b.vn", "matkhau-dau", "An", default));
        Assert.Equal(("https://auth.test/auth/v1/admin/users", "sb_secret_x", null), (handler.Request!.RequestUri!.ToString(), handler.Request.Headers.GetValues("apikey").Single(), handler.Request.Headers.Authorization));
        Assert.Contains("\"email_confirm\":true", handler.Sent);

        handler = new(HttpStatusCode.OK, $$"""{"user": {"id":"{{id}}"} }""");
        Assert.Equal(id, await new SupabaseIdentityProvider(new(handler), configuration).VerifyPasswordAsync("a@b.vn", "matkhau-dau", default));
        Assert.Equal("anon", handler.Request!.Headers.GetValues("apikey").Single());

        foreach (var (status, body, expected) in new[]
        {
            (HttpStatusCode.UnprocessableEntity, """{"error_code":"email_exists"}""", IdentityOutcome.EmailTaken), (HttpStatusCode.UnprocessableEntity, """{"error_code":"weak_password"}""", IdentityOutcome.PasswordRefused),
            (HttpStatusCode.Unauthorized, "{}", IdentityOutcome.Unavailable), (HttpStatusCode.InternalServerError, "", IdentityOutcome.Unavailable)
        })
            Assert.Equal(expected, (await new SupabaseIdentityProvider(new(new Handler(status, body)), configuration).CreateAsync("a@b.vn", "matkhau-dau", "An", default)).Outcome);
        Assert.Equal(IdentityOutcome.Unavailable, await new SupabaseIdentityProvider(new(handler), new ConfigurationBuilder().Build()).SetPasswordAsync(id, "matkhau-dau", default));
    }
}
