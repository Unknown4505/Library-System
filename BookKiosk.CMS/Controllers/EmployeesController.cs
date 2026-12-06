using System.Text.Json;
using BookKiosk.Application.DTOs.Users;
using BookKiosk.CMS.Models.HR;
using BookKiosk.CMS.Services;
using BookKiosk.CMS.ViewModels.HR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;

namespace BookKiosk.CMS.Controllers;

[Authorize(Roles = "Admin")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class EmployeesController(
    IConfiguration configuration,
    HumanResourcesApi api,
    ICmsApiClient cmsApi) : Controller
{
    private bool IsMock => configuration.GetValue<bool>("Cms:UseMockApi");

    [HttpGet("/Employees")]
    public IActionResult Index() => View(new EmployeesPageViewModel { IsLive = !IsMock, Mode = "list" });

    [HttpGet("/Employees/Create")]
    public IActionResult Create(string? returnUrl = null) => View(new EmployeesPageViewModel
    {
        IsLive = !IsMock,
        Mode = "create",
        ReturnUrl = SafeReturnUrl(returnUrl)
    });

    [HttpGet("/Employees/Edit/{id:int:min(1)}")]
    public IActionResult Edit(int id, string? returnUrl = null) => View(new EmployeesPageViewModel
    {
        IsLive = !IsMock,
        Mode = "edit",
        EmployeeId = id,
        ReturnUrl = SafeReturnUrl(returnUrl)
    });

    [HttpGet("/Employees/Data/{id:int?}")]
    public async Task<IActionResult> Data(int? id, CancellationToken cancellationToken)
    {
        if (IsMock) return NotFound();
        if (id is <= 0) return BadRequest();
        var route = id.HasValue ? $"/api/employees/{id.Value}" : PagedRoute("/api/employees", 10,
            "keyword", "employmentType", "isActive");
        return Forward(await api.GetEmployeesAsync(route, cancellationToken));
    }

    [HttpGet("/Employees/Lookup")]
    public async Task<IActionResult> Lookup(CancellationToken cancellationToken)
    {
        if (IsMock) return NotFound();
        return Forward(await api.GetEmployeesAsync(PagedRoute("/api/employees", 10, "keyword", "isActive"), cancellationToken));
    }

    [HttpGet("/Employees/Accounts")]
    public async Task<IActionResult> Accounts(CancellationToken cancellationToken)
    {
        if (IsMock) return NotFound();
        var route = PagedRoute("/api/employees/account-candidates", 10, "keyword", "currentEmployeeId");
        return Forward(await api.GetEmployeesAsync(route, cancellationToken));
    }

    [HttpPost("/Employees/Create")]
    [ValidateAntiForgeryToken, RequestSizeLimit(131072)]
    public async Task<IActionResult> Create([FromBody] JsonElement? body, CancellationToken cancellationToken) =>
        IsMock ? NotFound() : Forward(await api.WriteEmployeeAsync(HttpMethod.Post, "/api/employees", body, cancellationToken));

    [HttpPost("/Employees/Edit/{id:int}")]
    [ValidateAntiForgeryToken, RequestSizeLimit(131072)]
    public async Task<IActionResult> Edit(int id, [FromBody] JsonElement? body, CancellationToken cancellationToken) =>
        id <= 0 || IsMock ? (IActionResult)BadRequest() : Forward(await api.WriteEmployeeAsync(HttpMethod.Put, $"/api/employees/{id}", body, cancellationToken));

    [HttpPost("/Employees/Status/{id:int}")]
    [ValidateAntiForgeryToken, RequestSizeLimit(131072)]
    public async Task<IActionResult> Status(int id, [FromBody] JsonElement? body, CancellationToken cancellationToken) =>
        id <= 0 || IsMock ? (IActionResult)BadRequest() : Forward(await api.WriteEmployeeAsync(HttpMethod.Patch, $"/api/employees/{id}/status", body, cancellationToken));

    [HttpPost("/Employees/Accounts/Create")]
    [ValidateAntiForgeryToken, RequestSizeLimit(32768)]
    public async Task<IActionResult> CreateAccount([FromBody] CreateEmployeeAccountRequest request)
    {
        if (IsMock) return NotFound();
        if (!ModelState.IsValid)
        {
            var errors = ModelState.Where(item => item.Value?.Errors.Count > 0)
                .ToDictionary(item => ToCamelCase(item.Key),
                    item => item.Value!.Errors.Select(error => error.ErrorMessage).ToArray());
            return BadRequest(new { data = (object?)null, message = "Thông tin tài khoản không hợp lệ.", fieldErrors = errors });
        }

        var result = await cmsApi.CreateUserAsync(new CreateUserDto
        {
            Username = request.Username,
            FullName = request.FullName,
            Password = request.Password,
            Role = request.Role
        });
        return result.Success && result.Data != null
            ? StatusCode(StatusCodes.Status201Created, new { data = result.Data, message = "Đã tạo tài khoản. Tài khoản chưa được liên kết cho tới khi lưu hồ sơ nhân viên." })
            : StatusCode(result.StatusCode, new { data = (object?)null, message = result.Message ?? "Không thể tạo tài khoản." });
    }

    private Dictionary<string, string?> AllowedQuery(params string[] keys) => keys
        .Where(Request.Query.ContainsKey).ToDictionary(key => key, key => (string?)Request.Query[key].ToString());

    private string PagedRoute(string path, int pageSize, params string[] filters)
    {
        var query = AllowedQuery(filters);
        query["page"] = int.TryParse(Request.Query["page"], out var page) ? Math.Max(1, page).ToString() : "1";
        query["pageSize"] = pageSize.ToString();
        return QueryHelpers.AddQueryString(path, query);
    }

    private IActionResult Forward(HumanResourcesApiResult result) =>
        StatusCode(result.Status, new { data = result.Data, message = result.Error, fieldErrors = result.FieldErrors });

    private string SafeReturnUrl(string? returnUrl) =>
        !string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl) ? returnUrl : "/Employees";

    private static string ToCamelCase(string key) => string.IsNullOrEmpty(key)
        ? key
        : char.ToLowerInvariant(key[0]) + key[1..];
}

