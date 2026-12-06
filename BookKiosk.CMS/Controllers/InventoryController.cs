using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using BookKiosk.CMS.Models.Common;
using BookKiosk.CMS.Models.Inventory;
using BookKiosk.CMS.Services;
using BookKiosk.CMS.ViewModels.Inventory;
using BookKiosk.CMS.Helpers;
using BookKiosk.Application.DTOs.Search;

namespace BookKiosk.CMS.Controllers
{
    [Authorize]
    [Route("[controller]")]
    public class InventoryController : Controller
    {
        private readonly ICmsApiClient _apiClient;
        private readonly ILogger<InventoryController> _logger;

        public InventoryController(ICmsApiClient apiClient, ILogger<InventoryController> logger)
        {
            _apiClient = apiClient;
            _logger = logger;
        }

        #region Receipts Management (Quản lý Phiếu nhập kho)

        /// <summary>
        /// Danh sách phiếu nhập kho có lọc theo ngày, nhà cung cấp và phân trang
        /// </summary>
        [HttpGet("")]
        [HttpGet("Index")]
        [HttpGet("Receipts")]
        public async Task<IActionResult> Index(
            int? supplierId = null,
            DateTime? fromDate = null,
            DateTime? toDate = null,
            string? keyword = null,
            int? createdByUserId = null,
            decimal? totalAmountMin = null,
            decimal? totalAmountMax = null,
            int? totalQuantityMin = null,
            int? totalQuantityMax = null,
            int page = 1,
            int pageSize = 10)
        {
            var vm = new ReceiptListViewModel
            {
                SupplierId = supplierId,
                FromDate = fromDate,
                ToDate = toDate,
                Keyword = keyword?.Trim(),
                CreatedByUserId = createdByUserId,
                TotalAmountMin = totalAmountMin,
                TotalAmountMax = totalAmountMax,
                TotalQuantityMin = totalQuantityMin,
                TotalQuantityMax = totalQuantityMax,
                Page = Math.Max(1, page),
                PageSize = IPagination.ListPageSize
            };

            // 1. Tải danh sách phiếu nhập kho từ API
            var receiptsResult = await IPagination.LoadAsync(vm.Page, requested =>
            {
                var receiptQuery = SearchQueryString.Build(new ReceiptSearchFilter
                {
                    Page = requested, PageSize = vm.PageSize, Keyword = vm.Keyword,
                    SupplierId = vm.SupplierId, CreatedByUserId = vm.CreatedByUserId,
                    FromDate = vm.FromDate.HasValue ? DateOnly.FromDateTime(vm.FromDate.Value) : null,
                    ToDate = vm.ToDate.HasValue ? DateOnly.FromDateTime(vm.ToDate.Value) : null,
                    TotalAmountMin = vm.TotalAmountMin, TotalAmountMax = vm.TotalAmountMax,
                    TotalQuantityMin = vm.TotalQuantityMin, TotalQuantityMax = vm.TotalQuantityMax
                });
                return _apiClient.GetAsync<PaginatedResult<ImportReceiptDto>>($"/api/management/search/receipts?{receiptQuery}");
            });
            if (receiptsResult.Success && receiptsResult.Data != null)
            {
                vm.Receipts = receiptsResult.Data;
                vm.Page = vm.Receipts.PageIndex;
            }
            else
            {
                vm.Receipts = new PaginatedResult<ImportReceiptDto>();
                ViewData["ListLoadFailed"] = true;
            }

            // 2. Tải danh sách nhà cung cấp để nạp vào bộ lọc
            var suppliersResult = await _apiClient.GetSuppliersAsync();
            if (suppliersResult.Success && suppliersResult.Data != null)
            {
                vm.Suppliers = suppliersResult.Data;
            }

            return View(vm);
        }

