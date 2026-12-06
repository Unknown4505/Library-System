using BookKiosk.Application.DTOs.Common;
using BookKiosk.Application.Interfaces.Repositories;
using BookKiosk.Application.DTOs.Reports;
using System.Threading.Tasks;

namespace BookKiosk.Application.Services;

public interface IReportService
{
    Task<ApiResponseDto<object>> GetRevenueByMonthAsync(int year);
    Task<ApiResponseDto<object>> GetTopSellingBooksAsync(int top);
    Task<ApiResponseDto<AnalyticsReportDto>> GetAnalyticsAsync(string section, ReportPeriodFilter filter, int? routeBookId = null);
    Task<ApiResponseDto<ReportExportFileDto>> ExportAsync(string section, string format, ReportPeriodFilter filter, int? routeBookId = null);
}

public class ReportService : IReportService
{
    private readonly IReportRepository _reportRepository;
    private readonly IReportExportWriter? _exportWriter;

    public ReportService(IReportRepository reportRepository, IReportExportWriter? exportWriter = null)
    {
        _reportRepository = reportRepository;
        _exportWriter = exportWriter;
    }

    public async Task<ApiResponseDto<object>> GetRevenueByMonthAsync(int year)
    {
        if (year <= 0) year = System.DateTime.Now.Year;
        var result = await _reportRepository.GetRevenueByMonthAsync(year);
        return ApiResponseDto<object>.Ok(new { Year = year, Data = result });
    }

    public async Task<ApiResponseDto<object>> GetTopSellingBooksAsync(int top)
    {
        var result = await _reportRepository.GetTopSellingBooksAsync(top);
        return ApiResponseDto<object>.Ok(result);
    }

    public async Task<ApiResponseDto<AnalyticsReportDto>> GetAnalyticsAsync(string section, ReportPeriodFilter filter, int? routeBookId = null)
    {
        var supported = new[] { "overview", "sales", "products", "inventory", "members", "promotions", "hr" };
        section = section?.Trim().ToLowerInvariant() ?? string.Empty;
        if (!supported.Contains(section))
            return ApiResponseDto<AnalyticsReportDto>.Error("INVALID_REPORT", "Nhóm báo cáo không hợp lệ.");
        if (!ReportPeriodResolver.TryResolve(filter, out var period, out var error))
            return ApiResponseDto<AnalyticsReportDto>.Error("INVALID_PERIOD", error);
        if (routeBookId is <= 0 || filter.BookId is <= 0 || filter.CategoryId is <= 0 || filter.SupplierId is <= 0 || filter.EmployeeId is <= 0)
            return ApiResponseDto<AnalyticsReportDto>.Error("INVALID_FILTER", "ID bộ lọc phải lớn hơn 0.");
        if (!HasValidDimensions(section, filter, routeBookId))
            return ApiResponseDto<AnalyticsReportDto>.Error("INVALID_FILTER", "Bộ lọc không được hỗ trợ cho nhóm báo cáo đã chọn.");

        var result = await _reportRepository.GetAnalyticsAsync(section, period, filter, routeBookId);
        result.Period = ReportPeriodResolver.ToDto(period);
        return ApiResponseDto<AnalyticsReportDto>.Ok(result);
    }

