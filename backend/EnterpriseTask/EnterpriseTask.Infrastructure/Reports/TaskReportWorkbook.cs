using ClosedXML.Excel;
using EnterpriseTask.Application.Reports;

namespace EnterpriseTask.Infrastructure.Reports;

/// <summary>Turns a report into an .xlsx file. Values are typed, so numbers and dates can be sorted and summed.</summary>
internal static class TaskReportWorkbook
{
    private const string DateFormat = "dd/MM/yyyy";
    private static readonly string[] FigureHeaders =
        ["Tạo mới", "Hoàn thành", "Đúng hạn", "Trễ hạn", "Không có hạn", "Tỷ lệ đúng hạn", "Đang mở", "Đang trễ"];

    public static byte[] Create(TaskReportDto report, IReadOnlyList<TaskReportRow> rows, string? department, int maxRows)
    {
        using var workbook = new XLWorkbook();
        var summary = workbook.AddWorksheet("Tổng hợp");
        Put(summary.Cell(1, 1), "Báo cáo công việc");
        summary.Cell(1, 1).Style.Font.SetBold().Font.SetFontSize(16);
        Lines(summary, 2,
        [
            ("Từ ngày", report.From), ("Đến ngày", report.To), ("Phòng ban", department ?? "Tất cả phòng ban trong phạm vi của người xuất"),
            ("Tạo mới trong kỳ", report.Totals.Created), ("Hoàn thành trong kỳ", report.Totals.Completed), ("  Đúng hạn", report.Totals.OnTime),
            ("  Trễ hạn", report.Totals.Late), ("  Không có hạn", report.Totals.NoDeadline), ("Tỷ lệ đúng hạn", Rate(report.Totals)),
            ($"Đang mở (ngày {report.Today:dd/MM/yyyy})", report.Totals.Open), ("  Đang trễ hạn", report.Totals.Overdue)
        ]);
        Put(summary.Cell(14, 1), "Chỉ gồm công việc người xuất được phép xem, không gồm công việc đã lưu trữ.");
        summary.Cell(14, 1).Style.Font.SetItalic();
        summary.Column(1).Width = 34;
        summary.Column(2).Width = 40;
        summary.Column(2).Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Left);

        Table(workbook, report.Interval == "week" ? "Theo tuần" : "Theo tháng", ["Từ ngày", "Đến ngày", "Tạo mới", "Hoàn thành"], [14, 14, 12, 12],
            report.Trend.Select(item => new object?[] { item.Start, item.End, item.Created, item.Completed }));
        Table(workbook, "Theo phòng ban", ["Phòng ban", .. FigureHeaders], [30, 11, 12, 11, 11, 14, 15, 11, 11],
            report.Departments.Select(item => (object?[])[item.Name, .. Cells(item.Figures)]));
        Table(workbook, "Theo người", ["Người xử lý", "Phòng ban", .. FigureHeaders], [28, 24, 11, 12, 11, 11, 14, 15, 11, 11],
            report.People.Select(item => (object?[])[item.Name, item.DepartmentName, .. Cells(item.Figures)]));
        var tasks = Table(workbook, "Công việc",
            ["Mã", "Tên công việc", "Phòng ban", "Người xử lý", "Trạng thái", "Ưu tiên", "Ngày tạo", "Hạn", "Ngày hoàn thành", "Tiến độ"],
            [13, 48, 22, 24, 18, 12, 12, 12, 16, 10],
            rows.Take(maxRows).Select(row => new object?[]
                { row.Code, row.Title, row.Department, row.Assignee, row.Status, row.Priority, row.Created, row.Due, row.Completed, row.Progress / 100m }));
        if (rows.Count > maxRows)
        {
            var note = tasks.Cell(maxRows + 3, 1);
            Put(note, $"Chỉ gồm {maxRows} công việc mới nhất. Hãy chọn khoảng thời gian ngắn hơn hoặc một phòng ban.");
            note.Style.Font.SetBold();
        }

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static object?[] Cells(TaskReportFigures f) => [f.Created, f.Completed, f.OnTime, f.Late, f.NoDeadline, Rate(f), f.Open, f.Overdue];
    private static decimal? Rate(TaskReportFigures f) => f.OnTimeRate / 100m;

    private static void Lines(IXLWorksheet sheet, int first, (string Label, object? Value)[] lines)
    {
        for (var i = 0; i < lines.Length; i++)
        {
            Put(sheet.Cell(first + i, 1), lines[i].Label);
            Put(sheet.Cell(first + i, 2), lines[i].Value ?? "Chưa có");
        }
    }

    private static IXLWorksheet Table(XLWorkbook workbook, string name, string[] headers, double[] widths, IEnumerable<object?[]> rows)
    {
        var sheet = workbook.AddWorksheet(name);
        for (var column = 0; column < headers.Length; column++)
        {
            Put(sheet.Cell(1, column + 1), headers[column]);
            sheet.Column(column + 1).Width = widths[column];
        }
        var header = sheet.Range(1, 1, 1, headers.Length);
        header.Style.Font.SetBold().Font.SetFontColor(XLColor.White).Fill.SetBackgroundColor(XLColor.FromHtml("#2563EB"));
        var line = 1;
        foreach (var row in rows)
        {
            line++;
            for (var column = 0; column < row.Length; column++) Put(sheet.Cell(line, column + 1), row[column]);
        }
        sheet.SheetView.FreezeRows(1);
        sheet.Range(1, 1, line, headers.Length).SetAutoFilter();
        return sheet;
    }

    // Text is always stored as text: a title such as "=1+1" must not become a formula.
    private static void Put(IXLCell cell, object? value)
    {
        switch (value)
        {
            case null: break;
            case string text: cell.SetValue(text); break;
            case int number: cell.SetValue(number); break;
            case decimal share: cell.SetValue(share).Style.NumberFormat.SetFormat("0%"); break;
            case DateOnly day: cell.SetValue(day.ToDateTime(TimeOnly.MinValue)).Style.DateFormat.SetFormat(DateFormat); break;
            default: throw new ArgumentException($"Unsupported cell value {value.GetType()}.", nameof(value));
        }
    }
}