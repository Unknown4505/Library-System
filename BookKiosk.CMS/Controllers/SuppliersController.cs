using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using BookKiosk.CMS.Models.Inventory;
using BookKiosk.CMS.Services;
using BookKiosk.CMS.Models.Common;
using BookKiosk.CMS.ViewModels.Inventory;
using BookKiosk.CMS.Helpers;
using BookKiosk.Application.DTOs.Search;

namespace BookKiosk.CMS.Controllers
{
    [Authorize(Roles = "Admin,Manager")]
    [Route("[controller]")]
    [Route("Supplier")]
    public class SuppliersController : Controller
    {
        private readonly ICmsApiClient _apiClient;
        private readonly ILogger<SuppliersController> _logger;

        public SuppliersController(ICmsApiClient apiClient, ILogger<SuppliersController> logger)
        {
            _apiClient = apiClient;
            _logger = logger;
        }

        /// <summary>
        /// Danh sách Nhà cung cấp sách (Phân hệ F)
        /// </summary>
        [HttpGet("")]
        [HttpGet("Index")]
        public async Task<IActionResult> Index(string? keyword = null, bool? isActive = null, bool? hasImportReceipts = null,
            DateOnly? lastImportFrom = null, DateOnly? lastImportTo = null, int? receiptCountMin = null,
            int? receiptCountMax = null, int page = 1, int pageSize = 10)
        {
            return View(await LoadListAsync(new SupplierListViewModel { SearchKeyword = keyword?.Trim(), IsActive = isActive,
                HasImportReceipts = hasImportReceipts, LastImportFrom = lastImportFrom, LastImportTo = lastImportTo,
                ReceiptCountMin = receiptCountMin, ReceiptCountMax = receiptCountMax,
                Page = Math.Max(1, page), PageSize = IPagination.ListPageSize }));
        }

        /// <summary>
        /// Tạo mới nhà cung cấp
        /// </summary>
        [HttpPost("Create")]
        [Authorize(Roles = "Admin,Manager")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(CreateSupplierDto dto)
        {
            if (!ModelState.IsValid)
            {
                return await RedisplayAsync(dto);
            }

            var result = await _apiClient.CreateSupplierAsync(dto);
            if (result.Success)
            {
                TempData["Success"] = $"Thêm nhà cung cấp \"{dto.Name}\" thành công!";
            }
            else
            {
                AddApiErrors(result);
                return await RedisplayAsync(dto);
            }

            return RedirectToAction(nameof(Index));
        }

        /// <summary>
        /// Cập nhật thông tin nhà cung cấp
        /// </summary>
        [HttpPost("Edit/{id:int}")]
        [Authorize(Roles = "Admin,Manager")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, UpdateSupplierDto dto)
        {
            if (id <= 0) return NotFound();
            if (!ModelState.IsValid)
            {
                return await RedisplayAsync(dto, id);
            }

            var result = await _apiClient.UpdateSupplierAsync(id, dto);
            if (result.Success)
            {
                TempData["Success"] = $"Cập nhật nhà cung cấp \"{dto.Name}\" thành công!";
            }
            else
            {
                AddApiErrors(result);
                return await RedisplayAsync(dto, id);
            }

            return RedirectToAction(nameof(Index));
        }

        /// <summary>
        /// Thay đổi trạng thái nhà cung cấp
        /// </summary>
        [HttpPost("Status/{id:int}")]
        [Authorize(Roles = "Admin")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Status(int id, bool isActive, string? returnUrl = null)
        {
            var result = await _apiClient.SetSupplierStatusAsync(id, isActive);
            if (result.Success)
            {
                TempData["Success"] = isActive ? "Đã khôi phục nhà cung cấp thành công!" : "Đã vô hiệu hóa nhà cung cấp thành công!";
            }
            else
            {
                TempData["Error"] = result.Message ?? (isActive ? "Khôi phục nhà cung cấp thất bại." : "Vô hiệu hóa nhà cung cấp thất bại.");
            }

            return !string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl)
                ? LocalRedirect(returnUrl)
                : RedirectToAction(nameof(Index));
        }

        private async Task<SupplierListViewModel> LoadListAsync(SupplierListViewModel model)
        {
            model.PageSize = IPagination.ListPageSize;
            var result = await IPagination.LoadAsync(model.Page, requested =>
            {
                var query = SearchQueryString.Build(new SupplierSearchFilter { Keyword = model.SearchKeyword, IsActive = model.IsActive,
                    HasImportReceipts = model.HasImportReceipts, LastImportFrom = model.LastImportFrom, LastImportTo = model.LastImportTo,
                    ReceiptCountMin = model.ReceiptCountMin, ReceiptCountMax = model.ReceiptCountMax,
                    Page = requested, PageSize = IPagination.ListPageSize });
                return _apiClient.GetAsync<PaginatedResult<SupplierSearchItemDto>>($"/api/management/search/suppliers?{query}");
            });
            if (result.Success && result.Data != null) model.Results = result.Data;
            else model.LoadError = "Không thể tải danh sách nhà cung cấp. Dữ liệu bạn đang nhập vẫn được giữ lại.";
            return model;
        }

        private async Task<IActionResult> RedisplayAsync(CreateSupplierDto dto) =>
            View("Index", await LoadListAsync(new SupplierListViewModel { ActiveForm = "create", CreateForm = dto }));

        private async Task<IActionResult> RedisplayAsync(UpdateSupplierDto dto, int id) =>
            View("Index", await LoadListAsync(new SupplierListViewModel { ActiveForm = "edit", EditForm = dto, EditId = id }));

        private void AddApiErrors(ApiResult<SupplierDto> result)
        {
            foreach (var field in result.FieldErrors)
                foreach (var error in field.Value) ModelState.AddModelError(field.Key, error);
            ModelState.AddModelError(string.Empty, result.Message ?? "Không thể lưu nhà cung cấp. Vui lòng thử lại.");
        }
    }
}
