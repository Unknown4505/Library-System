using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using BookKiosk.CMS.Models.Catalog;
using BookKiosk.CMS.Models.Common;
using BookKiosk.CMS.Services;
using BookKiosk.CMS.ViewModels.Catalog;
using BookKiosk.CMS.Helpers;
using BookKiosk.Application.DTOs.Search;

namespace BookKiosk.CMS.Controllers
{
    [Authorize(Roles = "Admin")]
    public class BooksController : Controller
    {
        private readonly ICmsApiClient _apiClient;
        private readonly ILogger<BooksController> _logger;

        public BooksController(ICmsApiClient apiClient, ILogger<BooksController> logger)
        {
            _apiClient = apiClient;
            _logger = logger;
        }

        /// <summary>
        /// Danh sách sách Catalog có phân trang và bộ lọc tìm kiếm
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> Index(
            int page = 1,
            int pageSize = 10,
            string? keyword = null,
            int? categoryId = null,
            int? areaId = null,
            string? publisher = null,
            decimal? sellingPriceMin = null,
            decimal? sellingPriceMax = null,
            decimal? costPriceMin = null,
            decimal? costPriceMax = null,
            bool? isActive = null,
            BookStockStatus? stockStatus = null,
            int? minAvailableStock = null,
            int? maxAvailableStock = null,
            string? sort = null,
            SearchSortDirection direction = SearchSortDirection.Desc)
        {
            var vm = new BookListViewModel
            {
                Page = Math.Max(1, page),
                PageSize = IPagination.ListPageSize,
                Keyword = keyword?.Trim(),
                CategoryId = categoryId,
                AreaId = areaId,
                Publisher = publisher?.Trim(),
                SellingPriceMin = sellingPriceMin,
                SellingPriceMax = sellingPriceMax,
                CostPriceMin = costPriceMin,
                CostPriceMax = costPriceMax,
                IsActive = isActive,
                StockStatus = stockStatus,
                MinAvailableStock = minAvailableStock,
                MaxAvailableStock = maxAvailableStock,
                Sort = sort,
                Direction = direction
            };

            var booksResult = await IPagination.LoadAsync(vm.Page, requested =>
            {
                var query = SearchQueryString.Build(new BookManagementSearchFilter
                {
                    Page = requested,
                    PageSize = vm.PageSize,
                    Keyword = vm.Keyword,
                    CategoryId = vm.CategoryId,
                    AreaId = vm.AreaId,
                    Publisher = vm.Publisher,
                    SellingPriceMin = vm.SellingPriceMin,
                    SellingPriceMax = vm.SellingPriceMax,
                    CostPriceMin = vm.CostPriceMin,
                    CostPriceMax = vm.CostPriceMax,
                    IsActive = vm.IsActive,
                    StockStatus = vm.StockStatus,
                    MinAvailableStock = vm.MinAvailableStock,
                    MaxAvailableStock = vm.MaxAvailableStock,
                    Sort = vm.Sort,
                    Direction = vm.Direction
                });
                return _apiClient.GetAsync<PaginatedResult<BookDto>>($"/api/management/search/books?{query}");
            });
            if (booksResult.Success && booksResult.Data != null)
            {
                vm.Books = booksResult.Data;
                vm.Page = vm.Books.PageIndex;
            }
            else
            {
                TempData["Error"] = booksResult.Message ?? "Không thể tải danh sách sách từ máy chủ.";
                ViewData["ListLoadFailed"] = true;
            }

            // 2. Tải danh mục và khu vực để nạp vào bộ lọc Toolbar
            var categoriesResult = await _apiClient.GetCategoriesAsync();
            if (categoriesResult.Success && categoriesResult.Data != null)
            {
                vm.Categories = categoriesResult.Data;
            }

            var areasResult = await _apiClient.GetAreasAsync();
            if (areasResult.Success && areasResult.Data != null)
            {
                vm.Areas = areasResult.Data;
            }

            return View(vm);
        }

