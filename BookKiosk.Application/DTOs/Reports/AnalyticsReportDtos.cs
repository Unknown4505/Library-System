namespace BookKiosk.Application.DTOs.Reports;

public sealed class ReportPeriodFilter
{
    public string Period { get; set; } = "year";
    public int Year { get; set; } = DateTime.UtcNow.Year;
    public int? Month { get; set; }
    public int? Quarter { get; set; }
    public string? GroupBy { get; set; }
    public string? Metric { get; set; }
    public int? BookId { get; set; }
    public int? CategoryId { get; set; }
    public int? SupplierId { get; set; }
    public int? SaleChannel { get; set; }
    public int? PaymentMethod { get; set; }
    public int? EmployeeId { get; set; }
    public string? Keyword { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 10;
}

public sealed class ResolvedReportPeriod
{
    public string Period { get; init; } = string.Empty;
    public int Year { get; init; }
    public int? Month { get; init; }
    public int? Quarter { get; init; }
    public string GroupBy { get; init; } = string.Empty;
    public DateTime FromUtc { get; init; }
    public DateTime ToUtcExclusive { get; init; }
    public DateTime PreviousFromUtc { get; init; }
    public DateTime PreviousToUtcExclusive { get; init; }
    public string TimeZone { get; init; } = "Asia/Ho_Chi_Minh";
    public bool IsInProgress { get; init; }
}

public sealed class ReportPeriodDto
{
    public string Period { get; set; } = string.Empty;
    public int Year { get; set; }
    public int? Month { get; set; }
    public int? Quarter { get; set; }
    public string GroupBy { get; set; } = string.Empty;
    public DateTime FromUtc { get; set; }
    public DateTime ToUtcExclusive { get; set; }
    public string TimeZone { get; set; } = "Asia/Ho_Chi_Minh";
    public DateTime GeneratedAtUtc { get; set; }
    public bool IsInProgress { get; set; }
}

public sealed class ReportMetricDto
{
    public string Key { get; set; } = string.Empty;
    public decimal? Value { get; set; }
    public string Unit { get; set; } = "count";
}

public sealed class ReportSeriesPointDto
{
    public string BucketKey { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public Dictionary<string, decimal> Metrics { get; set; } = new();
}

public sealed class ReportBreakdownDto
{
    public string Key { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public Dictionary<string, decimal> Metrics { get; set; } = new();
}

public sealed class ReportRankingDto
{
    public string Id { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public string? SecondaryLabel { get; set; }
    public Dictionary<string, decimal> Metrics { get; set; } = new();
}

public sealed class ReportDetailRowDto
{
    public string Id { get; set; } = string.Empty;
    public Dictionary<string, string?> Values { get; set; } = new();
}

public sealed class ReportDetailsDto
{
    public List<ReportDetailRowDto> Items { get; set; } = new();
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 10;
    public int TotalCount { get; set; }
    public int TotalPages => PageSize > 0 ? (int)Math.Ceiling((double)TotalCount / PageSize) : 0;
    public bool HasNextPage => Page < TotalPages;
    public bool HasPreviousPage => Page > 1 && TotalPages > 0;
}

public sealed class AnalyticsReportDto
{
    public ReportPeriodDto Period { get; set; } = new();
    public List<ReportMetricDto> Summary { get; set; } = new();
    public List<ReportSeriesPointDto> Series { get; set; } = new();
    public List<ReportBreakdownDto> Breakdowns { get; set; } = new();
    public List<ReportRankingDto> Rankings { get; set; } = new();
    public ReportDetailsDto Details { get; set; } = new();
}

public sealed class ReportExportFileDto
{
    public byte[] Content { get; init; } = [];
    public string ContentType { get; init; } = "application/octet-stream";
    public string FileName { get; init; } = string.Empty;
}

public interface IReportExportWriter
{
    ReportExportFileDto WriteCsv(string section, ResolvedReportPeriod period, ReportPeriodFilter filter, ReportDetailsDto details);
    ReportExportFileDto WriteExcel(string section, ResolvedReportPeriod period, ReportPeriodFilter filter, AnalyticsReportDto report);
    ReportExportFileDto WritePdf(string section, ResolvedReportPeriod period, ReportPeriodFilter filter, AnalyticsReportDto report);
}

public static class ReportPeriodResolver
{
    private static readonly TimeZoneInfo VietnamTimeZone = ResolveVietnamTimeZone();

