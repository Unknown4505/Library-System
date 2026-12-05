using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using BookKiosk.CMS.Models.Catalog;
using BookKiosk.CMS.Services;
using BookKiosk.CMS.Helpers;
using BookKiosk.CMS.Models.Common;
using BookKiosk.CMS.ViewModels.Catalog;
using BookKiosk.Application.DTOs.Search;

namespace BookKiosk.CMS.Controllers
{
    [Authorize(Roles = "Admin")]
    [Route("[controller]")]
    [Route("Category")]
    public class CategoriesController : Controller
    {
        private readonly ICmsApiClient _apiClient;
        private readonly ILogger<CategoriesController> _logger;

        public CategoriesController(ICmsApiClient apiClient, ILogger<CategoriesController> logger)
        {
            _apiClient = apiClient;
            _logger = logger;
        }

        /// <summary>
        /// Danh sách danh mục thể loại sách (Admin và Staff đều có quyền xem)
        /// </summary>
        [HttpGet("")]
        [HttpGet("Index")]
        public async Task<IActionResult> Index(string? keyword = null, bool? isActive = null, bool? hasBooks = null,
            int? bookCountMin = null, int? bookCountMax = null, int page = 1, int pageSize = 10)
        {
            return View(await LoadListAsync(new CatalogSearchViewModel
            {
                Keyword = keyword?.Trim(), IsActive = isActive, HasBooks = hasBooks,
                BookCountMin = bookCountMin, BookCountMax = bookCountMax,
                Page = Math.Max(1, page), PageSize = IPagination.ListPageSize
            }));
        }