        /// <summary>
        /// Xem chi tiết phiếu nhập kho (Bất biến - Không cho sửa/xóa)
        /// </summary>
        [HttpGet("Detail/{id:int}")]
        public async Task<IActionResult> Detail(int id)
        {
            var result = await _apiClient.GetReceiptByIdAsync(id);
            if (!result.Success || result.Data == null)
            {
                TempData["Error"] = result.Message ?? "Không tìm thấy thông tin phiếu nhập kho yêu cầu.";
                return ReturnToList();
            }

            return View(result.Data);
        }

        /// <summary>
        /// Màn hình lập phiếu nhập kho với UX quét mã vạch liên tục
        /// </summary>
        [HttpGet("Create")]
        public async Task<IActionResult> Create()
        {
            var vm = new CreateReceiptViewModel();
            await PopulateSuppliersDropdownAsync(vm);
            return View(vm);
        }

        [HttpGet("SearchBooks")]
        public async Task<IActionResult> SearchBooks(string? keyword, int? categoryId = null, int? areaId = null,
            int page = 1, int pageSize = 10)
        {
            var result = await _apiClient.GetBooksAsync(Math.Max(1, page), IPagination.ListPageSize,
                keyword?.Trim(), categoryId, areaId);
            if (!result.Success || result.Data == null)
                return Json(new { success = false, message = result.Message ?? "Không thể tải danh sách sách." });
            return Json(new
            {
                success = true,
                items = result.Data.Items.Select(b => new { b.BookId, b.Title, b.Author, b.Barcode, b.ImageUrl, b.StockQuantity, b.CostPrice }),
                result.Data.Page, result.Data.TotalPages, result.Data.TotalCount
            });
        }

        [HttpGet("ScanBarcode")]
        public async Task<IActionResult> ScanBarcode(string barcode)
        {
            if (string.IsNullOrWhiteSpace(barcode))
                return Json(new { success = false, data = (object?)null, message = "Vui lòng nhập hoặc quét mã vạch hợp lệ." });

            var result = await _apiClient.GetBookByBarcodeAsync(barcode.Trim());
            if (!result.Success || result.Data == null)
                return Json(new { success = false, data = (object?)null, message = result.Message ?? "Không thể tra cứu mã vạch." });

            return Json(new { success = true, data = result.Data, message = result.Message });
        }

        /// <summary>
        /// Xử lý lưu phiếu nhập kho
        /// </summary>
        [HttpPost("Create")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(CreateImportReceiptDto dto)
        {
            if (dto.SupplierId <= 0)
            {
                ModelState.AddModelError(nameof(dto.SupplierId), "Vui lòng chọn nhà cung cấp hợp lệ.");
            }

            if (dto.Items == null || !dto.Items.Any())
            {
                ModelState.AddModelError(string.Empty, "Phiếu nhập phải có ít nhất một ấn phẩm sách.");
            }

            if (!ModelState.IsValid)
            {
                var errors = string.Join("; ", ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage));
                TempData["Error"] = $"Dữ liệu không hợp lệ: {errors}";

                var vm = await BuildCreateReceiptViewModelAsync(dto);
                return View(vm);
            }

            // Gửi dữ liệu tạo phiếu lên Backend API (Backend tính toán lại tổng tiền và tăng Stock)
            var result = await _apiClient.CreateReceiptAsync(dto);
            if (result.Success)
            {
                TempData["Success"] = $"Lập phiếu nhập kho thành công! Mã phiếu #{result.Data}.";
                return ReturnToList();
            }

            TempData["Error"] = result.Message ?? "Không thể lưu phiếu nhập kho.";
            var retryVm = await BuildCreateReceiptViewModelAsync(dto);
            return View(retryVm);
        }

        #endregion

        #region Stock & Adjust Management (Tồn kho & Kiểm kê)