    public static bool TryResolve(ReportPeriodFilter filter, out ResolvedReportPeriod resolved, out string error)
    {
        resolved = new ResolvedReportPeriod();
        error = string.Empty;
        var period = filter.Period?.Trim().ToLowerInvariant() ?? string.Empty;
        if (period is not ("month" or "quarter" or "year"))
        {
            error = "period chỉ nhận month, quarter hoặc year.";
            return false;
        }
        if (filter.Year is < 2000 or > 2100)
        {
            error = "year phải nằm trong khoảng 2000..2100.";
            return false;
        }
        if (filter.Page < 1 || filter.PageSize != 10)
        {
            error = "Bảng chi tiết dùng page >= 1 và pageSize cố định bằng 10.";
            return false;
        }
        if (filter.SaleChannel is not null and not (1 or 2) || filter.PaymentMethod is not null and not (1 or 2))
        {
            error = "saleChannel/paymentMethod không hợp lệ.";
            return false;
        }

        DateTime fromLocal;
        DateTime toLocal;
        string groupBy;
        if (period == "month")
        {
            if (filter.Month is < 1 or > 12 || filter.Quarter.HasValue || !string.IsNullOrWhiteSpace(filter.GroupBy))
            {
                error = "Kỳ tháng yêu cầu month=1..12 và không nhận quarter/groupBy.";
                return false;
            }
            fromLocal = new DateTime(filter.Year, filter.Month!.Value, 1);
            toLocal = fromLocal.AddMonths(1);
            groupBy = "day";
        }
        else if (period == "quarter")
        {
            if (filter.Quarter is < 1 or > 4 || filter.Month.HasValue || !string.IsNullOrWhiteSpace(filter.GroupBy))
            {
                error = "Kỳ quý yêu cầu quarter=1..4 và không nhận month/groupBy.";
                return false;
            }
            fromLocal = new DateTime(filter.Year, (filter.Quarter!.Value - 1) * 3 + 1, 1);
            toLocal = fromLocal.AddMonths(3);
            groupBy = "month";
        }
        else
        {
            if (filter.Month.HasValue || filter.Quarter.HasValue)
            {
                error = "Kỳ năm không nhận month hoặc quarter.";
                return false;
            }
            groupBy = string.IsNullOrWhiteSpace(filter.GroupBy) ? "month" : filter.GroupBy.Trim().ToLowerInvariant();
            if (groupBy is not ("month" or "quarter"))
            {
                error = "groupBy của kỳ năm chỉ nhận month hoặc quarter.";
                return false;
            }
            fromLocal = new DateTime(filter.Year, 1, 1);
            toLocal = fromLocal.AddYears(1);
        }

        var nowLocal = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, VietnamTimeZone);
        var inProgress = nowLocal >= fromLocal && nowLocal < toLocal;
        var previousFromLocal = period switch
        {
            "month" => fromLocal.AddMonths(-1),
            "quarter" => fromLocal.AddMonths(-3),
            _ => fromLocal.AddYears(-1)
        };
        var previousToLocal = period switch
        {
            "month" => previousFromLocal.AddMonths(1),
            "quarter" => previousFromLocal.AddMonths(3),
            _ => previousFromLocal.AddYears(1)
        };
        if (inProgress) previousToLocal = previousFromLocal.Add(nowLocal - fromLocal);

        resolved = new ResolvedReportPeriod
        {
            Period = period,
            Year = filter.Year,
            Month = filter.Month,
            Quarter = filter.Quarter,
            GroupBy = groupBy,
            FromUtc = ToUtc(fromLocal),
            ToUtcExclusive = ToUtc(toLocal),
            PreviousFromUtc = ToUtc(previousFromLocal),
            PreviousToUtcExclusive = ToUtc(previousToLocal),
            IsInProgress = inProgress
        };
        return true;
    }

    public static ReportPeriodDto ToDto(ResolvedReportPeriod period) => new()
    {
        Period = period.Period,
        Year = period.Year,
        Month = period.Month,
        Quarter = period.Quarter,
        GroupBy = period.GroupBy,
        FromUtc = period.FromUtc,
        ToUtcExclusive = period.ToUtcExclusive,
        TimeZone = period.TimeZone,
        GeneratedAtUtc = DateTime.UtcNow,
        IsInProgress = period.IsInProgress
    };

    private static DateTime ToUtc(DateTime local) => TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), VietnamTimeZone);

    private static TimeZoneInfo ResolveVietnamTimeZone()
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById("Asia/Ho_Chi_Minh"); }
        catch (TimeZoneNotFoundException) { return TimeZoneInfo.FindSystemTimeZoneById("SE Asia Standard Time"); }
    }
}
