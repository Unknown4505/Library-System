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
            var vm = new CatalogSearchViewModel { Keyword = keyword?.Trim(), IsActive = isActive, HasBooks = hasBooks,
                BookCountMin = bookCountMin, BookCountMax = bookCountMax, Page = Math.Max(1, page), PageSize = IPagination.ListPageSize };
            var result = await IPagination.LoadAsync(vm.Page, requested =>
            {
                var query = SearchQueryString.Build(new CatalogSearchFilter { Keyword = vm.Keyword, IsActive = vm.IsActive,
                    HasBooks = vm.HasBooks, BookCountMin = vm.BookCountMin, BookCountMax = vm.BookCountMax,
                    Page = requested, PageSize = vm.PageSize });
                return _apiClient.GetAsync<PaginatedResult<CatalogSearchItemDto>>($"/api/management/search/categories?{query}");
            });
            if (!result.Success)
            {
                TempData["Error"] = result.Message ?? "Không thể tải danh sách danh mục thể loại.";
                ViewData["ListLoadFailed"] = true;
            }
            else if (result.Data != null)
            {
                vm.Results = result.Data;
                vm.Page = result.Data.PageIndex;
            }
            return View(vm);
        }

        /// <summary>
        /// Tạo danh mục mới (Chỉ dành cho Admin)
        /// </summary>
        [HttpPost("Create")]
        [Authorize(Roles = "Admin")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(CreateCategoryDto dto)
        {
            if (!ModelState.IsValid)
            {
                var errors = string.Join("; ", ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage));
                TempData["Error"] = $"Dữ liệu không hợp lệ: {errors}";
                return RedirectToAction(nameof(Index));
            }

            var result = await _apiClient.CreateCategoryAsync(dto);
            if (result.Success)
            {
                TempData["Success"] = $"Thêm danh mục \"{dto.Name}\" thành công!";
            }
            else
            {
                TempData["Error"] = result.Message ?? "Thêm danh mục thất bại.";
            }

            return RedirectToAction(nameof(Index));
        }

        /// <summary>
        /// Cập nhật thông tin danh mục (Chỉ dành cho Admin)
        /// </summary>
        [HttpPost("Edit/{id:int}")]
        [Authorize(Roles = "Admin")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, UpdateCategoryDto dto)
        {
            if (!ModelState.IsValid)
            {
                var errors = string.Join("; ", ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage));
                TempData["Error"] = $"Dữ liệu không hợp lệ: {errors}";
                return RedirectToAction(nameof(Index));
            }

            var result = await _apiClient.UpdateCategoryAsync(id, dto);
            if (result.Success)
            {
                TempData["Success"] = $"Cập nhật danh mục \"{dto.Name}\" thành công!";
            }
            else
            {
                TempData["Error"] = result.Message ?? "Cập nhật danh mục thất bại.";
            }

            return RedirectToAction(nameof(Index));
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
    }
}