        /// <summary>
        /// Màn hình giám sát Tồn kho & Cảnh báo sắp hết hàng
        /// </summary>
        [HttpGet("Stock")]
        public async Task<IActionResult> Stock(bool lowOnly = false, string? keyword = null,
            int? categoryId = null, int? areaId = null, bool? isActive = null,
            BookStockStatus? stockStatus = null, int? physicalStockMin = null, int? physicalStockMax = null,
            int? reservedStockMin = null, int? reservedStockMax = null,
            int? availableStockMin = null, int? availableStockMax = null, int page = 1, int pageSize = 10)
        {
            var vm = new StockListViewModel
            {
                LowOnly = lowOnly,
                Keyword = keyword?.Trim(), CategoryId = categoryId, AreaId = areaId, IsActive = isActive,
                StockStatus = stockStatus, PhysicalStockMin = physicalStockMin, PhysicalStockMax = physicalStockMax,
                ReservedStockMin = reservedStockMin, ReservedStockMax = reservedStockMax,
                AvailableStockMin = availableStockMin, AvailableStockMax = availableStockMax,
                Page = Math.Max(1, page), PageSize = IPagination.ListPageSize
            };

            // 1. Gọi API lấy dữ liệu tồn kho (nguồn thẩm quyền duy nhất)
            try
            {
                var stockResult = await IPagination.LoadAsync(vm.Page, requested =>
                {
                    var stockQuery = SearchQueryString.Build(new StockSearchFilter
                    {
                        Page = requested, PageSize = IPagination.ListPageSize, Keyword = vm.Keyword, LowOnly = vm.LowOnly,
                        CategoryId = vm.CategoryId, AreaId = vm.AreaId, IsActive = vm.IsActive,
                        StockStatus = vm.StockStatus, PhysicalStockMin = vm.PhysicalStockMin, PhysicalStockMax = vm.PhysicalStockMax,
                        ReservedStockMin = vm.ReservedStockMin, ReservedStockMax = vm.ReservedStockMax,
                        AvailableStockMin = vm.AvailableStockMin, AvailableStockMax = vm.AvailableStockMax
                    });
                    return _apiClient.GetAsync<PaginatedResult<StockItemDto>>($"/api/management/search/stock?{stockQuery}");
                });
                if (stockResult.Success && stockResult.Data != null)
                {
                    vm.Stock = stockResult.Data;
                    vm.IsUnavailable = false;
                }
                else if (stockResult.Success && stockResult.Data == null)
                {
                    vm.Stock = new PaginatedResult<StockItemDto>();
                    vm.IsUnavailable = true;
                    vm.ErrorMessage = "Dữ liệu tồn kho từ máy chủ không hợp lệ.";
                    TempData["Error"] = vm.ErrorMessage;
                    _logger.LogWarning("API tồn kho trả về thành công nhưng dữ liệu null.");
                }
                else if (stockResult.IsEndpointUnavailable)
                {
                    vm.Stock = new PaginatedResult<StockItemDto>();
                    vm.IsUnavailable = true;
                    vm.ErrorMessage = "Dịch vụ quản lý tồn kho hiện chưa sẵn sàng. Vui lòng liên hệ quản trị viên.";
                    TempData["Error"] = vm.ErrorMessage;
                    _logger.LogWarning("Endpoint tồn kho chưa sẵn sàng: {Message}", stockResult.Message);
                }
                else
                {
                    vm.Stock = new PaginatedResult<StockItemDto>();
                    vm.IsUnavailable = true;
                    vm.ErrorMessage = stockResult.Message ?? "Không thể tải dữ liệu tồn kho từ máy chủ. Vui lòng thử lại sau.";
                    TempData["Error"] = vm.ErrorMessage;
                    _logger.LogWarning("Không tải được dữ liệu tồn kho: {Message}", stockResult.Message);
                }
            }
            catch (Exception ex)
            {
                vm.Stock = new PaginatedResult<StockItemDto>();
                vm.IsUnavailable = true;
                vm.ErrorMessage = "Đã xảy ra lỗi khi kết nối đến dịch vụ tồn kho.";
                TempData["Error"] = vm.ErrorMessage;
                _logger.LogError(ex, "Lỗi ngoại lệ khi gọi GetStockAsync");
            }

            var categoriesResult = await _apiClient.GetCategoriesAsync();
            if (categoriesResult.Success && categoriesResult.Data != null) vm.Categories = categoriesResult.Data;
            var areasResult = await _apiClient.GetAreasAsync();
            if (areasResult.Success && areasResult.Data != null) vm.Areas = areasResult.Data;

            return View(vm);
        }

