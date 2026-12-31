using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Npgsql;
using Xunit;

namespace EnterpriseTask.Api.Tests.Integration;

// Ordinary unit-test runs explicitly skip these tests. The integration runner supplies
// portable PostgreSQL binaries; no application connection string is ever consumed.
public sealed class PostgresFactAttribute : FactAttribute
{
    public PostgresFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ETMS_TEST_PG_BIN")))
            Skip = "Run scripts/Test-Integration.ps1 (or set ETMS_TEST_PG_BIN to PostgreSQL binaries).";
    }
}

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class PostgresCollection : ICollectionFixture<PostgresFixture>
{
    public const string Name = "Disposable PostgreSQL HTTP integration";
}

public sealed class PostgresFixture : IAsyncLifetime
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), $"EtmsIntegration-{Guid.NewGuid():N}");
    private readonly ConcurrentQueue<string> log = new();
    private Process? server;
    private string? binaryDirectory;
    private string? adminConnection;

    public async Task InitializeAsync()
    {
        binaryDirectory = Environment.GetEnvironmentVariable("ETMS_TEST_PG_BIN");
        if (string.IsNullOrWhiteSpace(binaryDirectory)) return;
        binaryDirectory = Path.GetFullPath(binaryDirectory);
        Directory.CreateDirectory(directory);
        var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        var passwordFile = Path.Combine(directory, "init-password");
        await File.WriteAllTextAsync(passwordFile, password);
        try
        {
            await RunAsync("initdb", "-D", Path.Combine(directory, "data"), "-U", "postgres",
                "--encoding=UTF8", "--locale=C", "--auth=scram-sha-256", "--pwfile", passwordFile);
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            var start = StartInfo("postgres", "-D", Path.Combine(directory, "data"),
                "-h", "127.0.0.1", "-p", port.ToString(), "-c", "fsync=off", "-c", "unix_socket_directories="); // TCP only: Linux packages default to a root-owned socket directory
            server = new Process { StartInfo = start };
            server.OutputDataReceived += (_, e) => { if (e.Data is not null) log.Enqueue(e.Data); };
            server.ErrorDataReceived += (_, e) => { if (e.Data is not null) log.Enqueue(e.Data); };
            server.Start();
            server.BeginOutputReadLine();
            server.BeginErrorReadLine();
            adminConnection = new NpgsqlConnectionStringBuilder
            {
                Host = "127.0.0.1", Port = port, Username = "postgres", Password = password,
                Database = "postgres", Pooling = false, Timeout = 10, CommandTimeout = 30
            }.ConnectionString;
            for (var attempt = 0; attempt < 100; attempt++)
            {
                if (server.HasExited) throw new InvalidOperationException(string.Join(Environment.NewLine, log));
                try
                {
                    await using var connection = new NpgsqlConnection(adminConnection);
                    await connection.OpenAsync();
                    return;
                }
                catch (NpgsqlException) { await Task.Delay(100); }
            }
            throw new TimeoutException("Disposable PostgreSQL did not become ready.");
        }
        catch
        {
            await DisposeAsync();
            throw;
        }
        finally
        {
            if (File.Exists(passwordFile)) File.Delete(passwordFile);
        }
    }

    public async Task<TestDatabase> CreateDatabaseAsync(bool includeSubtaskIntegrity = true, bool includeComments = true, bool initializeSchema = true)
    {
        if (adminConnection is null) throw new InvalidOperationException("ETMS_TEST_PG_BIN is required.");
        var name = $"etms_test_{Guid.NewGuid():N}";
        await ExecuteAsync(adminConnection, $"CREATE DATABASE {name} TEMPLATE template0 ENCODING 'UTF8';");
        var connection = new NpgsqlConnectionStringBuilder(adminConnection) { Database = name }.ConnectionString;
        var database = new TestDatabase(connection, adminConnection, name);
        try
        {
            if (initializeSchema) await database.InitializeAsync(includeSubtaskIntegrity, includeComments);
            return database;
        }
        catch
        {
            await database.DisposeAsync();
            throw;
        }
    }

    internal static async Task ExecuteAsync(string connectionString, string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private ProcessStartInfo StartInfo(string executable, params string[] arguments)
    {
        var suffix = OperatingSystem.IsWindows() ? ".exe" : "";
        var info = new ProcessStartInfo(Path.Combine(binaryDirectory!, executable + suffix))
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true
        };
        foreach (var argument in arguments) info.ArgumentList.Add(argument);
        return info;
    }

    private async Task RunAsync(string executable, params string[] arguments)
    {
        using var process = Process.Start(StartInfo(executable, arguments))!;
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch { process.Kill(entireProcessTree: true); throw; }
        if (process.ExitCode != 0)
            throw new InvalidOperationException($"{executable} failed: {await output}\n{await error}");
        await Task.WhenAll(output, error);
    }

    public async Task DisposeAsync()
    {
        var exitedBeforeCleanup = server?.HasExited;
        var root=new DirectoryInfo(AppContext.BaseDirectory);
        while(root is not null && !Directory.Exists(Path.Combine(root.FullName,"enterprise-task-ms"))) root=root.Parent;
        if (root is not null) {
            var artifacts=Path.Combine(root.FullName,".test-artifacts");Directory.CreateDirectory(artifacts);
            await File.WriteAllTextAsync(Path.Combine(artifacts,"postgres-last-run.log"),$"Exited before cleanup: {exitedBeforeCleanup}\n"+string.Join('\n',log));
        }
        if (server is not null)
        {
            if (!server.HasExited)
            {
                try { await RunAsync("pg_ctl", "-D", Path.Combine(directory, "data"), "stop", "-m", "fast", "-w"); }
                finally
                {
                    if (!server.HasExited) server.Kill(entireProcessTree: true);
                    await server.WaitForExitAsync();
                }
            }
            server.Dispose();
            server = null;
        }
        var resolved = Path.GetFullPath(directory);
        var tempRoot = Path.GetFullPath(Path.GetTempPath());
        if (resolved.StartsWith(tempRoot, StringComparison.OrdinalIgnoreCase)
            && Path.GetFileName(resolved).StartsWith("EtmsIntegration-", StringComparison.Ordinal)
            && Directory.Exists(resolved)) Directory.Delete(resolved, recursive: true);
    }
}

