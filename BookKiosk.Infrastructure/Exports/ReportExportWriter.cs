using System.Globalization;
using System.Text;
using BookKiosk.Application.DTOs.Reports;
using ClosedXML.Excel;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace BookKiosk.Infrastructure.Exports;

public sealed class ReportExportWriter : IReportExportWriter
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    private static readonly Dictionary<string, string> SectionLabels = new()
    {
        ["overview"] = "Tổng quan", ["sales"] = "Bán hàng", ["products"] = "Sản phẩm",
        ["inventory"] = "Kho hàng", ["members"] = "Thành viên", ["promotions"] = "Khuyến mãi", ["hr"] = "Nhân sự"
    };
    private static readonly Dictionary<string, string> Labels = new()
    {
        ["revenue.net"] = "Doanh thu thực thu", ["sales.gross"] = "Doanh số gộp",
        ["discount.promotion"] = "Giảm giá khuyến mãi", ["points.used_value"] = "Giá trị điểm sử dụng",
        ["orders.paid"] = "Đơn đã thanh toán", ["books.sold"] = "Sách bán", ["orders.average_value"] = "Trung bình mỗi đơn",
        ["growth.revenue.percent"] = "Tăng trưởng doanh thu", ["product.discount"] = "Giảm trực tiếp sản phẩm",
        ["orders.with_product"] = "Đơn chứa sản phẩm", ["books.imported"] = "Sách nhập",
        ["inventory.import_value"] = "Giá trị nhập", ["inventory.receipts"] = "Phiếu nhập",
        ["inventory.stock"] = "Tồn kho hiện tại", ["inventory.available"] = "Tồn khả dụng",
        ["inventory.out_of_stock"] = "Hết hàng", ["inventory.low_stock"] = "Tồn thấp",
        ["inventory.estimated_value"] = "Giá trị tồn ước tính", ["members.new"] = "Thành viên mới",
        ["members.transacting"] = "Thành viên có giao dịch", ["members.orders"] = "Đơn thành viên",
        ["members.revenue"] = "Doanh thu thành viên", ["points.earned"] = "Điểm tích lũy",
        ["points.redeemed"] = "Điểm sử dụng", ["promotions.orders"] = "Đơn dùng khuyến mãi",
        ["promotions.discount"] = "Tổng tiền giảm", ["promotions.revenue"] = "Doanh thu đơn khuyến mãi",
        ["promotions.usage_rate"] = "Tỷ lệ sử dụng", ["hr.new_employees"] = "Nhân viên mới",
        ["hr.finalized_shifts"] = "Ca đã chốt", ["hr.worked_hours"] = "Giờ làm hợp lệ",
        ["hr.salary_paid"] = "Lương đã trả", ["hr.salary_work_period"] = "Lương theo kỳ công",
        ["hr.allowance_paid"] = "Phụ cấp", ["hr.deduction"] = "Khấu trừ", ["hr.orders"] = "Đơn phụ trách",
        ["hr.revenue"] = "Doanh thu phụ trách", ["orderCode"] = "Mã đơn", ["completedAtUtc"] = "Hoàn tất",
        ["netRevenue"] = "Thực thu", ["grossSales"] = "Doanh số", ["discount"] = "Giảm giá",
        ["pointsValue"] = "Điểm dùng", ["channel"] = "Kênh", ["payment"] = "Thanh toán",
        ["title"] = "Sách", ["barcode"] = "Mã vạch", ["status"] = "Trạng thái", ["categoryId"] = "Thể loại",
        ["stock"] = "Tồn kho", ["availableStock"] = "Khả dụng", ["estimatedValue"] = "Giá trị ước tính",
        ["member"] = "Thành viên", ["revenue"] = "Doanh thu", ["promotion"] = "Khuyến mãi",
        ["promotionType"] = "Loại", ["tier"] = "Mức", ["voucherCode"] = "Mã voucher",
        ["employee"] = "Nhân viên", ["payPeriod"] = "Kỳ công", ["netSalary"] = "Thực trả",
        ["allowance"] = "Phụ cấp", ["deduction"] = "Khấu trừ", ["paidAtUtc"] = "Ngày trả"
    };
    private static readonly HashSet<string> MoneyKeys =
    [
        "revenue.net", "sales.gross", "discount.promotion", "points.used_value", "orders.average_value", "product.discount",
        "inventory.import_value", "inventory.estimated_value", "members.revenue", "promotions.discount", "promotions.revenue",
        "hr.salary_paid", "hr.salary_work_period", "hr.allowance_paid", "hr.deduction", "hr.revenue", "netRevenue",
        "grossSales", "discount", "pointsValue", "estimatedValue", "revenue", "netSalary", "allowance", "deduction"
    ];

    public ReportExportWriter()
    {
        QuestPDF.Settings.License = LicenseType.Community;
        QuestPDF.Settings.ThrowOnMissingFontFamilies = false;
    }

    public ReportExportFileDto WriteCsv(string section, ResolvedReportPeriod period, ReportPeriodFilter filter, ReportDetailsDto details)
    {
        var columns = DetailColumns(details);
        using var stream = new MemoryStream();
        var preamble = Encoding.UTF8.GetPreamble();
        stream.Write(preamble);
        using (var writer = new StreamWriter(stream, new UTF8Encoding(false), 16 * 1024, leaveOpen: true))
        {
            writer.WriteLine(string.Join(',', columns.Select(column => Csv(Label(column)))));
            foreach (var row in details.Items)
                writer.WriteLine(string.Join(',', columns.Select(column => Csv(SafeText(row.Values.GetValueOrDefault(column))))));
        }
        return File(stream.ToArray(), "text/csv; charset=utf-8", section, "csv");
    }

    public ReportExportFileDto WriteExcel(string section, ResolvedReportPeriod period, ReportPeriodFilter filter, AnalyticsReportDto report)
    {
        using var workbook = new XLWorkbook();
        WriteSummarySheet(workbook.AddWorksheet("Tổng quan"), section, period, filter, report);
        WriteSeriesSheet(workbook.AddWorksheet("Dữ liệu biểu đồ"), report.Series);
        WriteRankingSheet(workbook.AddWorksheet("Top xếp hạng"), report.Rankings);
        WriteDetailsSheet(workbook.AddWorksheet("Chi tiết"), report.Details);
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return File(stream.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", section, "xlsx");
    }

    public ReportExportFileDto WritePdf(string section, ResolvedReportPeriod period, ReportPeriodFilter filter, AnalyticsReportDto report)
    {
        var columns = DetailColumns(report.Details);
        var document = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4.Landscape());
                page.Margin(24);
                page.DefaultTextStyle(style => style.FontFamily("Arial", "Tahoma", "Lato").FontSize(8));
                page.Content().PaddingVertical(10).Column(content =>
                {
                    content.Spacing(10);
                    content.Item().Text("BOOKKIOSK").Bold().FontSize(15).FontColor("#1D4ED8");
                    content.Item().Text($"Báo cáo {Section(section)}").Bold().FontSize(13);
                    content.Item().Text(PeriodText(period, filter)).FontColor(Colors.Grey.Darken1);
                    content.Item().Element(c => PdfMetrics(c, report.Summary));
                    if (report.Series.Count > 0) content.Item().Element(c => PdfSeries(c, report.Series, filter.Metric));
                    if (report.Rankings.Count > 0) content.Item().Element(c => PdfRankings(c, report.Rankings));
                    content.Item().Text("Dữ liệu chi tiết").Bold().FontSize(10);
                    content.Item().Element(c => PdfDetails(c, report.Details, columns));
                });
                page.Footer().AlignCenter().Text(text =>
                {
                    text.Span("Trang "); text.CurrentPageNumber(); text.Span(" / "); text.TotalPages();
                });
            });
        });
        using var stream = new MemoryStream();
        document.GeneratePdf(stream);
        return File(stream.ToArray(), "application/pdf", section, "pdf");
    }

    private static void WriteSummarySheet(IXLWorksheet sheet, string section, ResolvedReportPeriod period, ReportPeriodFilter filter, AnalyticsReportDto report)
    {
        sheet.Cell("A1").Value = $"Báo cáo {Section(section)}";
        sheet.Cell("A2").Value = PeriodText(period, filter);
        sheet.Cell("A4").Value = "Chỉ số"; sheet.Cell("B4").Value = "Giá trị"; sheet.Cell("C4").Value = "Đơn vị";
        var row = 5;
        foreach (var metric in report.Summary)
        {
            sheet.Cell(row, 1).Value = Label(metric.Key);
            if (metric.Value.HasValue) sheet.Cell(row, 2).Value = metric.Value.Value;
            sheet.Cell(row, 3).Value = metric.Unit;
            if (metric.Unit == "vnd") sheet.Cell(row, 2).Style.NumberFormat.Format = "#,##0 [$₫-vi-VN]";
            else if (metric.Unit == "percent") sheet.Cell(row, 2).Style.NumberFormat.Format = "0.0\"%\"";
            row++;
        }
        StyleSheet(sheet, 3, row - 1, "A4:C4");
    }

    private static void WriteSeriesSheet(IXLWorksheet sheet, IReadOnlyList<ReportSeriesPointDto> series)
    {
        var metrics = series.SelectMany(x => x.Metrics.Keys).Distinct().ToList();
        sheet.Cell(1, 1).Value = "Kỳ";
        for (var column = 0; column < metrics.Count; column++) sheet.Cell(1, column + 2).Value = Label(metrics[column]);
        for (var row = 0; row < series.Count; row++)
        {
            sheet.Cell(row + 2, 1).Value = SafeText(series[row].Label);
            for (var column = 0; column < metrics.Count; column++)
            {
                sheet.Cell(row + 2, column + 2).Value = series[row].Metrics.GetValueOrDefault(metrics[column]);
                if (MoneyKeys.Contains(metrics[column])) sheet.Cell(row + 2, column + 2).Style.NumberFormat.Format = "#,##0 [$₫-vi-VN]";
            }
        }
        StyleSheet(sheet, metrics.Count + 1, series.Count + 1, $"A1:{XLHelper.GetColumnLetterFromNumber(metrics.Count + 1)}1");
    }

    private static void WriteRankingSheet(IXLWorksheet sheet, IReadOnlyList<ReportRankingDto> rankings)
    {
        var metrics = rankings.SelectMany(x => x.Metrics.Keys).Distinct().ToList();
        sheet.Cell(1, 1).Value = "Hạng"; sheet.Cell(1, 2).Value = "Tên"; sheet.Cell(1, 3).Value = "Thông tin";
        for (var column = 0; column < metrics.Count; column++) sheet.Cell(1, column + 4).Value = Label(metrics[column]);
        for (var row = 0; row < rankings.Count; row++)
        {
            sheet.Cell(row + 2, 1).Value = row + 1; sheet.Cell(row + 2, 2).Value = SafeText(rankings[row].Label);
            sheet.Cell(row + 2, 3).Value = SafeText(rankings[row].SecondaryLabel);
            for (var column = 0; column < metrics.Count; column++) sheet.Cell(row + 2, column + 4).Value = rankings[row].Metrics.GetValueOrDefault(metrics[column]);
        }
        StyleSheet(sheet, metrics.Count + 3, rankings.Count + 1, $"A1:{XLHelper.GetColumnLetterFromNumber(metrics.Count + 3)}1");
    }

    private static void WriteDetailsSheet(IXLWorksheet sheet, ReportDetailsDto details)
    {
        var columns = DetailColumns(details);
        for (var column = 0; column < columns.Count; column++) sheet.Cell(1, column + 1).Value = Label(columns[column]);
        for (var row = 0; row < details.Items.Count; row++)
            for (var column = 0; column < columns.Count; column++)
                SetDetailCell(sheet.Cell(row + 2, column + 1), columns[column], details.Items[row].Values.GetValueOrDefault(columns[column]));
        StyleSheet(sheet, Math.Max(columns.Count, 1), details.Items.Count + 1, $"A1:{XLHelper.GetColumnLetterFromNumber(Math.Max(columns.Count, 1))}1");
    }

    private static void SetDetailCell(IXLCell cell, string key, string? value)
    {
        if (value != null && key.EndsWith("AtUtc", StringComparison.Ordinal) && DateTime.TryParse(value, Invariant, DateTimeStyles.RoundtripKind, out var date))
        {
            cell.Value = date.ToUniversalTime().AddHours(7); cell.Style.DateFormat.Format = "dd/MM/yyyy HH:mm"; return;
        }
        if (value != null && decimal.TryParse(value, NumberStyles.Number, Invariant, out var number) && (MoneyKeys.Contains(key) || key is "stock" or "availableStock" or "categoryId"))
        {
            cell.Value = number; cell.Style.NumberFormat.Format = MoneyKeys.Contains(key) ? "#,##0 [$₫-vi-VN]" : "#,##0"; return;
        }
        cell.Value = SafeText(value);
    }

    private static void StyleSheet(IXLWorksheet sheet, int columns, int rows, string headerRange)
    {
        sheet.ShowGridLines = false;
        sheet.Range(headerRange).Style.Fill.BackgroundColor = XLColor.FromHtml("#1D4ED8");
        sheet.Range(headerRange).Style.Font.FontColor = XLColor.White; sheet.Range(headerRange).Style.Font.Bold = true;
        var headerRow = sheet.Range(headerRange).RangeAddress.FirstAddress.RowNumber;
        if (rows > headerRow) sheet.Range(headerRow, 1, rows, columns).SetAutoFilter();
        sheet.SheetView.FreezeRows(headerRow); sheet.Columns(1, columns).AdjustToContents(8, 45);
    }

    private static void PdfMetrics(IContainer container, IReadOnlyList<ReportMetricDto> metrics)
    {
        container.Table(table =>
        {
            table.ColumnsDefinition(columns => { for (var i = 0; i < Math.Max(metrics.Count, 1); i++) columns.RelativeColumn(); });
            foreach (var metric in metrics)
                table.Cell().Border(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(5).Column(column =>
                {
                    column.Item().Text(Label(metric.Key)).FontColor(Colors.Grey.Darken1);
                    column.Item().Text(FormatMetric(metric.Value, metric.Unit)).Bold().FontSize(10);
                });
        });
    }

    private static void PdfSeries(IContainer container, IReadOnlyList<ReportSeriesPointDto> series, string? selectedMetric)
    {
        var metric = !string.IsNullOrWhiteSpace(selectedMetric) && series.Any(x => x.Metrics.ContainsKey(selectedMetric))
            ? selectedMetric : series.SelectMany(x => x.Metrics.Keys).FirstOrDefault();
        if (metric == null) return;
        container.Column(column =>
        {
            column.Item().Text($"Dữ liệu biểu đồ: {Label(metric)}").Bold().FontSize(10);
            column.Item().Table(table =>
            {
                table.ColumnsDefinition(columns => { columns.RelativeColumn(2); columns.RelativeColumn(); });
                PdfHeader(table, "Kỳ", Label(metric));
                foreach (var point in series) { PdfCell(table, point.Label); PdfCell(table, point.Metrics.GetValueOrDefault(metric).ToString("N0", CultureInfo.GetCultureInfo("vi-VN")), true); }
            });
        });
    }

    private static void PdfRankings(IContainer container, IReadOnlyList<ReportRankingDto> rankings)
    {
        container.Column(column =>
        {
            column.Item().Text("Top xếp hạng").Bold().FontSize(10);
            column.Item().Table(table =>
            {
                table.ColumnsDefinition(columns => { columns.ConstantColumn(30); columns.RelativeColumn(3); columns.RelativeColumn(2); });
                PdfHeader(table, "Hạng", "Tên", "Giá trị");
                for (var i = 0; i < rankings.Count; i++)
                {
                    PdfCell(table, (i + 1).ToString(), true); PdfCell(table, rankings[i].Label);
                    var value = rankings[i].Metrics.FirstOrDefault(); PdfCell(table, $"{Label(value.Key)}: {value.Value:N0}", true);
                }
            });
        });
    }

    private static void PdfDetails(IContainer container, ReportDetailsDto details, IReadOnlyList<string> columns)
    {
        if (columns.Count == 0) { container.Text("Không có dữ liệu chi tiết."); return; }
        container.Table(table =>
        {
            table.ColumnsDefinition(definition => { foreach (var _ in columns) definition.RelativeColumn(); });
            table.Header(header => { foreach (var column in columns) header.Cell().Background("#1D4ED8").Padding(3).Text(Label(column)).FontColor(Colors.White).Bold(); });
            foreach (var row in details.Items)
                foreach (var column in columns) PdfCell(table, DisplayDetail(column, row.Values.GetValueOrDefault(column)));
        });
    }

    private static void PdfHeader(TableDescriptor table, params string[] values)
    {
        foreach (var value in values) table.Cell().Background("#1D4ED8").Padding(3).Text(value).FontColor(Colors.White).Bold();
    }
    private static void PdfCell(TableDescriptor table, string? value, bool right = false)
    {
        var cell = table.Cell().BorderBottom(0.3f).BorderColor(Colors.Grey.Lighten2).Padding(3);
        if (right) cell.AlignRight().Text(value ?? string.Empty); else cell.Text(value ?? string.Empty);
    }

    private static string DisplayDetail(string key, string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "-";
        if (key.EndsWith("AtUtc", StringComparison.Ordinal) && DateTime.TryParse(value, Invariant, DateTimeStyles.RoundtripKind, out var date)) return date.ToUniversalTime().AddHours(7).ToString("dd/MM/yyyy HH:mm");
        if (MoneyKeys.Contains(key) && decimal.TryParse(value, NumberStyles.Number, Invariant, out var amount)) return $"{amount:N0} đ";
        return value;
    }

    private static string FormatMetric(decimal? value, string unit) => value == null ? "N/A" : unit switch
    {
        "vnd" => $"{value:N0} đ", "percent" => $"{value:N1}%", "hour" => $"{value:N2} giờ",
        "book" => $"{value:N0} cuốn", "point" => $"{value:N0} điểm", _ => $"{value:N0}"
    };
    private static List<string> DetailColumns(ReportDetailsDto details) => details.Items.SelectMany(item => item.Values.Keys).Distinct().ToList();
    private static string Label(string key) => Labels.GetValueOrDefault(key, key);
    private static string Section(string section) => SectionLabels.GetValueOrDefault(section, section);
    private static string PeriodText(ResolvedReportPeriod period, ReportPeriodFilter filter) =>
        $"Kỳ {period.FromUtc.AddHours(7):dd/MM/yyyy} - {period.ToUtcExclusive.AddHours(7).AddTicks(-1):dd/MM/yyyy}; nhóm theo {period.GroupBy}; chỉ số {Label(filter.Metric ?? "revenue.net")}";
    private static string SafeText(string? value)
    {
        var text = value ?? string.Empty;
        var trimmed = text.TrimStart();
        return trimmed.Length > 0 && "=+-@".Contains(trimmed[0]) ? $"'{text}" : text;
    }
    private static string Csv(string? value) => $"\"{(value ?? string.Empty).Replace("\"", "\"\"")}\"";
    private static ReportExportFileDto File(byte[] bytes, string contentType, string section, string extension) => new()
    {
        Content = bytes, ContentType = contentType,
        FileName = $"bookkiosk-{section}-{DateTime.UtcNow.AddHours(7):yyyyMMdd-HHmmss}.{extension}"
    };
}