        /// <summary>
        /// Xử lý điều chỉnh kiểm kê kho (Yêu cầu bắt buộc phải có Lý do)
        /// </summary>
        [HttpPost("Adjust")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Adjust(AdjustStockDto dto)
        {
            if (!ModelState.IsValid)
            {
                var errors = string.Join("; ", ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage));
                TempData["Error"] = $"Dữ liệu điều chỉnh không hợp lệ: {errors}";
                return RedirectToAction(nameof(Stock));
            }

            if (string.IsNullOrWhiteSpace(dto.Reason))
            {
                TempData["Error"] = "Bắt buộc phải nhập lý do kiểm kê / điều chỉnh số tồn kho.";
                return RedirectToAction(nameof(Stock));
            }

            var result = await _apiClient.AdjustStockAsync(dto);
            if (result.Success)
            {
                TempData["Success"] = $"Đã cập nhật kiểm kê sách #{dto.BookId} thành công (Tồn mới: {dto.ActualQuantity} cuốn).";
            }
            else
            {
                TempData["Error"] = result.Message ?? "Ghi nhận điều chỉnh kiểm kê thất bại.";
            }

            return RedirectToAction(nameof(Stock));
        }

        #endregion

        #region Helpers

        private async Task PopulateSuppliersDropdownAsync(CreateReceiptViewModel vm)
        {
            var suppliersResult = await _apiClient.GetSuppliersAsync();
            if (suppliersResult.Success && suppliersResult.Data != null)
            {
                // Chỉ hiển thị nhà cung cấp đang hoạt động khi tạo phiếu mới
                vm.SupplierOptions = suppliersResult.Data
                    .Where(s => s.IsActive)
                    .Select(s => new SelectListItem
                    {
                        Value = s.SupplierId.ToString(),
                        Text = string.IsNullOrWhiteSpace(s.ContactName) ? s.Name : $"{s.Name} ({s.ContactName})",
                        Selected = s.SupplierId == vm.SupplierId
                    }).ToList();
            }
        }

        private async Task<CreateReceiptViewModel> BuildCreateReceiptViewModelAsync(CreateImportReceiptDto dto)
        {
            var vm = new CreateReceiptViewModel
            {
                SupplierId = dto.SupplierId,
                Notes = dto.Notes
            };

            foreach (var item in dto.Items ?? [])
            {
                var draft = new ReceiptDraftItemViewModel
                {
                    BookId = item.BookId,
                    Title = $"Ấn phẩm #{item.BookId}",
                    Quantity = item.Quantity,
                    ImportPrice = item.ImportPrice
                };

                if (item.BookId > 0)
                {
                    var bookResult = await _apiClient.GetBookByIdAsync(item.BookId);
                    if (bookResult.Success && bookResult.Data != null)
                    {
                        var book = bookResult.Data;
                        draft.Barcode = book.Barcode;
                        draft.Title = book.Title;
                        draft.Author = book.Author;
                        draft.ImageUrl = book.ImageUrl;
                        draft.StockQuantity = book.StockQuantity;
                    }
                }

                vm.DraftItems.Add(draft);
            }

            await PopulateSuppliersDropdownAsync(vm);
            return vm;
        }

        #endregion
        private IActionResult ReturnToList()
        {
            var query = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(Request.Query["listQuery"].ToString());
            var values = new Microsoft.AspNetCore.Routing.RouteValueDictionary();
            foreach (var key in new[] { "page", "supplierId", "fromDate", "toDate" })
                if (query.TryGetValue(key, out var value))
                    values[key] = value.ToString();
            return RedirectToAction(nameof(Index), values);
        }

    }
}