    public async Task<ApiResponseDto<ReportExportFileDto>> ExportAsync(
        string section, string format, ReportPeriodFilter filter, int? routeBookId = null)
    {
        if (_exportWriter == null)
            return ApiResponseDto<ReportExportFileDto>.Error("EXPORT_UNAVAILABLE", "Dịch vụ xuất báo cáo chưa được cấu hình.");

        format = format?.Trim().ToLowerInvariant() ?? string.Empty;
        if (format is not ("csv" or "excel" or "pdf"))
            return ApiResponseDto<ReportExportFileDto>.Error("INVALID_FORMAT", "Định dạng xuất báo cáo không hợp lệ.");

        var snapshot = CopyFilter(filter);
        snapshot.Page = 1;
        snapshot.PageSize = 10;
        section = section?.Trim().ToLowerInvariant() ?? string.Empty;
        var validation = Validate(section, snapshot, routeBookId);
        if (validation != null) return ApiResponseDto<ReportExportFileDto>.Error(validation.Value.Code, validation.Value.Message);

        ReportPeriodResolver.TryResolve(snapshot, out var period, out _);
        var details = await _reportRepository.GetAnalyticsExportDetailsAsync(section, period, snapshot, routeBookId);
        if (format == "csv")
            return ApiResponseDto<ReportExportFileDto>.Ok(_exportWriter.WriteCsv(section, period, snapshot, details));

        var report = await _reportRepository.GetAnalyticsAsync(section, period, snapshot, routeBookId, includeDetails: false);
        report.Period = ReportPeriodResolver.ToDto(period);
        report.Details = details;
        var file = format == "excel"
            ? _exportWriter.WriteExcel(section, period, snapshot, report)
            : _exportWriter.WritePdf(section, period, snapshot, report);
        return ApiResponseDto<ReportExportFileDto>.Ok(file);
    }

    private static (string Code, string Message)? Validate(string section, ReportPeriodFilter filter, int? routeBookId)
    {
        var supported = new[] { "overview", "sales", "products", "inventory", "members", "promotions", "hr" };
        if (!supported.Contains(section)) return ("INVALID_REPORT", "Nhóm báo cáo không hợp lệ.");
        if (!ReportPeriodResolver.TryResolve(filter, out _, out var error)) return ("INVALID_PERIOD", error);
        if (routeBookId is <= 0 || filter.BookId is <= 0 || filter.CategoryId is <= 0 || filter.SupplierId is <= 0 || filter.EmployeeId is <= 0)
            return ("INVALID_FILTER", "ID bộ lọc phải lớn hơn 0.");
        if (!HasValidDimensions(section, filter, routeBookId))
            return ("INVALID_FILTER", "Bộ lọc không được hỗ trợ cho nhóm báo cáo đã chọn.");
        return null;
    }

    private static ReportPeriodFilter CopyFilter(ReportPeriodFilter source) => new()
    {
        Period = source.Period, Year = source.Year, Month = source.Month, Quarter = source.Quarter,
        GroupBy = source.GroupBy, Metric = source.Metric, BookId = source.BookId, CategoryId = source.CategoryId,
        SupplierId = source.SupplierId, SaleChannel = source.SaleChannel, PaymentMethod = source.PaymentMethod,
        EmployeeId = source.EmployeeId, Keyword = source.Keyword, Page = source.Page, PageSize = source.PageSize
    };

    private static bool HasValidDimensions(string section, ReportPeriodFilter filter, int? routeBookId)
    {
        var hasBook = routeBookId.HasValue || filter.BookId.HasValue;
        var hasCategory = filter.CategoryId.HasValue;
        var hasSupplier = filter.SupplierId.HasValue;
        var hasChannel = filter.SaleChannel.HasValue;
        var hasPayment = filter.PaymentMethod.HasValue;
        var hasEmployee = filter.EmployeeId.HasValue;
        var hasKeyword = !string.IsNullOrWhiteSpace(filter.Keyword);

        return section switch
        {
            "overview" or "sales" => !hasSupplier && !hasKeyword && !routeBookId.HasValue,
            "products" => !hasSupplier && !hasEmployee,
            "inventory" => !hasBook && !hasCategory && !hasChannel && !hasPayment && !hasEmployee && !hasKeyword,
            "members" or "promotions" => !hasBook && !hasCategory && !hasSupplier && !hasChannel && !hasPayment && !hasEmployee && !hasKeyword,
            "hr" => !hasBook && !hasCategory && !hasSupplier && !hasChannel && !hasPayment && !hasKeyword && !routeBookId.HasValue,
            _ => false
        };
    }
}
