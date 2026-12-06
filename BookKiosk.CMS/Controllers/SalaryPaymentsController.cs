using System.Text.Json;
using BookKiosk.CMS.Services;
using BookKiosk.CMS.ViewModels.HR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;

namespace BookKiosk.CMS.Controllers;

[Authorize(Roles = "Admin,Manager,Staff")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class SalaryPaymentsController(IConfiguration configuration, HumanResourcesApi api) : Controller
{
    private bool IsMock => configuration.GetValue<bool>("Cms:UseMockApi");
    private bool IsAdmin => User.IsInRole("Admin");

    [HttpGet("/SalaryPayments")]
    public IActionResult Index() => View(new SalaryPaymentsPageViewModel { IsLive = !IsMock, IsAdmin = IsAdmin, Mode = "list" });

    [HttpGet("/SalaryPayments/Create"), Authorize(Roles = "Admin")]
    public IActionResult CreatePage(string? returnUrl = null) => View("Create", new SalaryPaymentsPageViewModel
    {
        IsLive = !IsMock, IsAdmin = true, Mode = "create", ReturnUrl = SafeReturnUrl(returnUrl)
    });

    [HttpGet("/SalaryPayments/Edit/{id:int:min(1)}"), Authorize(Roles = "Admin")]
    public IActionResult EditPage(int id, string? returnUrl = null) => View("Edit", new SalaryPaymentsPageViewModel
    {
        IsLive = !IsMock, IsAdmin = true, Mode = "edit", SalaryPaymentId = id, ReturnUrl = SafeReturnUrl(returnUrl)
    });

    [HttpGet("/SalaryPayments/Data/{id:int?}")]
    public async Task<IActionResult> Data(int? id, CancellationToken cancellationToken)
    {
        if (IsMock) return NotFound();
        if (id is <= 0) return BadRequest();
        if (!IsAdmin)
        {
            if (id.HasValue) return Forbid();
            return Forward(await api.GetSalaryPaymentsAsync(PagedRoute("/api/management/search/salary/me",
                "keyword", "payMonth", "payYear", "netSalaryMin", "netSalaryMax", "paidFrom", "paidTo"), cancellationToken));
        }
        var route = id.HasValue ? $"/api/salary-payments/{id.Value}" : PagedRoute("/api/management/search/salary",
            "keyword", "employeeId", "employmentType", "payMonth", "payYear", "status", "netSalaryMin", "netSalaryMax", "paidFrom", "paidTo");
        return Forward(await api.GetSalaryPaymentsAsync(route, cancellationToken));
    }

    [HttpPost("/SalaryPayments/Create"), Authorize(Roles = "Admin")]
    [ValidateAntiForgeryToken, RequestSizeLimit(131072)]
    public async Task<IActionResult> Create([FromBody] JsonElement? body, CancellationToken cancellationToken) =>
        IsMock ? NotFound() : Forward(await api.WriteSalaryPaymentAsync(HttpMethod.Post, "/api/salary-payments", body, cancellationToken));

    [HttpPost("/SalaryPayments/Edit/{id:int}"), Authorize(Roles = "Admin")]
    [ValidateAntiForgeryToken, RequestSizeLimit(131072)]
    public async Task<IActionResult> Edit(int id, [FromBody] JsonElement? body, CancellationToken cancellationToken) =>
        id <= 0 || IsMock ? (IActionResult)BadRequest() : Forward(await api.WriteSalaryPaymentAsync(HttpMethod.Put, $"/api/salary-payments/{id}", body, cancellationToken));

    [HttpPost("/SalaryPayments/Pay/{id:int}"), Authorize(Roles = "Admin")]
    [ValidateAntiForgeryToken, RequestSizeLimit(32768)]
    public async Task<IActionResult> Pay(int id, [FromBody] JsonElement? body, CancellationToken cancellationToken) =>
        id <= 0 || IsMock ? (IActionResult)BadRequest() : Forward(await api.WriteSalaryPaymentAsync(HttpMethod.Post, $"/api/salary-payments/{id}/pay", body, cancellationToken));

    private Dictionary<string, string?> AllowedQuery(params string[] keys) => keys
        .Where(Request.Query.ContainsKey).ToDictionary(key => key, key => (string?)Request.Query[key].ToString());
    private string PagedRoute(string path, params string[] filters)
    {
        var query = AllowedQuery(filters);
        query["page"] = int.TryParse(Request.Query["page"], out var page) ? Math.Max(1, page).ToString() : "1";
        query["pageSize"] = "10";
        return QueryHelpers.AddQueryString(path, query);
    }
    private IActionResult Forward(HumanResourcesApiResult result) =>
        StatusCode(result.Status, new { data = result.Data, message = result.Error, fieldErrors = result.FieldErrors });
    private string SafeReturnUrl(string? returnUrl) =>
        !string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl) ? returnUrl : "/SalaryPayments";
}
