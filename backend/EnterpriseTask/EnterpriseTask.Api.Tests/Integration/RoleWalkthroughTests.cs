using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Playwright;
using Xunit;

namespace EnterpriseTask.Api.Tests.Integration;

/// <summary>
/// Every role with the permissions of the production seed, not hand-picked test permissions:
/// what the screens offer must be what the server accepts.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class RoleWalkthroughTests(PostgresFixture postgres)
{
    internal static readonly Guid Director = Guid.Parse("55555555-5555-5555-5555-555555555555");
    internal static readonly Guid Watcher = Guid.Parse("66666666-6666-6666-6666-666666666666");
    internal static readonly Guid ItTask = Guid.Parse("a0000000-0000-0000-0000-000000000001");
    internal static readonly Guid AccountingTask = Guid.Parse("a0000000-0000-0000-0000-000000000002");
    private static readonly Guid ClosedTask = Guid.Parse("a0000000-0000-0000-0000-000000000003");
    private static readonly Guid CompletedTask = Guid.Parse("a0000000-0000-0000-0000-000000000004");

    private Task<TestDatabase> PrepareAsync() => PrepareAsync(postgres);

    internal static async Task<TestDatabase> PrepareAsync(PostgresFixture postgres)
    {
        var db = await postgres.CreateDatabaseAsync();
        var initial = TestDatabase.ReadMigration("0001_initial_schema.sql");
        await db.ExecuteAsync("DELETE FROM role_permissions; DELETE FROM permissions;");
        await db.ExecuteAsync(initial[initial.IndexOf("-- ---------- 16. Seed data", StringComparison.Ordinal)..]);
        await db.ExecuteAsync("""
            INSERT INTO permissions(code,name,module) VALUES ('task.archive','Lưu trữ công việc','Task');
            INSERT INTO role_permissions(role_id,permission_id) SELECT r.id,p.id FROM roles r CROSS JOIN permissions p WHERE r.code='admin' AND p.code='task.archive';
            """);
        await db.ExecuteAsync(TestDatabase.ReadMigration("0008_secure_task_attachments.sql") + TestDatabase.ReadMigration("0019_request_attachments.sql"));
        await db.ExecuteAsync($$"""
            INSERT INTO auth.users(id) VALUES ('{{Director}}'),('{{Watcher}}');
            INSERT INTO profiles(id) VALUES ('{{Director}}'),('{{Watcher}}') ON CONFLICT DO NOTHING;
            DELETE FROM user_roles;
            UPDATE profiles p SET email=v.email, full_name=v.name, department_id=(SELECT id FROM departments WHERE code=v.dept LIMIT 1)
            FROM (VALUES ('{{TestDatabase.Admin}}'::uuid,'admin@test.invalid','Chị Quản Trị','HR'), ('{{Director}}','director@test.invalid','Chị Giám Đốc','HR'),
              ('{{TestDatabase.Manager}}','manager@test.invalid','Anh Trưởng Phòng','IT'), ('{{TestDatabase.Employee}}','employee@test.invalid','Nhân Viên Một','IT'),
              ('{{TestDatabase.Owner}}','colleague@test.invalid','Nhân Viên Hai','IT'), ('{{Watcher}}','watcher@test.invalid','Người Theo Dõi','IT')) v(id,email,name,dept)
            WHERE p.id=v.id;
            INSERT INTO user_roles(user_id,role_id) SELECT p.id,r.id FROM profiles p JOIN roles r ON r.code=CASE split_part(p.email,'@',1) WHEN 'colleague' THEN 'employee' ELSE split_part(p.email,'@',1) END;
            INSERT INTO user_department_scopes(user_id,department_id) SELECT '{{TestDatabase.Manager}}',id FROM departments WHERE code='ACC';
            DELETE FROM tasks;
            INSERT INTO projects(code,name,department_id,owner_id,created_by) SELECT 'P-HR','Dự án Nhân sự',id,'{{Director}}','{{Director}}' FROM departments WHERE code='HR';
            INSERT INTO tasks(id,code,title,task_type,project_id,department_id,status_id,priority_id,created_by,reporter_id,due_date,closed_at)
            SELECT v.id,v.code,v.title,'support',(SELECT id FROM projects WHERE v.code='CV-1'),(SELECT id FROM departments WHERE code=v.dept),v.status,2,v.by,v.by,current_date+5,CASE WHEN v.status=6 THEN now() END
            FROM (VALUES ('{{ItTask}}'::uuid,'CV-1','Việc phòng CNTT','IT',3,'{{TestDatabase.Manager}}'::uuid), ('{{AccountingTask}}','CV-2','Việc phòng Kế toán','ACC',2,'{{Director}}'),
              ('{{ClosedTask}}','CV-3','Việc đã đóng','IT',6,'{{TestDatabase.Manager}}'), ('{{CompletedTask}}','CV-4','Việc đã xong','IT',5,'{{TestDatabase.Manager}}')) v(id,code,title,dept,status,by);
            INSERT INTO task_assignments(task_id,user_id,assignment_type) SELECT id,'{{TestDatabase.Employee}}','assignee' FROM tasks;
            INSERT INTO task_assignments(task_id,user_id,assignment_type) SELECT id,'{{TestDatabase.Owner}}','co_assignee' FROM tasks WHERE id<>'{{AccountingTask}}';
            INSERT INTO task_assignments(task_id,user_id,assignment_type) SELECT id,'{{Watcher}}','watcher' FROM tasks;
            INSERT INTO subtasks(task_id,title,assignee_id) VALUES ('{{ItTask}}','Kiểm tra máy chủ','{{TestDatabase.Owner}}');
            """);
        return db;
    }

    [PostgresFact]
    [Trait("Category", "Integration")]
    public async Task ReportedPermissionsMatchWhatTheCommandsAllow()
    {
        await using var db = await PrepareAsync();
        await using var factory = new ApiFactory(db);
        async Task<JsonElement> GetAsync(HttpClient client, string path) => JsonDocument.Parse(await client.GetStringAsync(path)).RootElement.Clone();
        static bool Flag(JsonElement body, string name) => body.GetProperty(name).GetBoolean();
        string[] roles = ["admin", "director", "manager", "employee", "watcher"];
        var due = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(20);

        foreach (var (user, role, create, assign, close, reopen, update, editIt, editAccounting, review) in new[]
        {
            (TestDatabase.Admin, "admin", true, true, true, true, true, true, true, true),
            (Director, "director", true, true, true, false, true, true, true, true),
            (TestDatabase.Manager, "manager", true, true, true, false, true, true, true, true),
            (TestDatabase.Employee, "employee", true, false, false, false, true, true, true, false),
            (Watcher, "watcher", false, false, false, false, false, false, false, false)
        })
        {
            using var client = factory.CreateApiClient(user, role);
            var permissions = (await GetAsync(client, "/api/tasks/form-options")).GetProperty("permissions");
            Assert.Equal((role, create, assign, close, reopen), (role, Flag(permissions, "canCreate"), Flag(permissions, "canAssign"), Flag(permissions, "canClose"), Flag(permissions, "canReopen")));
            var it = await GetAsync(client, $"/api/tasks/{ItTask}");
            Assert.Equal((role, update, editIt, review), (role, Flag(it, "canUpdate"), Flag(it, "canEdit"), Flag(it, "canChangeDeadline")));
            Assert.Equal((role, editAccounting), (role, Flag(await GetAsync(client, $"/api/tasks/{AccountingTask}"), "canEdit")));
            Assert.Contains("Nhân Viên Một", it.GetProperty("people").EnumerateArray().Select(person => person.GetProperty("label").GetString()));

            // The same answers from the commands themselves.
            var created = await client.PostAsJsonAsync("/api/tasks", new { title = "Việc của " + role, assigneeId = user, dueDate = due.AddDays(-1) });
            Assert.Equal((role, create ? HttpStatusCode.Created : HttpStatusCode.Forbidden), (role, created.StatusCode));
            Guid? own = create ? JsonDocument.Parse(await created.Content.ReadAsStringAsync()).RootElement.GetProperty("id").GetGuid() : null;
            // Codes continue from CV-4 of the test data.
            if (create) Assert.Equal($"CV-{5 + Array.IndexOf(roles, role):000000}", (await GetAsync(client, $"/api/tasks/{own}")).GetProperty("code").GetString());
            await db.ExecuteAsync($"SELECT set_config('request.jwt.claim.sub','{TestDatabase.Admin}',false); UPDATE tasks SET status_id=6, closed_at=now() WHERE id='{ClosedTask}';");
            Assert.Equal((role, reopen ? HttpStatusCode.NoContent : role == "watcher" ? HttpStatusCode.Forbidden : HttpStatusCode.Conflict),
                (role, (await client.PostAsJsonAsync($"/api/tasks/{ClosedTask}/status", new { statusId = 3 })).StatusCode));

            const string peopleEvents = "SELECT count(*) FROM audit_logs WHERE action LIKE 'task.assignment%'";
            var before = await db.ScalarAsync<long>(peopleEvents);
            async Task<HttpStatusCode> SaveAsync(Guid task, DateOnly? newDeadline)
            {
                var body = await GetAsync(client, $"/api/tasks/{task}");
                return (await client.PutAsJsonAsync($"/api/tasks/{task}", new
                {
                    title = body.GetProperty("title"), taskType = "support", projectId = body.GetProperty("projectId"), departmentId = body.GetProperty("departmentId"),
                    statusId = body.GetProperty("statusId"), priorityId = 2, progress = 0, dueDate = newDeadline?.ToString("yyyy-MM-dd") ?? body.GetProperty("dueDate").GetString(),
                    assigneeId = body.GetProperty("assigneeId"), collaboratorIds = body.GetProperty("collaboratorIds"), watcherIds = body.GetProperty("watcherIds"),
                    tags = Array.Empty<string>(), expectedRevision = body.GetProperty("revision")
                })).StatusCode;
            }
            Assert.Equal((role, editIt ? HttpStatusCode.NoContent : HttpStatusCode.Forbidden), (role, await SaveAsync(ItTask, null)));
            Assert.Equal((role, editAccounting ? HttpStatusCode.NoContent : HttpStatusCode.Forbidden), (role, await SaveAsync(AccountingTask, null)));
            // Only whoever gave the work, or may assign it, moves the deadline: for an employee that is a task of their own.
            Assert.Equal((role, review ? HttpStatusCode.NoContent : HttpStatusCode.Forbidden), (role, await SaveAsync(ItTask, due.AddDays(-Array.IndexOf(roles, role)))));
            if (create) Assert.Equal((role, HttpStatusCode.NoContent), (role, await SaveAsync(own!.Value, due)));
            // Nobody was added or removed, so the audit log must not say so.
            Assert.Equal(before, await db.ScalarAsync<long>(peopleEvents));

            // Asking for more time and granting it are two different rights.
            await db.ExecuteAsync("DELETE FROM task_extension_requests;");
            Assert.Equal((role, update ? HttpStatusCode.OK : HttpStatusCode.Forbidden),
                (role, (await client.PostAsJsonAsync($"/api/tasks/{ItTask}/extension-requests", new { requestedDueDate = due, reason = "Chờ thiết bị" })).StatusCode));
            await db.ExecuteAsync($"INSERT INTO task_extension_requests(task_id,requested_due_date,reason,requested_by_user_id) SELECT '{ItTask}','{due:yyyy-MM-dd}','Chờ','{TestDatabase.Employee}' WHERE NOT EXISTS(SELECT 1 FROM task_extension_requests);");
            var request = await db.ScalarAsync<Guid>("SELECT id FROM task_extension_requests");
            Assert.Equal((role, review ? HttpStatusCode.NoContent : HttpStatusCode.Forbidden),
                (role, (await client.PostAsJsonAsync($"/api/tasks/{ItTask}/extension-requests/{request}/review", new { approved = true })).StatusCode));
        }
    }

    [PostgresFact]
    [Trait("Category", "Integration")]
    public async Task WorkGivenToAnotherDepartmentReachesItsAssigneeAndStaysInItsDepartment()
    {
        await using var db = await PrepareAsync();
        await using var factory = new ApiFactory(db);
        using var manager = factory.CreateApiClient(TestDatabase.Manager, "manager");
        using var employee = factory.CreateApiClient(TestDatabase.Employee, "employee");
        async Task<JsonElement> GetAsync(HttpClient client, string path) => JsonDocument.Parse(await client.GetStringAsync(path)).RootElement.Clone();
        var accounting = await db.ScalarAsync<long>("SELECT id FROM departments WHERE code='ACC'");
        var hr = await db.ScalarAsync<long>("SELECT id FROM departments WHERE code='HR'");
        async Task<Guid> CreateAsync(string? type, string? due)
        {
            var response = await manager.PostAsJsonAsync("/api/tasks", new { title = "Đối chiếu công nợ", taskType = type, dueDate = due, priorityId = 2, departmentId = accounting, assigneeId = TestDatabase.Employee });
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            return JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("id").GetGuid();
        }

        // Incomplete work waits as new; complete work can be accepted at once.
        Assert.Equal(1, (await GetAsync(manager, $"/api/tasks/{await CreateAsync(null, "2027-01-05")}")).GetProperty("statusId").GetInt32());
        Assert.Equal(1, (await GetAsync(manager, $"/api/tasks/{await CreateAsync("support", null)}")).GetProperty("statusId").GetInt32());
        var id = await CreateAsync("support", "2027-01-05");
        Assert.Equal(2, (await GetAsync(employee, $"/api/tasks/{id}")).GetProperty("statusId").GetInt32());
        Assert.Equal(HttpStatusCode.NoContent, (await employee.PostAsJsonAsync($"/api/tasks/{id}/status", new { statusId = 3 })).StatusCode);

        async Task<HttpStatusCode> SaveAsync(long department, int progress) => (await employee.PutAsJsonAsync($"/api/tasks/{id}", new
        {
            title = "Đối chiếu công nợ", taskType = "support", dueDate = "2027-01-05", priorityId = 2, departmentId = department, statusId = 3, progress,
            assigneeId = TestDatabase.Employee, expectedRevision = (await GetAsync(employee, $"/api/tasks/{id}")).GetProperty("revision")
        })).StatusCode;
        Assert.Equal(HttpStatusCode.NoContent, await SaveAsync(accounting, 40));
        Assert.Equal(HttpStatusCode.Forbidden, await SaveAsync(hr, 50));
        Assert.Equal(40, (await GetAsync(employee, $"/api/tasks/{id}")).GetProperty("progress").GetInt32());
    }

    [BrowserFact]
    [Trait("Category", "Browser")]
    public async Task EveryRoleSignsInAndWorksWithoutBeingOfferedWhatTheServerRefuses()
    {
        await using var db = await PrepareAsync();
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !Directory.Exists(Path.Combine(root.FullName, "enterprise-task-ms"))) root = root.Parent;
        Assert.NotNull(root);
        var artifacts = Path.Combine(root!.FullName, ".test-artifacts", "roles");
        Directory.CreateDirectory(artifacts);

        // Stands in for Supabase Auth only: checks the password and returns the user id. The rest of the sign-in is real.
        var authOrigin = $"http://localhost:{BrowserTaskTests.FreePort()}";
        using var auth = new HttpListener();
        auth.Prefixes.Add(authOrigin + "/");
        auth.Start();
        var serving = Task.Run(async () =>
        {
            while (auth.IsListening)
            {
                HttpListenerContext context;
                try { context = await auth.GetContextAsync(); } catch (Exception e) when (e is HttpListenerException or ObjectDisposedException) { return; }
                using var body = await JsonDocument.ParseAsync(context.Request.InputStream);
                var email = body.RootElement.GetProperty("email").GetString()!;
                var known = body.RootElement.GetProperty("password").GetString() == "test-only";
                context.Response.StatusCode = known ? 200 : 400;
                if (known) await context.Response.OutputStream.WriteAsync(JsonSerializer.SerializeToUtf8Bytes(new { user = new { id = await db.ScalarAsync<Guid>($"SELECT id FROM profiles WHERE email='{email}'") } }));
                context.Response.Close();
            }
        });

        var apiOrigin = $"http://127.0.0.1:{BrowserTaskTests.FreePort()}";
        var frontOrigin = $"http://127.0.0.1:{BrowserTaskTests.FreePort()}";
        using var api = BrowserTaskTests.Start("dotnet", root.FullName, [typeof(EnterpriseTask.Api.Controllers.TasksController).Assembly.Location, "--urls", apiOrigin], new()
        {
            ["ASPNETCORE_ENVIRONMENT"] = "Testing", ["ConnectionStrings__DefaultConnection"] = db.ConnectionString,
            ["Jwt__Secret"] = "integration-only-signing-key-at-least-32-bytes-long", ["Jwt__Issuer"] = "EtmsIntegration", ["Jwt__Audience"] = "EtmsIntegrationClients",
            ["Supabase__Url"] = authOrigin, ["Supabase__AnonKey"] = "test-only", ["Auth__AllowProfilePasswordBypass"] = "false", ["Notifications__Reminders__Enabled"] = "false"
        });
        using var front = BrowserTaskTests.Start("node", Path.Combine(root.FullName, "enterprise-task-ms"),
            ["node_modules/@angular/cli/bin/ng.js", "serve", "--host", "127.0.0.1", "--port", new Uri(frontOrigin).Port.ToString()], []);
        IPage? page = null;
        var problems = new ConcurrentQueue<string>();
        var current = "";
        try
        {
            await BrowserTaskTests.ReadyAsync(apiOrigin + "/api/auth/me", api);
            await BrowserTaskTests.ReadyAsync(frontOrigin, front);
            using var playwright = await Playwright.CreateAsync();
            await using var browser = await playwright.Chromium.LaunchAsync(new() { Channel = "msedge", Headless = true });
            Assertions.SetDefaultExpectTimeout(15000);

            async Task<IPage> SignInAsync(string role)
            {
                current = role;
                var opened = await (await browser.NewContextAsync(new() { ViewportSize = new() { Width = 1440, Height = 1080 } })).NewPageAsync();
                opened.SetDefaultTimeout(30000);
                opened.PageError += (_, error) => problems.Enqueue($"{role}: page error {error}");
                await opened.RouteAsync("https://localhost:7154/api/**", async route =>
                {
                    var headers = new Dictionary<string, string> { ["access-control-allow-origin"] = frontOrigin, ["access-control-allow-headers"] = "authorization,content-type", ["access-control-allow-methods"] = "GET,POST,PUT,DELETE,OPTIONS" };
                    if (route.Request.Method == "OPTIONS") { await route.FulfillAsync(new() { Status = 204, Headers = headers }); return; }
                    try
                    {
                        var response = await route.FetchAsync(new() { Url = route.Request.Url.Replace("https://localhost:7154", apiOrigin) });
                        if (response.Status >= 400) problems.Enqueue($"{role}: {response.Status} {route.Request.Method} {new Uri(route.Request.Url).PathAndQuery} on {opened.Url.Replace(frontOrigin, "")}");
                        var combined = response.Headers.ToDictionary(pair => pair.Key, pair => pair.Value);
                        foreach (var pair in headers) combined[pair.Key] = pair.Value;
                        await route.FulfillAsync(new() { Response = response, Headers = combined });
                    }
                    catch (PlaywrightException) { /* the page moved on while the request was running */ }
                });
                await opened.GotoAsync(frontOrigin + "/login");
                await opened.Locator("#login-email").FillAsync(role + "@test.invalid");
                await opened.Locator("#login-password").FillAsync("test-only");
                await opened.GetByRole(AriaRole.Button, new() { Name = "Đăng nhập vào dashboard" }).ClickAsync();
                await opened.WaitForURLAsync("**/dashboard");
                return opened;
            }
            // Every screen the menu offers must open there and load without a refused or failed call.
            async Task VisitMenuAsync(string role, params string[] expected)
            {
                var links = page!.Locator("app-sidebar a.menu-item:visible");
                await Assertions.Expect(links.First).ToBeVisibleAsync();
                var routes = await links.EvaluateAllAsync<string[]>("items => items.map(item => item.getAttribute('href'))");
                Assert.Equal(expected, routes);
                foreach (var route in routes)
                {
                    await page.GotoAsync(frontOrigin + route);
                    await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
                    Assert.EndsWith(route, new Uri(page.Url).AbsolutePath);
                    await page.ScreenshotAsync(new() { Path = Path.Combine(artifacts, $"{role}{route.Replace('/', '-')}.png") });
                }
            }
            ILocator Button(ILocator scope, string name) => scope.GetByRole(AriaRole.Button, new() { Name = name, Exact = true });
            ILocator Card(string title) => page!.Locator("app-task-card").Filter(new() { Has = page.GetByRole(AriaRole.Heading, new() { Name = title, Exact = true }) });
            async Task<ILocator> OpenAsync(string title)
            {
                await Card(title).Locator(".title").ClickAsync();
                var drawer = page!.Locator("aside.drawer");
                await Assertions.Expect(drawer.Locator("h2")).ToHaveTextAsync(title);
                await Assertions.Expect(drawer.Locator(".overview-grid")).ToContainTextAsync("Nhân Viên Một");
                await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
                await page.ScreenshotAsync(new() { Path = Path.Combine(artifacts, $"{current}-task-detail.png") });
                return drawer;
            }
            async Task SaveEditAsync(string title)
            {
                await Button(Card(title), "Cập nhật").ClickAsync();
                var edit = page!.Locator("app-task-edit-modal");
                await Assertions.Expect(edit.Locator(".hero-strip")).ToContainTextAsync("Nhân Viên Một");
                if (current == "employee") await Assertions.Expect(edit.Locator("#task-due-date")).ToBeDisabledAsync();
                else await Assertions.Expect(edit.Locator("#task-due-date")).ToBeEnabledAsync();
                await edit.Locator("#task-description").FillAsync("Sửa bởi " + current);
                await Button(edit, "Lưu thay đổi").ClickAsync();
                await Assertions.Expect(edit).ToHaveCountAsync(0);
                await Assertions.Expect(Card(title)).ToContainTextAsync("Sửa bởi " + current);
            }
            string[] everyone = ["/dashboard", "/projects", "/tasks", "/departments", "/inter-department-requests"];
            string[] leaders = ["/dashboard", "/projects", "/tasks", "/task-templates", "/reports", "/departments", "/inter-department-requests"];

            page = await SignInAsync("watcher");
            await VisitMenuAsync("watcher", everyone);
            await page.GotoAsync(frontOrigin + "/tasks?view=all");
            await Assertions.Expect(Button(Card("Việc phòng CNTT"), "Cập nhật")).ToBeDisabledAsync();
            await Assertions.Expect(Card("Việc phòng CNTT")).ToContainTextAsync("Nhân Viên Một");
            await Assertions.Expect(Button(page.Locator(".board-toolbar"), "Tạo công việc")).ToHaveCountAsync(0);
            var drawer = await OpenAsync("Việc phòng CNTT");
            await Assertions.Expect(drawer.Locator(".action-box")).ToHaveCountAsync(0);
            await Assertions.Expect(drawer.Locator(".add-subtask")).ToHaveCountAsync(0);
            await drawer.Locator("app-task-comments textarea").FillAsync("Ý kiến của người theo dõi");
            await Button(drawer, "Gửi phản hồi").ClickAsync();
            await Assertions.Expect(drawer.Locator(".comment-content").First).ToHaveTextAsync("Ý kiến của người theo dõi");

            page = await SignInAsync("employee");
            await VisitMenuAsync("employee", everyone);
            await page.GotoAsync(frontOrigin + "/tasks?view=all");
            await SaveEditAsync("Việc phòng CNTT"); // its project belongs to another department
            await SaveEditAsync("Việc phòng Kế toán"); // assigned from another department: may do the work
            drawer = await OpenAsync("Việc phòng Kế toán");
            await Button(drawer, "Nhận việc").ClickAsync();
            await Assertions.Expect(drawer.Locator(".header-topline")).ToContainTextAsync("Đang xử lý");
            await Button(drawer, "Đóng cửa sổ").ClickAsync();
            drawer = await OpenAsync("Việc đã xong");
            await Assertions.Expect(Button(drawer, "Xác nhận")).ToBeDisabledAsync();
            await Button(drawer, "Đóng cửa sổ").ClickAsync();
            drawer = await OpenAsync("Việc phòng CNTT");
            await Assertions.Expect(Button(drawer, "Chuyển người xử lý")).ToHaveCountAsync(0);
            await Assertions.Expect(drawer.Locator(".subtask-item")).ToContainTextAsync("Nhân Viên Hai");
            await drawer.Locator(".add-title").FillAsync("Việc nhỏ của tôi");
            await Button(drawer, "Thêm").ClickAsync();
            await Assertions.Expect(drawer.Locator(".subtask-item")).ToHaveCountAsync(2);
            var extension = drawer.Locator(".action-box").Filter(new() { HasText = "Gửi yêu cầu gia hạn" });
            await extension.Locator("input[type='date']").FillAsync(DateTime.Today.AddDays(20).ToString("yyyy-MM-dd"));
            await extension.Locator("textarea").First.FillAsync("Chờ thiết bị");
            await Button(extension, "Xin gia hạn").ClickAsync();
            await Assertions.Expect(extension.Locator(".extension-review")).ToContainTextAsync("Chờ thiết bị");
            await Assertions.Expect(Button(extension, "Duyệt")).ToHaveCountAsync(0);
            await Button(drawer, "Tạo công việc tương tự").ClickAsync();
            await Assertions.Expect(drawer.Locator("h2")).ToContainTextAsync("bản sao");

            page = await SignInAsync("manager");
            await VisitMenuAsync("manager", [.. leaders, "/admin/audit"]);
            await page.GotoAsync(frontOrigin + "/tasks?view=all");
            await SaveEditAsync("Việc phòng Kế toán"); // a department granted on top of the manager's own
            drawer = await OpenAsync("Việc phòng CNTT");
            await Button(drawer, "Duyệt").ClickAsync();
            await Assertions.Expect(drawer.Locator(".extension-status").First).ToHaveTextAsync("Đã duyệt");

            page = await SignInAsync("director");
            await VisitMenuAsync("director", leaders);
            await page.GotoAsync(frontOrigin + "/tasks?view=all");
            drawer = await OpenAsync("Việc đã xong");
            await Button(drawer, "Xác nhận").ClickAsync();
            await Assertions.Expect(drawer.Locator(".header-topline")).ToContainTextAsync("Đã đóng");

            page = await SignInAsync("admin");
            await VisitMenuAsync("admin", [.. leaders, "/admin/users", "/admin/departments", "/admin/archived-tasks", "/admin/audit"]);
            await page.GotoAsync(frontOrigin + "/tasks?view=all");
            drawer = await OpenAsync("Việc đã đóng");
            await Button(drawer, "Mở lại công việc").ClickAsync();
            await Assertions.Expect(drawer.Locator(".header-topline")).ToContainTextAsync("Đang xử lý");

            Assert.Empty(problems);
        }
        catch (Exception error)
        {
            await File.WriteAllTextAsync(Path.Combine(artifacts, "failure.txt"), $"{current}\n{string.Join('\n', problems)}\n{error}");
            if (page is not null) try { await page.ScreenshotAsync(new() { Path = Path.Combine(artifacts, "failure.png") }); } catch (PlaywrightException) { }
            throw;
        }
        finally { BrowserTaskTests.Stop(front); BrowserTaskTests.Stop(api); auth.Stop(); await serving; }
    }
}