        /// <summary>
        /// Tạo danh mục mới (Chỉ dành cho Admin)
        /// </summary>
        [HttpPost("Create")]
        [Authorize(Roles = "Admin")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(CreateCategoryDto dto, string? returnUrl = null)
        {
            if (string.IsNullOrWhiteSpace(dto.Name))
                ModelState.AddModelError(nameof(dto.Name), "Tên danh mục không được để trống hoặc chỉ chứa khoảng trắng.");
            if (!ModelState.IsValid)
                return await RedisplayAsync("create", null, dto.Name, dto.Description, returnUrl);

            var result = await _apiClient.CreateCategoryAsync(dto);
            if (result.Success)
            {
                TempData["Success"] = $"Thêm danh mục \"{dto.Name}\" thành công!";
            }
            else
            {
                AddApiErrors(result, "Thêm danh mục thất bại.");
                return await RedisplayAsync("create", null, dto.Name, dto.Description, returnUrl);
            }

            return LocalReturn(returnUrl);
        }

        /// <summary>
        /// Cập nhật thông tin danh mục (Chỉ dành cho Admin)
        /// </summary>
        [HttpPost("Edit/{id:int}")]
        [Authorize(Roles = "Admin")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, UpdateCategoryDto dto, string? returnUrl = null)
        {
            if (id <= 0) return NotFound();
            if (string.IsNullOrWhiteSpace(dto.Name))
                ModelState.AddModelError(nameof(dto.Name), "Tên danh mục không được để trống hoặc chỉ chứa khoảng trắng.");
            if (!ModelState.IsValid)
                return await RedisplayAsync("edit", id, dto.Name, dto.Description, returnUrl);

            var result = await _apiClient.UpdateCategoryAsync(id, dto);
            if (result.Success)
            {
                TempData["Success"] = $"Cập nhật danh mục \"{dto.Name}\" thành công!";
            }
            else
            {
                AddApiErrors(result, "Cập nhật danh mục thất bại.");
                return await RedisplayAsync("edit", id, dto.Name, dto.Description, returnUrl);
            }

            return LocalReturn(returnUrl);
        }

        /// <summary>
        /// Thay đổi trạng thái danh mục (Chỉ dành cho Admin)
        /// </summary>
        [HttpPost("Status/{id:int}")]
        [Authorize(Roles = "Admin")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Status(int id, bool isActive, string? returnUrl = null)
        {
            var result = await _apiClient.SetCategoryStatusAsync(id, isActive);
            if (result.Success)
            {
                TempData["Success"] = isActive ? "Khôi phục danh mục thành công!" : "Vô hiệu hóa danh mục thành công!";
            }
            else
            {
                TempData["Error"] = result.Message ?? (isActive ? "Khôi phục danh mục thất bại." : "Vô hiệu hóa danh mục thất bại.");
            }

            return !string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl)
                ? LocalRedirect(returnUrl)
                : RedirectToAction(nameof(Index));
        }

        private async Task<CatalogSearchViewModel> LoadListAsync(CatalogSearchViewModel vm)
        {
            vm.PageSize = IPagination.ListPageSize;
            var result = await IPagination.LoadAsync(vm.Page, requested =>
            {
                var query = SearchQueryString.Build(new CatalogSearchFilter
                {
                    Keyword = vm.Keyword, IsActive = vm.IsActive, HasBooks = vm.HasBooks,
                    BookCountMin = vm.BookCountMin, BookCountMax = vm.BookCountMax,
                    Page = requested, PageSize = vm.PageSize
                });
                return _apiClient.GetAsync<PaginatedResult<CatalogSearchItemDto>>($"/api/management/search/categories?{query}");
            });
            if (!result.Success) ViewData["ListLoadFailed"] = true;
            else if (result.Data != null)
            {
                vm.Results = result.Data;
                vm.Page = result.Data.PageIndex;
            }
            return vm;
        }

        private async Task<IActionResult> RedisplayAsync(string activeForm, int? editId, string name,
            string? description, string? returnUrl)
        {
            var vm = SearchFromReturnUrl(returnUrl);
            vm.ActiveForm = activeForm;
            vm.EditId = editId;
            vm.FormName = name;
            vm.FormDescription = description;
            vm.ListReturnUrl = IsListReturnUrl(returnUrl) ? returnUrl : "/Categories";
            ViewData["PaginationPath"] = "/Categories";
            ViewData["PaginationQueryString"] = QueryStringFromReturnUrl(vm.ListReturnUrl);
            return View("Index", await LoadListAsync(vm));
        }

        private static string QueryStringFromReturnUrl(string? returnUrl)
        {
            var marker = returnUrl?.IndexOf('?') ?? -1;
            return marker >= 0 ? returnUrl![marker..] : string.Empty;
        }

        private CatalogSearchViewModel SearchFromReturnUrl(string? returnUrl)
        {
            var vm = new CatalogSearchViewModel();
            if (!IsListReturnUrl(returnUrl)) return vm;
            var marker = returnUrl!.IndexOf('?');
            if (marker < 0) return vm;
            var query = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(returnUrl[(marker + 1)..]);
            vm.Keyword = query.TryGetValue("keyword", out var keyword) ? keyword.ToString().Trim() : null;
            if (query.TryGetValue("isActive", out var active) && bool.TryParse(active, out var activeValue)) vm.IsActive = activeValue;
            if (query.TryGetValue("hasBooks", out var books) && bool.TryParse(books, out var booksValue)) vm.HasBooks = booksValue;
            if (query.TryGetValue("bookCountMin", out var min) && int.TryParse(min, out var minValue)) vm.BookCountMin = minValue;
            if (query.TryGetValue("bookCountMax", out var max) && int.TryParse(max, out var maxValue)) vm.BookCountMax = maxValue;
            if (query.TryGetValue("page", out var page) && int.TryParse(page, out var pageValue)) vm.Page = Math.Max(1, pageValue);
            return vm;
        }

        private void AddApiErrors(ApiResult<CategoryDto> result, string fallback)
        {
            foreach (var field in result.FieldErrors)
                foreach (var error in field.Value) ModelState.AddModelError(field.Key, error);
            ModelState.AddModelError(string.Empty, result.Message ?? fallback);
        }

        private IActionResult LocalReturn(string? returnUrl) =>
            IsListReturnUrl(returnUrl)
                ? LocalRedirect(returnUrl!)
                : RedirectToAction(nameof(Index));

        private bool IsListReturnUrl(string? returnUrl)
        {
            if (string.IsNullOrWhiteSpace(returnUrl) || !Url.IsLocalUrl(returnUrl)) return false;
            var path = returnUrl.Split('?', 2)[0].TrimEnd('/');
            return path.Equals("/Categories", StringComparison.OrdinalIgnoreCase)
                || path.Equals("/Categories/Index", StringComparison.OrdinalIgnoreCase)
                || path.Equals("/Category", StringComparison.OrdinalIgnoreCase)
                || path.Equals("/Category/Index", StringComparison.OrdinalIgnoreCase);
        }
    }
}
