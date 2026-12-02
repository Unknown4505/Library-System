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
}

public class ReportService : IReportService
{
    private readonly IReportRepository _reportRepository;

    public ReportService(IReportRepository reportRepository)
    {
        _reportRepository = reportRepository;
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