        /// <summary>
        /// Màn hình thêm mới sách (Admin-only)
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> Create()
        {
            var vm = new BookFormViewModel
            {
                IsEditMode = false,
                IsActive = true,
                StockQuantity = 0
            };

            await PopulateDropdownsAsync(vm);
            return View(vm);
        }

        /// <summary>
        /// Xử lý thêm mới sách
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(BookFormViewModel vm)
        {
            if (!ModelState.IsValid)
            {
                await PopulateDropdownsAsync(vm);
                return View(vm);
            }

            if (!await UploadImageIfProvidedAsync(vm))
            {
                await PopulateDropdownsAsync(vm);
                return View(vm);
            }

            var dto = new CreateBookDto
            {
                Barcode = vm.Barcode.Trim(),
                Title = vm.Title.Trim(),
                Author = vm.Author.Trim(),
                Publisher = vm.Publisher?.Trim(),
                ImageUrl = vm.ImageUrl?.Trim(),
                CostPrice = vm.CostPrice,
                SellingPrice = vm.SellingPrice,
                StockQuantity = vm.StockQuantity,
                CategoryId = vm.CategoryId,
                AreaId = vm.AreaId,
                IsActive = vm.IsActive
            };

            var result = await _apiClient.CreateBookAsync(dto);
            if (result.Success)
            {
                TempData["Success"] = $"Thêm mới sách \"{dto.Title}\" thành công!";
                return ReturnToList();
            }

            TempData["Error"] = result.Message ?? "Thêm sách thất bại.";
            await PopulateDropdownsAsync(vm);
            return View(vm);
        }

        /// <summary>
        /// Màn hình chỉnh sửa sách (Admin-only)
        /// Lưu ý nghiệp vụ: StockQuantity & ReservedQuantity là CHỈ ĐỌC
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> Edit(int id)
        {
            var result = await _apiClient.GetBookByIdAsync(id);
            if (!result.Success || result.Data == null)
            {
                TempData["Error"] = result.Message ?? "Không tìm thấy thông tin sách yêu cầu.";
                return ReturnToList();
            }

            var book = result.Data;
            var vm = new BookFormViewModel
            {
                IsEditMode = true,
                BookId = book.BookId,
                Barcode = book.Barcode,
                Title = book.Title,
                Author = book.Author,
                Publisher = book.Publisher,
                ImageUrl = book.ImageUrl,
                CostPrice = book.CostPrice,
                SellingPrice = book.SellingPrice,
                StockQuantity = book.StockQuantity,
                ReservedQuantity = book.ReservedQuantity,
                CategoryId = book.CategoryId,
                AreaId = book.AreaId,
                IsActive = book.IsActive
            };

            await PopulateDropdownsAsync(vm);
            return View(vm);
        }

        /// <summary>
        /// Xử lý cập nhật thông tin sách
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, BookFormViewModel vm)
        {
            if (!ModelState.IsValid)
            {
                vm.IsEditMode = true;
                await PopulateDropdownsAsync(vm);
                return View(vm);
            }

            if (!await UploadImageIfProvidedAsync(vm))
            {
                vm.IsEditMode = true;
                await PopulateDropdownsAsync(vm);
                return View(vm);
            }

            var dto = new UpdateBookDto
            {
                Title = vm.Title.Trim(),
                Author = vm.Author.Trim(),
                Publisher = vm.Publisher?.Trim(),
                ImageUrl = vm.ImageUrl?.Trim(),
                CostPrice = vm.CostPrice,
                SellingPrice = vm.SellingPrice,
                StockQuantity = vm.StockQuantity, // Giữ nguyên tồn kho hiện tại
                CategoryId = vm.CategoryId,
                AreaId = vm.AreaId,
                IsActive = vm.IsActive
            };

            var result = await _apiClient.UpdateBookAsync(id, dto);
            if (result.Success)
            {
                TempData["Success"] = $"Cập nhật sách \"{dto.Title}\" thành công!";
                return ReturnToList();
            }

            TempData["Error"] = result.Message ?? "Cập nhật sách thất bại.";
            vm.IsEditMode = true;
            await PopulateDropdownsAsync(vm);
            return View(vm);
        }

