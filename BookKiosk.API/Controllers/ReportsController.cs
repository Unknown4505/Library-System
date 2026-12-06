using BookKiosk.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using BookKiosk.Application.DTOs.Reports;

namespace BookKiosk.API.Controllers;

[Route("api/[controller]")]
[ApiController]
[Authorize(Roles = "Admin")]
public class ReportsController : ControllerBase
{
    private readonly IReportService _reportService;

    public ReportsController(IReportService reportService)
    {
        _reportService = reportService;
    }

    [HttpGet("revenue")]
    public async Task<IActionResult> GetRevenueByMonth([FromQuery] int year)
    {
        return Ok(await _reportService.GetRevenueByMonthAsync(year));
    }

    [HttpGet("top-books")]
    public async Task<IActionResult> GetTopSellingBooks([FromQuery] int top = 10)
    {
        return Ok(await _reportService.GetTopSellingBooksAsync(top));
    }

    [HttpGet("overview")]
    public Task<IActionResult> GetOverview([FromQuery] ReportPeriodFilter filter) => Analytics("overview", filter);

    [HttpGet("sales")]
    public Task<IActionResult> GetSales([FromQuery] ReportPeriodFilter filter) => Analytics("sales", filter);

    [HttpGet("products")]
    public Task<IActionResult> GetProducts([FromQuery] ReportPeriodFilter filter) => Analytics("products", filter);

    [HttpGet("products/{bookId:int}")]
    public Task<IActionResult> GetProduct(int bookId, [FromQuery] ReportPeriodFilter filter) => Analytics("products", filter, bookId);

    [HttpGet("inventory")]
    public Task<IActionResult> GetInventory([FromQuery] ReportPeriodFilter filter) => Analytics("inventory", filter);

    [HttpGet("members")]
    public Task<IActionResult> GetMembers([FromQuery] ReportPeriodFilter filter) => Analytics("members", filter);

    [HttpGet("promotions")]
    public Task<IActionResult> GetPromotions([FromQuery] ReportPeriodFilter filter) => Analytics("promotions", filter);

    [HttpGet("hr")]
    public Task<IActionResult> GetHr([FromQuery] ReportPeriodFilter filter) => Analytics("hr", filter);

    [HttpGet("{section}/export/{format}")]
    public async Task<IActionResult> Export(string section, string format, [FromQuery] ReportPeriodFilter filter)
    {
        var response = await _reportService.ExportAsync(section, format, filter);
        return response.Success && response.Data != null
            ? File(response.Data.Content, response.Data.ContentType, response.Data.FileName)
            : BadRequest(response);
    }

    private async Task<IActionResult> Analytics(string section, ReportPeriodFilter filter, int? routeBookId = null)
    {
        var response = await _reportService.GetAnalyticsAsync(section, filter, routeBookId);
        return response.Success ? Ok(response) : BadRequest(response);
    }
}
