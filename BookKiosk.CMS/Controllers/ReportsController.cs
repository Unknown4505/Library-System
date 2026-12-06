using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using BookKiosk.CMS.Services;

namespace BookKiosk.CMS.Controllers
{
    [Authorize(Roles = "Admin")]
    [Route("Reports")]
    public class ReportsController : Controller
    {
        private readonly IReportApi _reportApi;
        private readonly ILogger<ReportsController> _logger;

        public ReportsController(
            IReportApi reportApi,
            ILogger<ReportsController> logger)
        {
            _reportApi = reportApi;
            _logger = logger;
        }

        [HttpGet("")]
        [HttpGet("Index")]
        public IActionResult Index()
        {
            return View();
        }

        [HttpGet("Data")]
        public async Task<IActionResult> Data([FromQuery] string section = "overview")
        {
            var query = Microsoft.AspNetCore.WebUtilities.QueryHelpers.AddQueryString(string.Empty,
                Request.Query.Where(item => !string.Equals(item.Key, "section", StringComparison.OrdinalIgnoreCase))
                    .SelectMany(item => item.Value.Select(value => new KeyValuePair<string, string?>(item.Key, value))));
            var result = await _reportApi.GetAnalyticsAsync(section, query.TrimStart('?'));
            if (result.Success && result.Data != null) return Json(new { success = true, data = result.Data });
            _logger.LogWarning("Analytics {Section} unavailable: {Message} ({StatusCode})", section, result.Message, result.StatusCode);
            return StatusCode(result.StatusCode is >= 400 and <= 599 ? result.StatusCode : 503,
                new { success = false, message = result.Message ?? "Dữ liệu báo cáo không khả dụng." });
        }

        [HttpGet("Export/{format}")]
        public async Task<IActionResult> Export(string format, [FromQuery] string section = "overview")
        {
            var query = Microsoft.AspNetCore.WebUtilities.QueryHelpers.AddQueryString(string.Empty,
                Request.Query.Where(item => !string.Equals(item.Key, "section", StringComparison.OrdinalIgnoreCase))
                    .SelectMany(item => item.Value.Select(value => new KeyValuePair<string, string?>(item.Key, value))));
            var result = await _reportApi.ExportAsync(section, format, query.TrimStart('?'));
            if (result.Success && result.Data != null)
                return File(result.Data.Content, result.Data.ContentType, result.Data.FileName);

            _logger.LogWarning("Export {Section}/{Format} unavailable: {Message} ({StatusCode})", section, format, result.Message, result.StatusCode);
            return StatusCode(result.StatusCode is >= 400 and <= 599 ? result.StatusCode : 503,
                new { success = false, message = result.Message ?? "Không thể xuất báo cáo." });
        }
    }
}