        /// <summary>
        /// Thay đổi trạng thái sách. Chỉ ADMIN được phép thực hiện.
        /// </summary>
        [HttpPost("Status/{id:int}")]
        [Authorize(Roles = "Admin")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Status(int id, bool isActive, string? returnUrl = null)
        {
            var result = await _apiClient.SetBookStatusAsync(id, isActive);
            if (result.Success)
            {
                TempData["Success"] = isActive ? "Đã khôi phục sách thành công!" : "Đã ẩn sách khỏi hệ thống thành công!";
            }
            else
            {
                TempData["Error"] = result.Message ?? (isActive ? "Không thể khôi phục sách." : "Không thể ẩn sách.");
            }

            return !string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl)
                ? LocalRedirect(returnUrl)
                : RedirectToAction(nameof(Index));
        }

        #region Helpers

        private async Task PopulateDropdownsAsync(BookFormViewModel vm)
        {
            var categoriesResult = await _apiClient.GetCategoriesAsync();
            if (categoriesResult.Success && categoriesResult.Data != null)
            {
                vm.CategoryOptions = categoriesResult.Data.Select(c => new SelectListItem
                {
                    Value = c.CategoryId.ToString(),
                    Text = c.Name,
                    Selected = c.CategoryId == vm.CategoryId
                }).ToList();
            }

            var areasResult = await _apiClient.GetAreasAsync();
            if (areasResult.Success && areasResult.Data != null)
            {
                vm.AreaOptions = areasResult.Data.Select(a => new SelectListItem
                {
                    Value = a.AreaId.ToString(),
                    Text = a.Name,
                    Selected = a.AreaId == vm.AreaId
                }).ToList();
            }

            var missingCategory = vm.CategoryId > 0 && vm.CategoryOptions.All(option => option.Value != vm.CategoryId.ToString());
            var missingArea = vm.AreaId.HasValue && vm.AreaOptions.All(option => option.Value != vm.AreaId.Value.ToString());
            if (vm.IsEditMode && vm.BookId > 0 && (missingCategory || missingArea))
            {
                var existingResult = await _apiClient.GetBookByIdAsync(vm.BookId);
                if (existingResult.Success && existingResult.Data is { } existing)
                {
                    if (missingCategory && existing.CategoryId == vm.CategoryId)
                    {
                        vm.CategoryOptions.Add(new SelectListItem
                        {
                            Value = existing.CategoryId.ToString(),
                            Text = $"{existing.CategoryName} (ngừng hoạt động)",
                            Selected = true
                        });
                    }

                    if (missingArea && existing.AreaId == vm.AreaId)
                    {
                        vm.AreaOptions.Add(new SelectListItem
                        {
                            Value = existing.AreaId!.Value.ToString(),
                            Text = $"{existing.AreaName ?? "Khu vực hiện tại"} (ngừng hoạt động)",
                            Selected = true
                        });
                    }
                }
            }
        }

        private async Task<bool> UploadImageIfProvidedAsync(BookFormViewModel vm)
        {
            if (vm.ImageFile == null || vm.ImageFile.Length == 0)
                return true;

            var uploadResult = await _apiClient.UploadBookImageAsync(vm.ImageFile);
            if (uploadResult.Success && !string.IsNullOrWhiteSpace(uploadResult.Data))
            {
                vm.ImageUrl = uploadResult.Data;
                return true;
            }

            ModelState.AddModelError(nameof(vm.ImageFile), uploadResult.Message ?? "Không thể tải ảnh bìa lên máy chủ.");
            return false;
        }

        #endregion
        private IActionResult ReturnToList()
        {
            var query = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(Request.Query["listQuery"].ToString());
            var values = new Microsoft.AspNetCore.Routing.RouteValueDictionary();
            foreach (var key in new[] { "page", "keyword", "categoryId", "areaId" })
                if (query.TryGetValue(key, out var value))
                    values[key] = value.ToString();
            return RedirectToAction(nameof(Index), values);
        }

    }
}
