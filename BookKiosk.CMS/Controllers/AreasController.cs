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
    [Route("Area")]
    public class AreasController : Controller
    {
        private readonly ICmsApiClient _apiClient;
        private readonly ILogger<AreasController> _logger;

        public AreasController(ICmsApiClient apiClient, ILogger<AreasController> logger)
        {
            _apiClient = apiClient;
            _logger = logger;
        }

        /// <summary>
        /// Danh sách khu vực & kệ sách (Admin và Staff đều có quyền xem)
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
                return _apiClient.GetAsync<PaginatedResult<CatalogSearchItemDto>>($"/api/management/search/areas?{query}");
            });
            if (!result.Success)
            {
                TempData["Error"] = result.Message ?? "Không thể tải danh sách khu vực / kệ sách.";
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
        /// Tạo khu vực / kệ sách mới (Chỉ dành cho Admin)
        /// </summary>
        [HttpPost("Create")]
        [Authorize(Roles = "Admin")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(CreateAreaDto dto)
        {
            if (!ModelState.IsValid)
            {
                var errors = string.Join("; ", ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage));
                TempData["Error"] = $"Dữ liệu không hợp lệ: {errors}";
                return RedirectToAction(nameof(Index));
            }

            var result = await _apiClient.CreateAreaAsync(dto);
            if (result.Success)
            {
                TempData["Success"] = $"Thêm khu vực \"{dto.Name}\" thành công!";
            }
            else
            {
                TempData["Error"] = result.Message ?? "Thêm khu vực thất bại.";
            }

            return RedirectToAction(nameof(Index));
        }

        /// <summary>
        /// Cập nhật khu vực / kệ sách (Chỉ dành cho Admin)
        /// </summary>
        [HttpPost("Edit/{id:int}")]
        [Authorize(Roles = "Admin")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, UpdateAreaDto dto)
        {
            if (!ModelState.IsValid)
            {
                var errors = string.Join("; ", ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage));
                TempData["Error"] = $"Dữ liệu không hợp lệ: {errors}";
                return RedirectToAction(nameof(Index));
            }

            var result = await _apiClient.UpdateAreaAsync(id, dto);
            if (result.Success)
            {
                TempData["Success"] = $"Cập nhật khu vực \"{dto.Name}\" thành công!";
            }
            else
            {
                TempData["Error"] = result.Message ?? "Cập nhật khu vực thất bại.";
            }

            return RedirectToAction(nameof(Index));
        }

        /// <summary>
        /// Thay đổi trạng thái khu vực / kệ sách (Chỉ dành cho Admin)
        /// </summary>
        [HttpPost("Status/{id:int}")]
        [Authorize(Roles = "Admin")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Status(int id, bool isActive, string? returnUrl = null)
        {
            var result = await _apiClient.SetAreaStatusAsync(id, isActive);
            if (result.Success)
            {
                TempData["Success"] = isActive ? "Khôi phục khu vực thành công!" : "Vô hiệu hóa khu vực thành công!";
            }
            else
            {
                TempData["Error"] = result.Message ?? (isActive ? "Khôi phục khu vực thất bại." : "Vô hiệu hóa khu vực thất bại.");
            }

            return !string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl)
                ? LocalRedirect(returnUrl)
                : RedirectToAction(nameof(Index));
        }
    }
}
