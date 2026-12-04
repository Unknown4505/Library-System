using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using System.Text.Json;
using BookKiosk.CMS.Services;

namespace BookKiosk.CMS.Controllers;

[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class MiniHrController(IConfiguration configuration) : Controller
{
    private IActionResult RenderPage(string page)
    {
        ViewData["MiniHrLive"] = true;
        return View(page);
    }

    private bool IsMock => configuration.GetValue<bool>("Cms:UseMockApi");
    private static readonly string[] NoFilters = [];

    [HttpGet("/Employees")]
    [Authorize(Roles = "Admin")]
    public IActionResult Employees() => RenderPage(nameof(Employees));

    [HttpGet("/WorkShifts")]
    [Authorize(Roles = "Admin")]
    public IActionResult WorkShifts() => RenderPage(nameof(WorkShifts));

    [HttpGet("/SalaryPayments")]
    [Authorize(Roles = "Admin,Manager,Staff")]
    public IActionResult SalaryPayments() => RenderPage(nameof(SalaryPayments));

    [HttpGet("/MiniHr/Data/{resource}/{id:int?}")]
    [Authorize(Roles = "Admin,Manager,Staff")]
    public async Task<IActionResult> Read(string resource, int? id, [FromServices] MiniHrApi api, CancellationToken cancellationToken)
    {
        if (id is <= 0) return BadRequest();
        var (path, filters) = resource switch
        {
            "employees" => ("/api/employees", new[] { "keyword", "employmentType", "isActive", "page", "pageSize" }),
            // Separate lookup traffic so management lists cannot override the fixed size.
            "employee-options" => ("/api/employees", new[] { "keyword", "isActive", "page", "pageSize" }),
            "shifts" => ("/api/management/search/work-shifts", new[] { "keyword", "fromDate", "toDate", "status", "employeeId", "kioskId", "assignmentActive", "page", "pageSize" }),
            "kiosks" => ("/api/hr/kiosks", NoFilters),
            "salary" => ("/api/management/search/salary", new[] { "keyword", "employeeId", "employmentType", "payMonth", "payYear", "status", "netSalaryMin", "netSalaryMax", "paidFrom", "paidTo", "page", "pageSize" }),
            _ => ("", Array.Empty<string>())
        };
        if (path.Length == 0 || (id.HasValue && resource is "shifts" or "kiosks" or "employee-options")) return NotFound();

        if (!User.IsInRole("Admin"))
        {
            if (resource != "salary" || id.HasValue) return Forbid();
            var ownFilters = new[] { "keyword", "payMonth", "payYear", "netSalaryMin", "netSalaryMax", "paidFrom", "paidTo" };
            var ownQuery = ownFilters.Where(Request.Query.ContainsKey)
                .ToDictionary(key => key, key => (string?)Request.Query[key].ToString());
            ownQuery["page"] = int.TryParse(Request.Query["page"], out var ownPage) ? Math.Max(1, ownPage).ToString() : "1";
            ownQuery["pageSize"] = "10";
            return await Forward(api, HttpMethod.Get, QueryHelpers.AddQueryString("/api/management/search/salary/me", ownQuery), null, cancellationToken);
        }

        var query = filters.Where(Request.Query.ContainsKey)
            .ToDictionary(key => key, key => (string?)Request.Query[key].ToString());
        if (!id.HasValue && filters.Contains("page"))
        {
            query["page"] = int.TryParse(Request.Query["page"], out var page) ? Math.Max(1, page).ToString() : "1";
            query["pageSize"] = resource == "employee-options" ? "100" : "10";
        }
        var detailPath = resource switch { "shifts" => "/api/work-shifts", "salary" => "/api/salary-payments", _ => path };
        var route = id.HasValue ? $"{detailPath}/{id.Value}" : QueryHelpers.AddQueryString(path, query);
        return await Forward(api, HttpMethod.Get, route, null, cancellationToken);
    }

    [HttpPost("/MiniHr/Write/{resource}/{operation}/{id:int?}")]
    [Authorize(Roles = "Admin")]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(131072)]
    public async Task<IActionResult> Write(string resource, string operation, int? id, [FromBody] JsonElement? body,
        [FromServices] MiniHrApi api, CancellationToken cancellationToken)
    {
        if (IsMock) return StatusCode(501, new { data = (object?)null, message = "Mock Mini HR chỉ hỗ trợ đọc dữ liệu; chưa hỗ trợ mutation." });
        if (id is <= 0 || !ModelState.IsValid) return BadRequest();
        var (method, route) = (resource, operation, id.HasValue) switch
        {
            ("employees", "create", false) => (HttpMethod.Post, "/api/employees"),
            ("employees", "edit", true) => (HttpMethod.Put, $"/api/employees/{id}"),
            ("employees", "status", true) => (HttpMethod.Patch, $"/api/employees/{id}/status"),
            ("shifts", "create", false) => (HttpMethod.Post, "/api/work-shifts"),
            ("shifts", "edit", true) => (HttpMethod.Put, $"/api/work-shifts/{id}"),
            ("shifts", "assignments", true) => (HttpMethod.Put, $"/api/work-shifts/{id}/assignments"),
            ("shifts", "finalize", true) => (HttpMethod.Post, $"/api/work-shifts/{id}/finalize"),
            ("salary", "create", false) => (HttpMethod.Post, "/api/salary-payments"),
            ("salary", "edit", true) => (HttpMethod.Put, $"/api/salary-payments/{id}"),
            ("salary", "pay", true) => (HttpMethod.Post, $"/api/salary-payments/{id}/pay"),
            _ => (HttpMethod.Post, "")
        };
        if (route.Length == 0) return NotFound();
        return await Forward(api, method, route, operation is "finalize" ? null : body, cancellationToken);
    }

    private async Task<IActionResult> Forward(MiniHrApi api, HttpMethod method, string route, JsonElement? body, CancellationToken cancellationToken)
    {
        var (status, data, error) = await api.SendAsync(method, route, body, cancellationToken);
        return StatusCode(status, new { data, message = error });
    }
}
