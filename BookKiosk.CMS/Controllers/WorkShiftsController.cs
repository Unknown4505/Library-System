using System.Text.Json;
using BookKiosk.CMS.Services;
using BookKiosk.CMS.ViewModels.HR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;

namespace BookKiosk.CMS.Controllers;

[Authorize(Roles = "Admin")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class WorkShiftsController(IConfiguration configuration, HumanResourcesApi api) : Controller
{
    private bool IsMock => configuration.GetValue<bool>("Cms:UseMockApi");

    [HttpGet("/WorkShifts")]
    public IActionResult Index() => View(new WorkShiftsPageViewModel { IsLive = !IsMock, Mode = "list" });

    [HttpGet("/WorkShifts/Create")]
    public IActionResult CreatePage(string? returnUrl = null) => View("Create", new WorkShiftsPageViewModel
    {
        IsLive = !IsMock, Mode = "create", ReturnUrl = SafeReturnUrl(returnUrl)
    });

    [HttpGet("/WorkShifts/Edit/{id:int:min(1)}")]
    public IActionResult EditPage(int id, string? returnUrl = null) => View("Edit", new WorkShiftsPageViewModel
    {
        IsLive = !IsMock, Mode = "edit", WorkShiftId = id, ReturnUrl = SafeReturnUrl(returnUrl)
    });

    [HttpGet("/WorkShifts/Data/{id:int?}")]
    public async Task<IActionResult> Data(int? id, CancellationToken cancellationToken)
    {
        if (IsMock) return NotFound();
        if (id is <= 0) return BadRequest();
        if (id.HasValue) return Forward(await api.GetWorkShiftByIdAsync(id.Value, cancellationToken));
        var route = PagedRoute("/api/management/search/work-shifts",
            "keyword", "fromDate", "toDate", "status", "employeeId", "kioskId", "assignmentActive");
        return Forward(await api.GetWorkShiftsAsync(route, cancellationToken));
    }

    [HttpGet("/WorkShifts/Kiosks")]
    public async Task<IActionResult> Kiosks(CancellationToken cancellationToken) =>
        IsMock ? NotFound() : Forward(await api.GetWorkShiftsAsync("/api/hr/kiosks", cancellationToken));

    [HttpPost("/WorkShifts/Create")]
    [ValidateAntiForgeryToken, RequestSizeLimit(131072)]
    public async Task<IActionResult> Create([FromBody] JsonElement? body, CancellationToken cancellationToken) =>
        IsMock ? NotFound() : Forward(await api.WriteWorkShiftAsync(HttpMethod.Post, "/api/work-shifts", body, cancellationToken));

    [HttpPost("/WorkShifts/Edit/{id:int}")]
    [ValidateAntiForgeryToken, RequestSizeLimit(131072)]
    public async Task<IActionResult> Edit(int id, [FromBody] JsonElement? body, CancellationToken cancellationToken) =>
        id <= 0 || IsMock ? (IActionResult)BadRequest() : Forward(await api.WriteWorkShiftAsync(HttpMethod.Put, $"/api/work-shifts/{id}", body, cancellationToken));

    [HttpPost("/WorkShifts/Assignments/{id:int}")]
    [ValidateAntiForgeryToken, RequestSizeLimit(131072)]
    public async Task<IActionResult> Assignments(int id, [FromBody] JsonElement? body, CancellationToken cancellationToken) =>
        id <= 0 || IsMock ? (IActionResult)BadRequest() : Forward(await api.WriteWorkShiftAsync(HttpMethod.Put, $"/api/work-shifts/{id}/assignments", body, cancellationToken));

    [HttpPost("/WorkShifts/Finalize/{id:int}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Finalize(int id, CancellationToken cancellationToken) =>
        id <= 0 || IsMock ? (IActionResult)BadRequest() : Forward(await api.WriteWorkShiftAsync(HttpMethod.Post, $"/api/work-shifts/{id}/finalize", null, cancellationToken));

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
        !string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl) ? returnUrl : "/WorkShifts";
}

