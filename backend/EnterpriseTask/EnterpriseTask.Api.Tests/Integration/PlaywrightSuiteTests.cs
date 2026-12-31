using System.Collections.Concurrent;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Npgsql;
using Xunit;

namespace EnterpriseTask.Api.Tests.Integration;

public sealed class PlaywrightFactAttribute : FactAttribute
{
    public PlaywrightFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("ETMS_TEST_PLAYWRIGHT") != "1") Skip = "Run scripts/Test-Playwright.ps1.";
    }
}

/// <summary>
/// Hosts qa/automation/playwright on throw-away infrastructure: a disposable PostgreSQL with the demo data,
/// the real API and web app, and a stand-in for the two Supabase services the API calls. Nothing here reads
/// a real connection string or key, so the suite may create, lock and delete whatever it likes.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class PlaywrightSuiteTests(PostgresFixture postgres)
{
    private static readonly string[] DemoPeople =
        ["admin.truong.tran|Trương Trân", "thu.ha|Lê Thu Hà", "gia.linh|Đỗ Gia Linh", "minh.quan|Nguyễn Minh Quân", "hoang.mai|Phạm Hoàng Mai", "ngoc.anh|Vũ Ngọc Anh", "bao.nam|Trần Bảo Nam"];

    [PlaywrightFact]
    [Trait("Category", "Playwright")]
    public async Task PlaywrightSuitePasses()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !Directory.Exists(Path.Combine(root.FullName, "enterprise-task-ms"))) root = root.Parent;
        Assert.NotNull(root);
        var suite = Path.Combine(root!.FullName, "qa", "automation", "playwright");
        var artifacts = Path.Combine(root.FullName, ".test-artifacts", "playwright");
        if (Directory.Exists(artifacts)) Directory.Delete(artifacts, recursive: true);
        Directory.CreateDirectory(artifacts);

        await using var db = await postgres.CreateDatabaseAsync();
        await SeedAsync(db, root.FullName);

        var password = "Pw-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(12));
        var key = "test-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(12));
        var supabasePort = BrowserTaskTests.FreePort();
        await using var supabase = await StartSupabaseAsync(db, supabasePort, password, key);

        int apiPort = BrowserTaskTests.FreePort(), webPort = BrowserTaskTests.FreePort();
        var apiOrigin = $"https://localhost:{apiPort}";
        var accounts = Path.Combine(artifacts, "accounts.json");
        await File.WriteAllTextAsync(accounts, JsonSerializer.Serialize(new[] { "admin", "director", "mgrIt", "mgrHr", "empIt", "empHr", "watcher", "locked" }
            .ToDictionary(name => name, _ => new { pwd = password })));

        // "Testing" keeps the developer's user secrets out; every setting the API needs is given here.
        using var api = BrowserTaskTests.Start("dotnet", root.FullName, [typeof(EnterpriseTask.Api.Controllers.TasksController).Assembly.Location, "--urls", apiOrigin], new()
        {
            ["ASPNETCORE_ENVIRONMENT"] = "Testing",
            ["ConnectionStrings__DefaultConnection"] = new NpgsqlConnectionStringBuilder(db.ConnectionString) { Pooling = true }.ConnectionString,
            ["ConnectionStrings__Default"] = "",
            ["Jwt__Secret"] = "integration-only-signing-key-at-least-32-bytes-long", ["Jwt__Issuer"] = "EtmsIntegration", ["Jwt__Audience"] = "EtmsIntegrationClients",
            ["Supabase__Url"] = $"https://localhost:{supabasePort}", ["Supabase__AnonKey"] = key, ["Supabase__ServiceRoleKey"] = key,
            ["Auth__AllowProfilePasswordBypass"] = "false", ["Notifications__Reminders__Enabled"] = "false", ["Tasks__Recurring__Enabled"] = "false"
        });
        using var web = BrowserTaskTests.Start("node", Path.Combine(root.FullName, "enterprise-task-ms"),
            ["node_modules/@angular/cli/bin/ng.js", "serve", "--host", "127.0.0.1", "--port", webPort.ToString()], []);
        try
        {
            await BrowserTaskTests.ReadyAsync(apiOrigin + "/api/auth/me", api);
            await BrowserTaskTests.ReadyAsync($"http://127.0.0.1:{webPort}", web);

            var log = new ConcurrentQueue<string>();
            var start = new ProcessStartInfo("node") { WorkingDirectory = suite, UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8 };
            foreach (var argument in new[] { "node_modules/@playwright/test/cli.js", "test", "-c", "playwright.local.config.ts" }) start.ArgumentList.Add(argument);
            foreach (var argument in (Environment.GetEnvironmentVariable("ETMS_PW_ARGS") ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries)) start.ArgumentList.Add(argument);
            start.Environment["ETMS_API_BASE"] = apiOrigin + "/api";
            start.Environment["ETMS_API_PORT"] = apiPort.ToString();
            start.Environment["ETMS_WEB_PORT"] = webPort.ToString();
            start.Environment["ETMS_QA_ACCOUNTS_FILE"] = accounts;
            start.Environment["ETMS_PW_ARTIFACTS"] = artifacts;
            start.Environment["FORCE_COLOR"] = "0";
            using var run = new Process { StartInfo = start };
            var gate = new object();
            var logFile = Path.Combine(artifacts, "run.log");
            void Keep(string? line) { if (line is null) return; log.Enqueue(line); lock (gate) File.AppendAllText(logFile, line + "\n"); }
            run.OutputDataReceived += (_, e) => Keep(e.Data);
            run.ErrorDataReceived += (_, e) => Keep(e.Data);
            run.Start(); run.BeginOutputReadLine(); run.BeginErrorReadLine();
            using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(40));
            try { await run.WaitForExitAsync(limit.Token); } catch (OperationCanceledException) { run.Kill(entireProcessTree: true); throw new TimeoutException("Playwright did not finish."); }
            Assert.True(run.ExitCode == 0, $"Playwright failed. See {logFile}\n" + string.Join('\n', log.TakeLast(60)));
        }
        finally { BrowserTaskTests.Stop(web); BrowserTaskTests.Stop(api); File.Delete(accounts); }
    }

    private static async Task SeedAsync(TestDatabase db, string root)
    {
        // Start over with the production seed: the fixture's own company and people would mix with the demo data.
        await db.ExecuteAsync("SET session_replication_role = replica; TRUNCATE companies, profiles, auth.users, roles, permissions RESTART IDENTITY CASCADE; SET session_replication_role = origin;");
        var initial = TestDatabase.ReadMigration("0001_initial_schema.sql");
        await db.ExecuteAsync(initial[initial.IndexOf("-- ---------- 16. Seed data", StringComparison.Ordinal)..]);
        await db.ExecuteAsync("""
            INSERT INTO permissions(code,name,module) VALUES ('task.archive','Lưu trữ công việc','Task');
            INSERT INTO role_permissions(role_id,permission_id) SELECT r.id,p.id FROM roles r CROSS JOIN permissions p WHERE r.code='admin' AND p.code='task.archive';
            CREATE TABLE IF NOT EXISTS embedding_index(id bigint); -- needs pgvector in production; the demo script only empties it
            """);
        await db.ExecuteAsync(TestDatabase.ReadMigration("0008_secure_task_attachments.sql") + TestDatabase.ReadMigration("0019_request_attachments.sql"));

        await db.ExecuteAsync("INSERT INTO auth.users(id,email) SELECT gen_random_uuid(), v||'@etms.local' FROM unnest(ARRAY['qa.admin','qa.director','qa.manager.it','qa.manager.hr','qa.employee.it','qa.employee.hr','qa.watcher','qa.locked']) v;");
        foreach (var person in DemoPeople.Select(value => value.Split('|')))
            await db.ExecuteAsync($"INSERT INTO auth.users(id,email,raw_user_meta_data) VALUES (gen_random_uuid(),'{person[0]}@etms.local',jsonb_build_object('full_name','{person[1]}'));");
        await db.ExecuteAsync("INSERT INTO profiles(id,email,full_name) SELECT id,email,raw_user_meta_data->>'full_name' FROM auth.users ON CONFLICT(id) DO NOTHING;");
        await db.ExecuteAsync("""
            INSERT INTO user_roles(user_id,role_id) SELECT p.id,r.id FROM (VALUES ('admin.truong.tran','admin'),('admin.truong.tran','director'),('thu.ha','director'),('thu.ha','manager'),
              ('gia.linh','manager'),('minh.quan','manager'),('hoang.mai','employee'),('ngoc.anh','employee'),('bao.nam','employee')) v(name,role)
            JOIN profiles p ON p.email=v.name||'@etms.local' JOIN roles r ON r.code=v.role;
            """);

        // The same two scripts a person runs by hand. This database exists only for this test, so the reset may be confirmed.
        var demo = await File.ReadAllTextAsync(Path.Combine(root, "scripts", "demo-data", "reset-demo-data.sql"));
        const string unconfirmed = "SET LOCAL etms.confirm_demo_reset = 'no';";
        Assert.Contains(unconfirmed, demo);
        await db.ExecuteAsync(demo.Replace(unconfirmed, "SET LOCAL etms.confirm_demo_reset = 'yes';"));
        await db.ExecuteAsync(await File.ReadAllTextAsync(Path.Combine(root, "qa", "scripts", "setup-test-accounts.sql")));
        Assert.True(await db.ScalarAsync<long>("SELECT count(*) FROM tasks") >= 36);
    }

    /// <summary>
    /// The parts of Supabase Auth and Storage the API uses, with passwords and files in memory. It checks the
    /// key and the password, but it is not Supabase: its rate limits, password rules and policies are not covered.
    /// </summary>
    private static async Task<WebApplication> StartSupabaseAsync(TestDatabase db, int port, string password, string key)
    {
        var passwords = new ConcurrentDictionary<Guid, string>();
        var files = new ConcurrentDictionary<string, byte[]>();
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseSetting("urls", $"https://localhost:{port}");
        var app = builder.Build();
        app.Use(async (context, next) =>
        {
            if (context.Request.Headers["apikey"] != key) { context.Response.StatusCode = 401; return; }
            await next();
        });
        static string Quote(string value) => value.Replace("'", "''");
        async Task<Guid?> FindAsync(string email) => Guid.TryParse(await db.ScalarAsync<string>($"SELECT coalesce((SELECT id::text FROM auth.users WHERE lower(email)=lower('{Quote(email)}')),'')"), out var id) ? id : null;

        app.MapPost("/auth/v1/token", async (JsonElement body) =>
        {
            var id = await FindAsync(body.GetProperty("email").GetString()!);
            return id is { } user && passwords.GetOrAdd(user, password) == body.GetProperty("password").GetString()
                ? Results.Json(new { user = new { id = user } }) : Results.Json(new { error_code = "invalid_credentials" }, statusCode: 400);
        });
        app.MapPost("/auth/v1/admin/users", async (JsonElement body) =>
        {
            var email = body.GetProperty("email").GetString()!;
            if (await FindAsync(email) is not null) return Results.Json(new { error_code = "email_exists" }, statusCode: 422);
            var id = Guid.NewGuid();
            await db.ExecuteAsync($"INSERT INTO auth.users(id,email) VALUES ('{id}','{Quote(email)}'); INSERT INTO profiles(id,email) VALUES ('{id}','{Quote(email)}') ON CONFLICT(id) DO NOTHING;");
            passwords[id] = body.GetProperty("password").GetString()!;
            return Results.Json(new { id });
        });
        app.MapPut("/auth/v1/admin/users/{id:guid}", (Guid id, JsonElement body) => { passwords[id] = body.GetProperty("password").GetString()!; return Results.Json(new { id }); });
        app.MapDelete("/auth/v1/admin/users/{id:guid}", async (Guid id) => { await db.ExecuteAsync($"DELETE FROM auth.users WHERE id='{id}'"); return Results.Ok(); });

        app.MapGet("/storage/v1/bucket/{bucket}", () => Results.Json(new { @public = false }));
        app.MapPost("/storage/v1/object/{bucket}/{**path}", async (string path, HttpRequest request) =>
        {
            using var copy = new MemoryStream();
            await request.Body.CopyToAsync(copy);
            return files.TryAdd(path, copy.ToArray()) ? Results.Ok() : Results.Conflict();
        });
        app.MapGet("/storage/v1/object/authenticated/{bucket}/{**path}", (string path) => files.TryGetValue(path, out var bytes) ? Results.Bytes(bytes) : Results.NotFound());
        app.MapDelete("/storage/v1/object/{bucket}", async (HttpRequest request) =>
        {
            using var body = await JsonDocument.ParseAsync(request.Body);
            foreach (var item in body.RootElement.GetProperty("prefixes").EnumerateArray()) files.TryRemove(item.GetString()!, out _);
            return Results.Ok();
        });
        await app.StartAsync();
        return app;
    }
}
