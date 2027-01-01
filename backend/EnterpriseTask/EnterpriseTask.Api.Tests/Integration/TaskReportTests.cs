using System.Net;
using System.Text.Json;
using ClosedXML.Excel;
using EnterpriseTask.Application.Reports;
using Xunit;

namespace EnterpriseTask.Api.Tests.Integration;

public sealed class ReportPeriodsTests
{
    private static DateOnly Day(string value) => DateOnly.Parse(value);

    [Fact]
    public void WeeksStartOnMonday_AndPartialEndsStayInsideTheReport()
        => Assert.Equal([(Day("2026-12-02"), Day("2026-12-06")), (Day("2026-12-07"), Day("2026-12-13")), (Day("2026-12-14"), Day("2026-12-14"))],
            ReportPeriods.Split(Day("2026-12-02"), Day("2026-12-14")));

    [Fact]
    public void LongReportsUseCalendarMonths()
        => Assert.Equal([(Day("2026-01-15"), Day("2026-01-31")), (Day("2026-02-01"), Day("2026-02-28")), (Day("2026-03-01"), Day("2026-03-31")), (Day("2026-04-01"), Day("2026-04-30"))],
            ReportPeriods.Split(Day("2026-01-15"), Day("2026-04-30")));

    [Theory]
    [InlineData(0, 0, null)]
    [InlineData(1, 1, 50)]
    [InlineData(2, 1, 67)]
    public void RateIgnoresWorkWithoutDeadline(int onTime, int late, int? expected)
        => Assert.Equal(expected, new TaskReportFigures(9, 9, onTime, late, 5, 0, 0).OnTimeRate);
}

[Collection(PostgresCollection.Name)]
[Trait("Category", "Integration")]
public sealed class TaskReportTests(PostgresFixture postgres)
{
    private const string Period = "from=2026-03-02&to=2026-03-15";

    // Department 1 unless noted. The 23:30 UTC event is already the next day in Vietnam.
    private static async Task SeedAsync(TestDatabase db)
    {
        await TaskLifecycleTests.PrepareAsync(db);
        await db.ExecuteAsync($$"""
            INSERT INTO departments (company_id, code, name) VALUES (1, 'OTHER', 'Phòng khác');
            INSERT INTO roles (code, name) VALUES ('director', 'Director') ON CONFLICT DO NOTHING;
            UPDATE tasks SET created_at='2025-01-01', due_date='2099-01-01' WHERE id='{{TestDatabase.TaskId}}';
            INSERT INTO tasks(code,title,department_id,created_by,status_id,due_date,created_at,completed_at,is_confidential,archived_at)
            SELECT v.code, v.title, v.department, '{{TestDatabase.Admin}}', (SELECT id FROM task_statuses WHERE code::text=v.status),
                   v.due::date, v.created::timestamptz, v.done::timestamptz, v.secret, CASE WHEN v.archived THEN now() END
            FROM (VALUES
              ('ONTIME',  'Đúng hạn',        1, 'completed',   '2026-03-10', '2026-03-02 03:00Z', '2026-03-10 10:00Z', FALSE, FALSE),
              ('LATE',    '=1+1',            1, 'closed',      '2026-03-10', '2026-02-20 03:00Z', '2026-03-10 23:30Z', FALSE, FALSE),
              ('NODUE',   'Không hạn',       1, 'completed',   NULL,         '2026-03-03 03:00Z', '2026-03-04 03:00Z', FALSE, FALSE),
              ('BEFORE',  'Xong trước kỳ',   1, 'completed',   '2026-02-20', '2026-02-10 03:00Z', '2026-02-15 03:00Z', FALSE, FALSE),
              ('EDGE',    'Tạo cuối kỳ',     1, 'in_progress', '2099-01-01', '2026-03-15 16:59Z', NULL,                FALSE, FALSE),
              ('AFTER',   'Tạo sau kỳ',      1, 'in_progress', '2026-03-20', '2026-03-15 17:00Z', NULL,                FALSE, FALSE),
              ('REOPEN',  'Mở lại',          2, 'in_progress', '2099-01-01', '2026-03-05 03:00Z', NULL,                FALSE, FALSE),
              ('SECRET',  'Việc mật',        1, 'completed',   '2026-03-01', '2026-03-05 03:00Z', '2026-03-06 03:00Z', TRUE,  FALSE),
              ('ARCHIVE', 'Đã lưu trữ',      1, 'completed',   '2026-03-01', '2026-03-05 03:00Z', '2026-03-06 03:00Z', FALSE, TRUE)
            ) v(code, title, department, status, due, created, done, secret, archived);
            INSERT INTO task_assignments(task_id,user_id,assignment_type) SELECT id,'{{TestDatabase.Employee}}','assignee' FROM tasks WHERE code IN ('ONTIME','LATE');
            UPDATE profiles SET full_name='Nhân viên A' WHERE id='{{TestDatabase.Employee}}';
            """);
    }

