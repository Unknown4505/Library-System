using BookKiosk.Application.DTOs.Users;
using BookKiosk.CMS.Services;
using BookKiosk.CMS.Models.Common;
using BookKiosk.CMS.ViewModels.Users;
using BookKiosk.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BookKiosk.CMS.Controllers;

[Authorize(Roles = "Admin")]
[Route("Users")]
public class UsersController : Controller
{
    private readonly ICmsApiClient _apiClient;
    private readonly IConfiguration _configuration;

    public UsersController(ICmsApiClient apiClient, IConfiguration configuration)
    {
        _apiClient = apiClient;
        _configuration = configuration;
    }

    [HttpGet("")]
    [HttpGet("Index")]
    public async Task<IActionResult> Index(string? search = null, string? role = null, bool? isActive = null, int page = 1)
    {
        return View(await LoadIndexAsync(search, role, isActive, page));
    }

    private async Task<UserManagementViewModel> LoadIndexAsync(string? search, string? role, bool? isActive, int page)
    {
        page = Math.Max(page, 1);
        var listTask = IPagination.LoadAsync(page,
            requested => _apiClient.GetUsersAsync(requested, IPagination.ListPageSize, search, role, isActive));
        var totalTask = _apiClient.GetUsersAsync(1, 1);
        var adminTask = _apiClient.GetUsersAsync(1, 1, role: "Admin");
        var managerTask = _apiClient.GetUsersAsync(1, 1, role: "Manager");
        var staffTask = _apiClient.GetUsersAsync(1, 1, role: "Staff");
        await Task.WhenAll(listTask, totalTask, adminTask, managerTask, staffTask);

        var list = await listTask;
        var viewModel = new UserManagementViewModel
        {
            UseMockApi = _configuration.GetValue<bool>("Cms:UseMockApi"),
            IsBackendAvailable = list.Success && list.Data != null,
            SearchKeyword = search?.Trim(),
            SelectedRole = role?.Trim(),
            SelectedStatus = isActive,
            Users = list.Data ?? new(),
            TotalUsers = (await totalTask).Data?.TotalCount ?? 0,
            AdminCount = (await adminTask).Data?.TotalCount ?? 0,
            ManagerCount = (await managerTask).Data?.TotalCount ?? 0,
            StaffCount = (await staffTask).Data?.TotalCount ?? 0,
            StatusMessage = list.Success ? string.Empty : list.Message ?? "Không thể tải danh sách tài khoản."
        };

        return viewModel;
    }