public sealed class TestDatabase(string connectionString, string adminConnection, string name) : IAsyncDisposable
{
    public string ConnectionString => connectionString;
    public static readonly Guid Admin = Guid.Parse("11111111-1111-1111-1111-111111111111");
    public static readonly Guid Employee = Guid.Parse("22222222-2222-2222-2222-222222222222");
    public static readonly Guid Manager = Guid.Parse("33333333-3333-3333-3333-333333333333");
    public static readonly Guid Owner = Guid.Parse("44444444-4444-4444-4444-444444444444");
    public static readonly Guid TaskId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");

    internal async Task InitializeAsync(bool includeSubtaskIntegrity = true, bool includeComments = true)
    {
        // Use production table/type DDL, not a rewritten in-memory schema. Deliberately
        // Only pgvector is omitted. Supabase identity is shimmed locally, while the
        // production non-vector functions, triggers and RLS policies run unchanged.
        var initial = ReadMigration("0001_initial_schema.sql");
        var statements = Regex.Matches(initial, @"CREATE TYPE public\.\w+ AS ENUM \([\s\S]*?\);")
            .Select(match => match.Value).ToList();
        statements.AddRange(Regex.Matches(initial, @"CREATE TABLE public\.(\w+) \([\s\S]*?\n\);")
            .Where(match => match.Groups[1].Value != "embedding_index").Select(match => match.Value));
        if (statements.Count < 30) throw new InvalidOperationException("Production DDL extraction is incomplete.");
        await ExecuteAsync("CREATE SCHEMA auth; CREATE TABLE auth.users (id uuid PRIMARY KEY, email text, raw_user_meta_data jsonb);");
        await ExecuteAsync("CREATE FUNCTION auth.uid() RETURNS uuid LANGUAGE sql STABLE AS $$ SELECT nullif(current_setting('request.jwt.claim.sub', true), '')::uuid $$;");
        await ExecuteAsync("DO $$ BEGIN CREATE ROLE authenticated NOLOGIN; EXCEPTION WHEN duplicate_object THEN NULL; END $$;");
        await ExecuteAsync(string.Join("\n", statements));
        await ExecuteAsync(string.Join("\n", Regex.Matches(initial, @"^CREATE (?:UNIQUE )?INDEX[\s\S]*?;", RegexOptions.Multiline)
            .Where(m => !m.Value.Contains("embedding_index")).Select(m => m.Value)));
        await ExecuteAsync("ALTER TABLE departments ADD COLUMN manager_id uuid REFERENCES profiles(id) ON DELETE SET NULL;");
        var behavior = Regex.Matches(initial, @"CREATE OR REPLACE FUNCTION[\s\S]*?\$\$;").Select(m => m.Value)
            .Concat(Regex.Matches(initial, @"CREATE TRIGGER[\s\S]*?;").Select(m => m.Value))
            .Concat(Regex.Matches(initial, @"ALTER TABLE public\.(\w+) ENABLE ROW LEVEL SECURITY;")
                .Where(m => m.Groups[1].Value != "embedding_index").Select(m => m.Value))
            .Concat(Regex.Matches(initial, @"CREATE POLICY[\s\S]*?;")
                .Where(m => !m.Value.Contains("ON public.embedding_index")).Select(m => m.Value));
        await ExecuteAsync(string.Join("\n", behavior));
        await ExecuteAsync("GRANT USAGE ON SCHEMA public, auth TO authenticated; GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO authenticated; GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA public TO authenticated;");
        await ExecuteAsync(ReadMigration("0002_auth_refresh_sessions.sql"));
        await ExecuteAsync($$"""
            INSERT INTO companies (code, name) VALUES ('TEST', 'Integration test company');
            INSERT INTO departments (company_id, code, name) VALUES (1, 'BASE', 'Phòng kiểm thử');
            INSERT INTO roles (code, name) VALUES ('admin', 'Admin'), ('employee', 'Employee'), ('manager', 'Manager');
            INSERT INTO auth.users (id) VALUES ('{{Admin}}'), ('{{Employee}}'), ('{{Manager}}'), ('{{Owner}}');
            INSERT INTO profiles (id, email, full_name, department_id)
            SELECT id, id::text || '@test.invalid', 'Người dùng kiểm thử', 1 FROM auth.users
            ON CONFLICT(id) DO UPDATE SET email=excluded.email, full_name=excluded.full_name, department_id=excluded.department_id;
            INSERT INTO user_roles (user_id, role_id) VALUES ('{{Admin}}', 1), ('{{Employee}}', 2), ('{{Manager}}', 3), ('{{Owner}}', 2);
            INSERT INTO permissions (code, name, module) VALUES ('comment.create', 'Comment', 'task');
            INSERT INTO role_permissions (role_id, permission_id) SELECT id, 1 FROM roles;
            INSERT INTO tasks (id, code, title, department_id, created_by, reporter_id, is_confidential)
            VALUES ('{{TaskId}}', 'TEST-1', 'Công việc kiểm thử', 1, '{{Owner}}', '{{Owner}}', TRUE);
            """);
        await ExecuteAsync(ReadMigration("0005_task_lifecycle.sql"));
        if (includeSubtaskIntegrity) await ExecuteAsync(ReadMigration("0006_subtask_integrity.sql"));
        if (includeSubtaskIntegrity && includeComments) await ExecuteAsync(ReadMigration("0007_task_comments.sql"));
        await ExecuteAsync("DELETE FROM audit_logs;");
        // P2-03: every database test runs with the central audit migration, so the whole
        // existing suite doubles as a regression check of the normalising/append-only triggers.
        await ExecuteAsync(ReadMigration("0009_central_audit.sql"));
        // Every task read counts unfinished predecessors, so all databases need the table.
        await ExecuteAsync(ReadMigration("0012_task_dependencies.sql"));
        await ExecuteAsync(ReadMigration("0013_board_settings.sql"));
        await ExecuteAsync(ReadMigration("0014_task_templates.sql"));
        // Every sign-in check reads the profile flag, so all databases need the column.
        await ExecuteAsync(ReadMigration("0018_temporary_passwords.sql"));
        // P2-04: notification producers need the 0007 comment-visibility helpers; the full
        // schema (default) gets them, so the whole suite also runs with the notification triggers.
        if (includeSubtaskIntegrity && includeComments) await ExecuteAsync(ReadMigration("0010_notifications.sql") + ReadMigration("0011_deadline_reminders.sql") + ReadMigration("0015_request_reminders.sql") + ReadMigration("0016_extension_and_request_notifications.sql") + ReadMigration("0017_corrections.sql"));
    }