    private static async Task<JsonElement> GetAsync(HttpClient client, string path)
    {
        var response = await client.GetAsync(path);
        response.EnsureSuccessStatusCode();
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone();
    }

    private static int[] Figures(JsonElement figures)
        => new[] { "created", "completed", "onTime", "late", "noDeadline", "open", "overdue" }.Select(name => figures.GetProperty(name).GetInt32()).ToArray();

    [PostgresFact]
    public async Task CountsThePeriodInVietnamTime_AndOnlyWhatTheReaderMayOpen()
    {
        await using var db = await postgres.CreateDatabaseAsync(); await SeedAsync(db);
        await using var factory = new ApiFactory(db);

        using var admin = factory.CreateApiClient(TestDatabase.Admin, "admin");
        var all = await GetAsync(admin, "/api/reports/tasks?" + Period);
        Assert.Equal([5, 4, 1, 2, 1, 4, 1], Figures(all.GetProperty("totals")));
        Assert.Equal(33, all.GetProperty("totals").GetProperty("onTimeRate").GetInt32());
        Assert.Equal("week", all.GetProperty("interval").GetString());
        Assert.Equal([(4, 2), (1, 2)], all.GetProperty("trend").EnumerateArray().Select(item => (item.GetProperty("created").GetInt32(), item.GetProperty("completed").GetInt32())));
        Assert.Equal(2, all.GetProperty("departments").GetArrayLength());

        // The manager reads department 1 without the confidential tasks of others.
        using var manager = factory.CreateApiClient(TestDatabase.Manager, "manager");
        var own = await GetAsync(manager, "/api/reports/tasks?" + Period);
        Assert.Equal([3, 3, 1, 1, 1, 2, 1], Figures(own.GetProperty("totals")));
        Assert.Equal("Phòng kiểm thử", Assert.Single(own.GetProperty("departments").EnumerateArray()).GetProperty("name").GetString());
        var people = own.GetProperty("people").EnumerateArray().ToDictionary(item => item.GetProperty("name").GetString()!, item => Figures(item.GetProperty("figures")));
        Assert.Equal([1, 2, 1, 1, 0, 0, 0], people["Nhân viên A"]);
        Assert.Equal([2, 1, 0, 0, 1, 2, 1], people["Chưa phân công"]);

        // Asking for another department gives nothing away.
        Assert.Equal([0, 0, 0, 0, 0, 0, 0], Figures((await GetAsync(manager, $"/api/reports/tasks?{Period}&departmentId=2")).GetProperty("totals")));
        Assert.Equal([1, 0, 0, 0, 0, 1, 0], Figures((await GetAsync(admin, $"/api/reports/tasks?{Period}&departmentId=2")).GetProperty("totals")));
    }

    [PostgresFact]
    public async Task WorkbookMatchesTheReport_KeepsTextAsText_AndIsRefusedToOthers()
    {
        await using var db = await postgres.CreateDatabaseAsync(); await SeedAsync(db);
        await using var factory = new ApiFactory(db);
        using var manager = factory.CreateApiClient(TestDatabase.Manager, "manager");
        var response = await manager.GetAsync("/api/reports/tasks/export?" + Period);
        response.EnsureSuccessStatusCode();
        Assert.Equal("bao-cao-cong-viec-20260302-20260315.xlsx", response.Content.Headers.ContentDisposition!.FileName);

        using var workbook = new XLWorkbook(await response.Content.ReadAsStreamAsync());
        Assert.Equal(["Tổng hợp", "Theo tuần", "Theo phòng ban", "Theo người", "Công việc"], workbook.Worksheets.Select(sheet => sheet.Name));
        Assert.Equal(3, workbook.Worksheet("Theo phòng ban").Cell(2, 3).GetValue<int>());
        var rows = workbook.Worksheet("Công việc").RowsUsed().Skip(1).ToDictionary(row => row.Cell(1).GetString());
        Assert.Equal(["EDGE", "LATE", "NODUE", "ONTIME"], rows.Keys.Order());
        Assert.False(rows["LATE"].Cell(2).HasFormula);
        Assert.Equal("=1+1", rows["LATE"].Cell(2).GetString());
        Assert.Equal(new DateTime(2026, 3, 11), rows["LATE"].Cell(9).GetDateTime());

        using var employee = factory.CreateApiClient(TestDatabase.Employee, "employee");
        using var anonymous = factory.CreateApiClient();
        foreach (var path in new[] { "/api/reports/tasks?", "/api/reports/tasks/export?" })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await employee.GetAsync(path + Period)).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(path + Period)).StatusCode);
            foreach (var bad in new[] { "", "from=2026-03-02", "from=2026-03-02&to=2026-03-01", "from=2025-01-01&to=2026-01-02", Period + "&departmentId=0" })
                Assert.Equal(HttpStatusCode.BadRequest, (await manager.GetAsync(path + bad)).StatusCode);
        }
    }
}