namespace BookKiosk.CMS.Models.Reports;

public sealed class AnalyticsReportResponseDto
{
    public ReportPeriodModel Period { get; set; } = new();
    public List<ReportMetricModel> Summary { get; set; } = new();
    public List<ReportSeriesPointModel> Series { get; set; } = new();
    public List<ReportBreakdownModel> Breakdowns { get; set; } = new();
    public List<ReportRankingModel> Rankings { get; set; } = new();
    public ReportDetailsModel Details { get; set; } = new();
}

public sealed class ReportPeriodModel
{
    public string Period { get; set; } = string.Empty;
    public int Year { get; set; }
    public int? Month { get; set; }
    public int? Quarter { get; set; }
    public string GroupBy { get; set; } = string.Empty;
    public DateTime FromUtc { get; set; }
    public DateTime ToUtcExclusive { get; set; }
    public string TimeZone { get; set; } = string.Empty;
    public DateTime GeneratedAtUtc { get; set; }
    public bool IsInProgress { get; set; }
}

public sealed class ReportMetricModel { public string Key { get; set; } = string.Empty; public decimal? Value { get; set; } public string Unit { get; set; } = string.Empty; }
public sealed class ReportSeriesPointModel { public string BucketKey { get; set; } = string.Empty; public string Label { get; set; } = string.Empty; public Dictionary<string, decimal> Metrics { get; set; } = new(); }
public sealed class ReportBreakdownModel { public string Key { get; set; } = string.Empty; public string Label { get; set; } = string.Empty; public Dictionary<string, decimal> Metrics { get; set; } = new(); }
public sealed class ReportRankingModel { public string Id { get; set; } = string.Empty; public string Label { get; set; } = string.Empty; public string? SecondaryLabel { get; set; } public Dictionary<string, decimal> Metrics { get; set; } = new(); }
public sealed class ReportDetailRowModel { public string Id { get; set; } = string.Empty; public Dictionary<string, string?> Values { get; set; } = new(); }
public sealed class ReportDetailsModel { public List<ReportDetailRowModel> Items { get; set; } = new(); public int Page { get; set; } public int PageSize { get; set; } public int TotalCount { get; set; } public int TotalPages { get; set; } public bool HasNextPage { get; set; } public bool HasPreviousPage { get; set; } }