    /// <summary>Test-setup only: audit_logs is append-only, so seed cleanup bypasses the guard as table owner.</summary>
    internal const string ClearAuditLogsSql = """
        ALTER TABLE audit_logs DISABLE TRIGGER trg_audit_logs_append_only;
        DELETE FROM audit_logs;
        ALTER TABLE audit_logs ENABLE TRIGGER trg_audit_logs_append_only;
        """;

    internal static string ReadMigration(string suffix)
    {
        var assembly = typeof(TestDatabase).Assembly;
        var resource = assembly.GetManifestResourceNames().Single(name => name.EndsWith(suffix, StringComparison.Ordinal));
        using var reader = new StreamReader(assembly.GetManifestResourceStream(resource)!);
        return reader.ReadToEnd();
    }

    public Task ExecuteAsync(string sql) => PostgresFixture.ExecuteAsync(connectionString, sql);

    public async Task<T> ScalarAsync<T>(string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return (T)(await command.ExecuteScalarAsync())!;
    }

    public async ValueTask DisposeAsync()
    {
        // Name is generated above, never read from environment or application config.
        if (!Regex.IsMatch(name, @"^etms_test_[0-9a-f]{32}$")) throw new InvalidOperationException("Unsafe test database name.");
        await PostgresFixture.ExecuteAsync(adminConnection, $"DROP DATABASE {name} WITH (FORCE);");
    }
}