    [HttpPost("Create")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(CreateUserDto dto, string confirmPassword)
    {
        if (!System.Text.RegularExpressions.Regex.IsMatch(dto.Password ?? string.Empty, @"^(?=.*[a-z])(?=.*[A-Z])(?=.*\d).{8,}$"))
            ModelState.AddModelError(nameof(dto.Password), "Mật khẩu phải có tối thiểu 8 ký tự, gồm chữ hoa, chữ thường và chữ số.");
        if (!string.Equals(dto.Password, confirmPassword, StringComparison.Ordinal))
            ModelState.AddModelError(nameof(confirmPassword), "Mật khẩu xác nhận không khớp.");
        if (!ModelState.IsValid)
            return await RedisplayAsync("create", null, dto.Username, dto.FullName, dto.Role.ToString());

        var result = await _apiClient.CreateUserAsync(dto);
        if (!result.Success)
        {
            AddApiErrors(result, "Không thể tạo tài khoản.");
            return await RedisplayAsync("create", null, dto.Username, dto.FullName, dto.Role.ToString());
        }
        TempData["Success"] = "Đã tạo tài khoản.";
        return ReturnToList();
    }

    [HttpPost("Edit")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, string fullName, UserRole role)
    {
        var dto = new UpdateUserDto { FullName = fullName?.Trim() ?? string.Empty, Role = role };
        if (!TryValidateModel(dto))
            return await RedisplayAsync("edit", id, string.Empty, fullName ?? string.Empty, role.ToString());

        var result = await _apiClient.UpdateUserAsync(id, dto);
        if (!result.Success)
        {
            AddApiErrors(result, "Không thể cập nhật tài khoản.");
            return await RedisplayAsync("edit", id, string.Empty, fullName ?? string.Empty, role.ToString());
        }
        TempData["Success"] = "Đã cập nhật tài khoản.";
        return ReturnToList();
    }

    [HttpPost("Status")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Status(int id, bool isActive)
    {
        SetResultMessage(await _apiClient.UpdateUserStatusAsync(id, isActive),
            isActive ? "Đã kích hoạt tài khoản." : "Đã vô hiệu hóa tài khoản.");
        return ReturnToList();
    }

    [HttpPost("ResetPassword")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ResetPassword(int id, string newPassword, string confirmPassword)
    {
        if (string.IsNullOrWhiteSpace(newPassword) || newPassword.Length < 8)
            ModelState.AddModelError(nameof(newPassword), "Mật khẩu mới phải có tối thiểu 8 ký tự.");
        else if (!System.Text.RegularExpressions.Regex.IsMatch(newPassword, @"^(?=.*[a-z])(?=.*[A-Z])(?=.*\d).{8,}$"))
            ModelState.AddModelError(nameof(newPassword), "Mật khẩu mới phải bao gồm ít nhất một chữ hoa, một chữ thường và một chữ số.");

        if (!string.Equals(newPassword, confirmPassword, StringComparison.Ordinal))
            ModelState.AddModelError(nameof(confirmPassword), "Mật khẩu xác nhận không khớp.");
        if (!ModelState.IsValid)
            return await RedisplayAsync("password", id, string.Empty, string.Empty, "Staff");

        var result = await _apiClient.ResetUserPasswordAsync(id, newPassword);
        if (!result.Success)
        {
            AddApiErrors(result, "Không thể đặt lại mật khẩu.");
            return await RedisplayAsync("password", id, string.Empty, string.Empty, "Staff");
        }
        TempData["Success"] = "Đã đặt lại mật khẩu.";
        return ReturnToList();
    }

    private async Task<IActionResult> RedisplayAsync(string activeForm, int? userId, string username,
        string fullName, string role)
    {
        var query = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(Request.Query["listQuery"].ToString());
        var search = query.TryGetValue("search", out var searchValue) ? searchValue.ToString() : null;
        var selectedRole = query.TryGetValue("role", out var roleValue) ? roleValue.ToString() : null;
        bool? isActive = query.TryGetValue("isActive", out var activeValue) && bool.TryParse(activeValue, out var active)
            ? active : null;
        var page = query.TryGetValue("page", out var pageValue) && int.TryParse(pageValue, out var requestedPage)
            ? Math.Max(1, requestedPage) : 1;
        var vm = await LoadIndexAsync(search, selectedRole, isActive, page);
        vm.ActiveForm = activeForm;
        vm.ActiveUserId = userId;
        vm.FormUsername = username;
        vm.FormFullName = fullName;
        vm.FormRole = role;
        vm.ListReturnUrl = "/Users" + Request.Query["listQuery"].ToString();
        ViewData["PaginationPath"] = "/Users";
        ViewData["PaginationQueryString"] = Request.Query["listQuery"].ToString();
        return View("Index", vm);
    }

    private void AddApiErrors<T>(ApiResult<T> result, string fallback)
    {
        foreach (var field in result.FieldErrors)
            foreach (var error in field.Value) ModelState.AddModelError(field.Key, error);
        ModelState.AddModelError(string.Empty, result.Message ?? fallback);
    }

    private void SetResultMessage<T>(BookKiosk.CMS.Models.Common.ApiResult<T> result, string successMessage)
    {
        TempData[result.Success ? "Success" : "Error"] =
            result.Success ? successMessage : result.Message ?? "Thao tác không thành công.";
    }

    private IActionResult ReturnToList()
    {
        var query = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(Request.Query["listQuery"].ToString());
        var values = new Microsoft.AspNetCore.Routing.RouteValueDictionary();
        foreach (var key in new[] { "page", "search", "role", "isActive" })
            if (query.TryGetValue(key, out var value))
                values[key] = value.ToString();
        return RedirectToAction(nameof(Index), values);
    }
}
