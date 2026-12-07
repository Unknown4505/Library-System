using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using BookKiosk.CMS.Models.Promotions;
using BookKiosk.CMS.Services;
using BookKiosk.CMS.ViewModels.Promotions;
using BookKiosk.CMS.Helpers;
using BookKiosk.CMS.Models.Common;
using BookKiosk.Application.DTOs.Search;
using BookKiosk.Domain.Enums;

namespace BookKiosk.CMS.Controllers
{
    [Authorize]
    public class PromotionsController : Controller
    {
        private readonly ICmsApiClient _apiClient;
        private readonly ILogger<PromotionsController> _logger;

        public PromotionsController(ICmsApiClient apiClient, ILogger<PromotionsController> logger)
        {
            _apiClient = apiClient;
            _logger = logger;
        }

        private bool IsAdmin => User.IsInRole("Admin");

        #region TimeZone Helpers (Vietnam UTC+7)

        private static readonly TimeZoneInfo VietnamTimeZone = GetVietnamTimeZone();

        private static TimeZoneInfo GetVietnamTimeZone()
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById("SE Asia Standard Time");
            }
            catch (TimeZoneNotFoundException)
            {
                try
                {
                    return TimeZoneInfo.FindSystemTimeZoneById("Asia/Ho_Chi_Minh");
                }
                catch
                {
                    return TimeZoneInfo.CreateCustomTimeZone("Asia/Ho_Chi_Minh", TimeSpan.FromHours(7), "Vietnam Standard Time", "Vietnam Standard Time");
                }
            }
            catch
            {
                return TimeZoneInfo.CreateCustomTimeZone("Asia/Ho_Chi_Minh", TimeSpan.FromHours(7), "Vietnam Standard Time", "Vietnam Standard Time");
            }
        }

        public static DateTime ConvertVietnamLocalToUtc(DateTime localInput, bool isEndOfDay = false)
        {
            var date = localInput.Date;
            var time = isEndOfDay ? new TimeSpan(23, 59, 59) : localInput.TimeOfDay;
            if (time == TimeSpan.Zero && isEndOfDay)
            {
                time = new TimeSpan(23, 59, 59);
            }
            var unspecified = new DateTime(date.Year, date.Month, date.Day, time.Hours, time.Minutes, time.Seconds, DateTimeKind.Unspecified);
            return TimeZoneInfo.ConvertTimeToUtc(unspecified, VietnamTimeZone);
        }

        public static DateTime ConvertUtcToVietnamLocal(DateTime utcInput)
        {
            var utc = utcInput.Kind == DateTimeKind.Utc
                ? utcInput
                : DateTime.SpecifyKind(utcInput, DateTimeKind.Utc);
            return TimeZoneInfo.ConvertTimeFromUtc(utc, VietnamTimeZone);
        }

        public static DateTime ResolveDateToUtc(DateTime inputDate, string? originalUtcString, bool isEndOfDay)
        {
            if (!string.IsNullOrWhiteSpace(originalUtcString) &&
                DateTime.TryParse(originalUtcString, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out var originalUtc))
            {
                var originalUtcNormalized = DateTime.SpecifyKind(originalUtc, DateTimeKind.Utc);
                var originalVnDate = ConvertUtcToVietnamLocal(originalUtcNormalized).Date;
                if (inputDate.Date == originalVnDate)
                {
                    return originalUtcNormalized;
                }
            }

            return ConvertVietnamLocalToUtc(inputDate, isEndOfDay);
        }

        #endregion

        /// <summary>
        /// Danh sách chương trình khuyến mãi (Admin quản lý toàn diện, Staff xem các khuyến mãi đang hiệu lực)
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> Index(string? status = "all", string? keyword = null,
            PromotionType? promotionType = null, DateOnly? effectiveFrom = null, DateOnly? effectiveTo = null,
            VoucherQuotaStatus? voucherQuota = null, bool? memberOnly = null, int page = 1)
        {
            var vm = new PromotionListViewModel
            {
                Keyword = keyword?.Trim(),
                CurrentStatus = string.IsNullOrWhiteSpace(status) ? "all" : status.Trim().ToLower(),
                IsAdmin = IsAdmin, PromotionType = promotionType, EffectiveFrom = effectiveFrom,
                EffectiveTo = effectiveTo, VoucherQuota = voucherQuota, MemberOnly = memberOnly,
                Page = Math.Max(1, page)
            };
            if (!IsAdmin)
            {
                vm.CurrentStatus = "active";
                var filter = new PromotionSearchFilter
                {
                    Keyword = vm.Keyword, PromotionType = vm.PromotionType,
                    EffectiveFrom = vm.EffectiveFrom, EffectiveTo = vm.EffectiveTo,
                    VoucherQuota = vm.VoucherQuota, MemberOnly = vm.MemberOnly,
                    Page = vm.Page, PageSize = IPagination.ListPageSize
                };
                var result = await IPagination.LoadAsync(vm.Page, requested =>
                {
                    filter.Page = requested;
                    return _apiClient.GetAsync<PaginatedResult<PromotionSearchItemDto>>(
                        $"/api/management/search/promotions/active?{SearchQueryString.Build(filter)}");
                });
                if (result.Success && result.Data != null)
                {
                    vm.Results = result.Data;
                    vm.TotalCount = vm.ActiveCount = result.Data.TotalCount;
                }
                else
                {
                    vm.LoadError = "Không thể tải danh sách khuyến mãi đang hiệu lực. Vui lòng thử lại.";
                }
                return View(vm);
            }

            PromotionRuntimeStatus? selectedStatus = vm.CurrentStatus switch
            {
                "active" => PromotionRuntimeStatus.Effective, "upcoming" => PromotionRuntimeStatus.Upcoming,
                "expired" => PromotionRuntimeStatus.Expired, "inactive" => PromotionRuntimeStatus.Inactive, _ => null
            };
            PromotionSearchFilter Filter(PromotionRuntimeStatus? runtimeStatus, int targetPage = 1, int size = 10) => new()
            {
                Keyword = vm.Keyword, PromotionType = vm.PromotionType, EffectiveFrom = vm.EffectiveFrom,
                EffectiveTo = vm.EffectiveTo, VoucherQuota = vm.VoucherQuota, MemberOnly = vm.MemberOnly,
                Status = runtimeStatus, Page = targetPage, PageSize = size
            };
            Task<ApiResult<PaginatedResult<PromotionSearchItemDto>>> Search(PromotionRuntimeStatus? runtimeStatus, int targetPage, int size)
            {
                return _apiClient.GetAsync<PaginatedResult<PromotionSearchItemDto>>(
                    $"/api/management/search/promotions?{SearchQueryString.Build(Filter(runtimeStatus, targetPage, size))}");
            }
            var pageResult = await Search(selectedStatus, vm.Page, IPagination.ListPageSize);
            if (!pageResult.Success || pageResult.Data == null)
            {
                vm.LoadError = "Không thể tải danh sách khuyến mãi. Vui lòng thử lại.";
                return View(vm);
            }
            vm.Results = pageResult.Data;
            if (vm.Results.PageIndex > Math.Max(1, vm.Results.TotalPages))
            {
                var fallback = await Search(selectedStatus, Math.Max(1, vm.Results.TotalPages), IPagination.ListPageSize);
                if (!fallback.Success || fallback.Data == null)
                {
                    vm.LoadError = "Không thể tải trang khuyến mãi phù hợp. Vui lòng thử lại.";
                    vm.Results = new();
                    return View(vm);
                }
                vm.Results = fallback.Data;
            }
            async Task<int?> LoadCount(PromotionRuntimeStatus? runtimeStatus, string label)
            {
                try
                {
                    var result = await Search(runtimeStatus, 1, 1);
                    if (result.Success && result.Data != null) return result.Data.TotalCount;
                    _logger.LogWarning("Không tải được KPI khuyến mãi {Kpi}: {Message}", label, result.Message);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Không tải được KPI khuyến mãi {Kpi}", label);
                }
                return null;
            }
            var countResults = await Task.WhenAll(
                LoadCount(null, "total"), LoadCount(PromotionRuntimeStatus.Effective, "effective"),
                LoadCount(PromotionRuntimeStatus.Upcoming, "upcoming"), LoadCount(PromotionRuntimeStatus.Expired, "expired"),
                LoadCount(PromotionRuntimeStatus.Inactive, "inactive"));
            var countTargets = new Action<int?>[]
            {
                value => vm.TotalCount = value, value => vm.ActiveCount = value,
                value => vm.UpcomingCount = value, value => vm.ExpiredCount = value,
                value => vm.InactiveCount = value
            };
            for (var i = 0; i < countResults.Length; i++)
            {
                countTargets[i](countResults[i]);
            }
            return View(vm);
        }

        /// <summary>
        /// Màn hình Tạo mới chương trình khuyến mãi (Chỉ Admin)
        /// </summary>
        [HttpGet]
        public IActionResult Create()
        {
            if (!IsAdmin)
            {
                TempData["ToastMessage"] = "Bạn không có quyền thực hiện chức năng này.";
                TempData["ToastType"] = "error";
                return RedirectToAction(nameof(Index));
            }

            var todayVn = ConvertUtcToVietnamLocal(DateTime.UtcNow).Date;
            var vm = new PromotionFormViewModel
            {
                StartDate = todayVn,
                EndDate = todayVn.AddMonths(1),
                OrderMinOrderValue = 0,
                OrderDiscountAmount = 10000,
                IsActive = true,
                PromotionType = 1,
                OrderDiscountTiers = new()
                {
                    new() { TierLevel = 1, MinOrderValue = 100000, DiscountAmount = 10000 },
                    new() { TierLevel = 2, MinOrderValue = 300000, DiscountAmount = 30000 },
                    new() { TierLevel = 3, MinOrderValue = 500000, DiscountAmount = 60000 }
                },
                ProductDiscounts = new List<ProductDiscountItemViewModel>()
            };

            return View(vm);
        }

        /// <summary>
        /// Xử lý Tạo mới chương trình khuyến mãi (Chỉ Admin)
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(PromotionFormViewModel vm)
        {
            if (!IsAdmin)
            {
                TempData["ToastMessage"] = "Bạn không có quyền thực hiện chức năng này.";
                TempData["ToastType"] = "error";
                return RedirectToAction(nameof(Index));
            }

            ValidatePromotionRules(vm);

            if (!ModelState.IsValid)
            {
                return View(vm);
            }

            var dto = new CreatePromotionDto
            {
                Name = vm.Name.Trim(),
                Description = vm.Description?.Trim(),
                PromotionType = vm.PromotionType,
                StartDate = ConvertVietnamLocalToUtc(vm.StartDate, isEndOfDay: false),
                EndDate = ConvertVietnamLocalToUtc(vm.EndDate, isEndOfDay: true),
                IsActive = vm.IsActive,
                OrderDiscount = vm.PromotionType == 1
                    ? new PromotionOrderDiscountDto
                    {
                        MinOrderValue = vm.OrderMinOrderValue ?? 0,
                        DiscountAmount = vm.OrderDiscountAmount ?? 0
                    }
                    : null,
                OrderDiscountTiers = vm.PromotionType == 1 ? vm.OrderDiscountTiers.Select(t => new PromotionOrderDiscountTierDto
                {
                    TierLevel = t.TierLevel, MinOrderValue = t.MinOrderValue ?? 0, DiscountAmount = t.DiscountAmount ?? 0
                }).ToList() : new(),
                ProductDiscounts = vm.PromotionType == 2 && vm.ProductDiscounts != null
                    ? vm.ProductDiscounts.Select(p => new PromotionProductDiscountDto
                    {
                        BookId = p.BookId,
                        DiscountAmount = p.DiscountAmount
                    }).ToList()
                    : new List<PromotionProductDiscountDto>(),
                VoucherDiscount = vm.PromotionType == 3 ? new PromotionVoucherDiscountDto
                {
                    Code = (vm.VoucherCode ?? string.Empty).Trim().ToUpperInvariant(),
                    MinOrderValue = vm.VoucherMinOrderValue ?? 0,
                    DiscountAmount = vm.VoucherDiscountAmount ?? 0,
                    UsageLimit = vm.VoucherUsageLimit,
                    PerMemberLimit = vm.VoucherPerMemberLimit,
                    MemberOnly = vm.VoucherMemberOnly
                } : null
            };

            var result = await _apiClient.CreatePromotionAsync(dto);
            if (result.Success)
            {
                TempData["ToastMessage"] = $"Đã tạo mới chương trình khuyến mãi '{dto.Name}' thành công!";
                TempData["ToastType"] = "success";
                return RedirectToAction(nameof(Index));
            }

            ModelState.AddModelError(string.Empty, result.Message ?? "Đã xảy ra lỗi khi tạo chương trình khuyến mãi.");
            return View(vm);
        }

        /// <summary>
        /// Màn hình Chỉnh sửa chương trình khuyến mãi (Chỉ Admin)
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> Edit(int id)
        {
            if (!IsAdmin)
            {
                TempData["ToastMessage"] = "Bạn không có quyền thực hiện chức năng này.";
                TempData["ToastType"] = "error";
                return RedirectToAction(nameof(Index));
            }

            var result = await _apiClient.GetPromotionByIdAsync(id);
            if (!result.Success || result.Data == null)
            {
                TempData["ToastMessage"] = result.Message ?? "Không tìm thấy chương trình khuyến mãi.";
                TempData["ToastType"] = "error";
                return RedirectToAction(nameof(Index));
            }

            var promo = result.Data;
            var vm = new PromotionFormViewModel
            {
                PromotionId = promo.PromotionId,
                Name = promo.Name,
                Description = promo.Description,
                PromotionType = promo.PromotionType,
                StartDate = ConvertUtcToVietnamLocal(promo.StartDate).Date,
                EndDate = ConvertUtcToVietnamLocal(promo.EndDate).Date,
                OriginalStartDateUtc = (promo.StartDate.Kind == DateTimeKind.Utc ? promo.StartDate : DateTime.SpecifyKind(promo.StartDate, DateTimeKind.Utc)).ToString("yyyy-MM-ddTHH:mm:ssZ"),
                OriginalEndDateUtc = (promo.EndDate.Kind == DateTimeKind.Utc ? promo.EndDate : DateTime.SpecifyKind(promo.EndDate, DateTimeKind.Utc)).ToString("yyyy-MM-ddTHH:mm:ssZ"),
                IsActive = promo.IsActive,
                OrderMinOrderValue = promo.OrderDiscount?.MinOrderValue,
                OrderDiscountAmount = promo.OrderDiscount?.DiscountAmount,
                ProductDiscounts = new List<ProductDiscountItemViewModel>(),
                OrderDiscountTiers = promo.OrderDiscountTiers.Select(t => new OrderDiscountTierViewModel
                {
                    TierLevel = t.TierLevel, MinOrderValue = t.MinOrderValue, DiscountAmount = t.DiscountAmount
                }).ToList(),
                VoucherCode = promo.VoucherDiscount?.Code,
                VoucherMinOrderValue = promo.VoucherDiscount?.MinOrderValue,
                VoucherDiscountAmount = promo.VoucherDiscount?.DiscountAmount,
                VoucherUsageLimit = promo.VoucherDiscount?.UsageLimit,
                VoucherPerMemberLimit = promo.VoucherDiscount?.PerMemberLimit,
                VoucherMemberOnly = promo.VoucherDiscount?.MemberOnly ?? false,
                IsLegacyOrderDiscount = promo.IsLegacyOrderDiscount
            };
            foreach (var level in Enumerable.Range(1, 3))
                if (vm.OrderDiscountTiers.All(t => t.TierLevel != level))
                    vm.OrderDiscountTiers.Add(new OrderDiscountTierViewModel { TierLevel = level });
            vm.OrderDiscountTiers = vm.OrderDiscountTiers.OrderBy(t => t.TierLevel).ToList();

            if (promo.PromotionType == 2 && promo.ProductDiscounts != null)
            {
                foreach (var p in promo.ProductDiscounts)
                {
                    var itemVm = new ProductDiscountItemViewModel
                    {
                        BookId = p.BookId,
                        BookTitle = p.BookTitle ?? $"Sách #{p.BookId}",
                        DiscountAmount = p.DiscountAmount
                    };

                    try
                    {
                        var bookResult = await _apiClient.GetBookByIdAsync(p.BookId);
                        if (bookResult.Success && bookResult.Data != null)
                        {
                            itemVm.BookTitle = bookResult.Data.Title;
                            itemVm.Barcode = bookResult.Data.Barcode;
                            itemVm.SellingPrice = bookResult.Data.SellingPrice;
                            itemVm.StockQuantity = bookResult.Data.StockQuantity;
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(ex, "Không thể lấy thông tin chi tiết cho sách #{BookId}", p.BookId);
                    }

                    vm.ProductDiscounts.Add(itemVm);
                }
            }

            return View(vm);
        }

        [HttpGet]
        public async Task<IActionResult> Redemptions(int id, int page = 1, string? keyword = null,
            VoucherRedemptionStatus? status = null, bool? isMember = null,
            DateOnly? createdFrom = null, DateOnly? createdTo = null,
            DateOnly? redeemedFrom = null, DateOnly? redeemedTo = null,
            DateOnly? releasedFrom = null, DateOnly? releasedTo = null)
        {
            var promotion = await _apiClient.GetPromotionByIdAsync(id);
            if (!promotion.Success || promotion.Data?.PromotionType != 3)
            {
                TempData["ToastMessage"] = "Không tìm thấy chương trình voucher.";
                TempData["ToastType"] = "error";
                return RedirectToAction(nameof(Index));
            }
            var filter = new RedemptionSearchFilter { Page = Math.Max(1, page), PageSize = 10,
                Keyword = keyword?.Trim(), Status = status, IsMember = isMember,
                CreatedFrom = createdFrom, CreatedTo = createdTo, RedeemedFrom = redeemedFrom,
                RedeemedTo = redeemedTo, ReleasedFrom = releasedFrom, ReleasedTo = releasedTo };
            var query = SearchQueryString.Build(filter);
            var result = await _apiClient.GetAsync<PaginatedResult<RedemptionSearchItemDto>>($"/api/management/search/promotions/{id}/redemptions?{query}");
            if (!result.Success || result.Data == null)
            {
                TempData["ToastMessage"] = result.Message ?? "Không tải được lịch sử voucher.";
                TempData["ToastType"] = "error";
                return RedirectToAction(nameof(Index));
            }
            return View(new RedemptionListViewModel { PromotionId = id, PromotionName = promotion.Data.Name,
                Results = result.Data, Keyword = filter.Keyword, Status = status, IsMember = isMember,
                CreatedFrom = createdFrom, CreatedTo = createdTo, RedeemedFrom = redeemedFrom,
                RedeemedTo = redeemedTo, ReleasedFrom = releasedFrom, ReleasedTo = releasedTo, Page = filter.Page });
        }

        /// <summary>
        /// Xử lý Cập nhật chương trình khuyến mãi (Chỉ Admin)
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, PromotionFormViewModel vm)
        {
            if (!IsAdmin)
            {
                TempData["ToastMessage"] = "Bạn không có quyền thực hiện chức năng này.";
                TempData["ToastType"] = "error";
                return RedirectToAction(nameof(Index));
            }

            if (id != vm.PromotionId)
            {
                TempData["ToastMessage"] = "Mã chương trình khuyến mãi không khớp.";
                TempData["ToastType"] = "error";
                return RedirectToAction(nameof(Index));
            }

            ValidatePromotionRules(vm);

            if (!ModelState.IsValid)
            {
                return View(vm);
            }

            var dto = new UpdatePromotionDto
            {
                Name = vm.Name.Trim(),
                Description = vm.Description?.Trim(),
                PromotionType = vm.PromotionType,
                StartDate = ResolveDateToUtc(vm.StartDate, vm.OriginalStartDateUtc, isEndOfDay: false),
                EndDate = ResolveDateToUtc(vm.EndDate, vm.OriginalEndDateUtc, isEndOfDay: true),
                IsActive = vm.IsActive,
                OrderDiscount = vm.PromotionType == 1
                    ? new PromotionOrderDiscountDto
                    {
                        MinOrderValue = vm.OrderMinOrderValue ?? 0,
                        DiscountAmount = vm.OrderDiscountAmount ?? 0
                    }
                    : null,
                OrderDiscountTiers = vm.PromotionType == 1 ? vm.OrderDiscountTiers.Select(t => new PromotionOrderDiscountTierDto
                {
                    TierLevel = t.TierLevel, MinOrderValue = t.MinOrderValue ?? 0, DiscountAmount = t.DiscountAmount ?? 0
                }).ToList() : new(),
                ProductDiscounts = vm.PromotionType == 2 && vm.ProductDiscounts != null
                    ? vm.ProductDiscounts.Select(p => new PromotionProductDiscountDto
                    {
                        BookId = p.BookId,
                        DiscountAmount = p.DiscountAmount
                    }).ToList()
                    : new List<PromotionProductDiscountDto>(),
                VoucherDiscount = vm.PromotionType == 3 ? new PromotionVoucherDiscountDto
                {
                    Code = (vm.VoucherCode ?? string.Empty).Trim().ToUpperInvariant(),
                    MinOrderValue = vm.VoucherMinOrderValue ?? 0,
                    DiscountAmount = vm.VoucherDiscountAmount ?? 0,
                    UsageLimit = vm.VoucherUsageLimit,
                    PerMemberLimit = vm.VoucherPerMemberLimit,
                    MemberOnly = vm.VoucherMemberOnly
                } : null
            };

            var result = await _apiClient.UpdatePromotionAsync(id, dto);
            if (result.Success)
            {
                TempData["ToastMessage"] = $"Cập nhật chương trình khuyến mãi '{dto.Name}' thành công!";
                TempData["ToastType"] = "success";
                return RedirectToAction(nameof(Index));
            }

            ModelState.AddModelError(string.Empty, result.Message ?? "Đã xảy ra lỗi khi cập nhật chương trình khuyến mãi.");
            return View(vm);
        }

        /// <summary>
        /// Tìm kiếm sách theo từ khóa có phân trang phục vụ cấu hình khuyến mãi (AJAX - Admin)
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> SearchBooks(string? keyword, int page = 1, int pageSize = BookKiosk.CMS.Models.Common.IPagination.ListPageSize,
            int? categoryId = null, int? areaId = null, decimal? sellingPriceMin = null,
            decimal? sellingPriceMax = null, bool? availableOnly = null)
        {
            if (!IsAdmin)
            {
                return Json(new { success = false, message = "Bạn không có quyền thực hiện chức năng này." });
            }

            try
            {
                var result = await _apiClient.GetBooksAsync(page: Math.Max(1, page), pageSize: BookKiosk.CMS.Models.Common.IPagination.ListPageSize,
                    keyword: keyword?.Trim(), categoryId: categoryId, areaId: areaId,
                    sellingPriceMin: sellingPriceMin, sellingPriceMax: sellingPriceMax, availableOnly: availableOnly);
                if (result.Success && result.Data != null)
                {
                    return Json(new
                    {
                        success = true,
                        items = result.Data.Items.Select(b => new
                        {
                            bookId = b.BookId,
                            title = b.Title,
                            barcode = b.Barcode,
                            sellingPrice = b.SellingPrice,
                            stockQuantity = b.StockQuantity,
                            author = b.Author
                        }),
                        totalCount = result.Data.TotalCount,
                        page = result.Data.Page,
                        pageSize = result.Data.PageSize,
                        totalPages = result.Data.TotalPages,
                        hasNextPage = result.Data.HasNextPage,
                        hasPreviousPage = result.Data.HasPreviousPage
                    });
                }
                return Json(new { success = false, message = result.Message ?? "Không tìm thấy ấn phẩm sách." });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Lỗi khi tìm kiếm sách trong Promotions");
                return Json(new { success = false, message = "Lỗi khi tra cứu danh mục sách." });
            }
        }

        /// <summary>
        /// Bật/Tắt trạng thái kích hoạt khuyến mãi nhanh chóng (AJAX / POST - Chỉ Admin)
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ToggleActive(int id, bool isActive)
        {
            if (!IsAdmin)
            {
                return Json(new { success = false, message = "Bạn không có quyền thực hiện chức năng này." });
            }

            var result = await _apiClient.TogglePromotionActiveAsync(id, isActive);
            if (result.Success)
            {
                var actionText = isActive ? "Kích hoạt" : "Tạm ngưng";
                return Json(new { success = true, message = $"{actionText} chương trình khuyến mãi thành công!" });
            }

            return Json(new { success = false, message = result.Message ?? "Không thể thay đổi trạng thái khuyến mãi." });
        }

        /// <summary>
        /// Ngưng áp dụng / Vô hiệu hóa chương trình khuyến mãi (Chỉ Admin)
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Delete(int id)
        {
            if (!IsAdmin)
            {
                TempData["ToastMessage"] = "Bạn không có quyền thực hiện chức năng này.";
                TempData["ToastType"] = "error";
                return RedirectToAction(nameof(Index));
            }

            var result = await _apiClient.DeletePromotionAsync(id);
            if (result.Success)
            {
                TempData["ToastMessage"] = "Đã ngưng áp dụng chương trình khuyến mãi thành công.";
                TempData["ToastType"] = "success";
            }
            else
            {
                TempData["ToastMessage"] = result.Message ?? "Không thể ngưng chương trình khuyến mãi.";
                TempData["ToastType"] = "error";
            }

            return RedirectToAction(nameof(Index));
        }

        #region Private Helpers

        private void ValidatePromotionRules(PromotionFormViewModel vm)
        {
            if (vm.EndDate < vm.StartDate)
            {
                ModelState.AddModelError(nameof(vm.EndDate), "Ngày kết thúc phải diễn ra sau hoặc cùng ngày với ngày bắt đầu.");
            }

            if (vm.PromotionType == 1) // OrderDiscount
            {
                if (vm.OrderDiscountTiers.Count != 3 || !vm.OrderDiscountTiers.Select(t => t.TierLevel).OrderBy(x => x).SequenceEqual(new[] { 1, 2, 3 }))
                {
                    ModelState.AddModelError(nameof(vm.OrderDiscountTiers), "Phải cấu hình đủ ba mức 1, 2, 3.");
                }
                else
                {
                    var tiers = vm.OrderDiscountTiers.OrderBy(t => t.TierLevel).ToList();
                    for (var i = 0; i < tiers.Count; i++)
                    {
                        var tier = tiers[i];
                        if (!tier.MinOrderValue.HasValue || !tier.DiscountAmount.HasValue || tier.MinOrderValue <= 0 ||
                            tier.DiscountAmount <= 0 || decimal.Truncate(tier.MinOrderValue.Value) != tier.MinOrderValue ||
                            decimal.Truncate(tier.DiscountAmount.Value) != tier.DiscountAmount || tier.DiscountAmount >= tier.MinOrderValue)
                            ModelState.AddModelError($"OrderDiscountTiers[{i}]", "Ngưỡng và tiền giảm phải là số nguyên VND dương; tiền giảm nhỏ hơn ngưỡng.");
                    }
                    if (!(tiers[0].MinOrderValue < tiers[1].MinOrderValue && tiers[1].MinOrderValue < tiers[2].MinOrderValue) ||
                        !(tiers[0].DiscountAmount < tiers[1].DiscountAmount && tiers[1].DiscountAmount < tiers[2].DiscountAmount))
                        ModelState.AddModelError(nameof(vm.OrderDiscountTiers), "Ngưỡng và tiền giảm phải tăng dần theo mức.");
                }
            }
            else if (vm.PromotionType == 3)
            {
                var code = (vm.VoucherCode ?? string.Empty).Trim().ToUpperInvariant();
                if (!System.Text.RegularExpressions.Regex.IsMatch(code, "^[A-Z0-9_-]{4,32}$"))
                    ModelState.AddModelError(nameof(vm.VoucherCode), "Mã voucher dài 4–32 ký tự, chỉ gồm A-Z, 0-9, - hoặc _.");
                if (!vm.VoucherMinOrderValue.HasValue || !vm.VoucherDiscountAmount.HasValue ||
                    vm.VoucherMinOrderValue <= 0 || vm.VoucherDiscountAmount <= 0 ||
                    vm.VoucherDiscountAmount >= vm.VoucherMinOrderValue ||
                    decimal.Truncate(vm.VoucherMinOrderValue.Value) != vm.VoucherMinOrderValue ||
                    decimal.Truncate(vm.VoucherDiscountAmount.Value) != vm.VoucherDiscountAmount)
                    ModelState.AddModelError(nameof(vm.VoucherDiscountAmount), "Ngưỡng voucher phải lớn hơn tiền giảm và là số nguyên VND dương.");
                if (vm.VoucherUsageLimit is < 1 || vm.VoucherPerMemberLimit is < 1)
                    ModelState.AddModelError(nameof(vm.VoucherUsageLimit), "Giới hạn lượt nếu có phải >= 1.");
                if (vm.VoucherPerMemberLimit.HasValue && !vm.VoucherMemberOnly)
                    ModelState.AddModelError(nameof(vm.VoucherMemberOnly), "Giới hạn theo thành viên yêu cầu bật MemberOnly.");
            }
            else if (vm.PromotionType == 2) // ProductDiscount
            {
                if (vm.ProductDiscounts == null || vm.ProductDiscounts.Count == 0)
                {
                    ModelState.AddModelError(string.Empty, "Vui lòng chọn ít nhất một ấn phẩm sách áp dụng mức giảm giá.");
                }
                else
                {
                    var duplicates = vm.ProductDiscounts.GroupBy(x => x.BookId).Where(g => g.Count() > 1).ToList();
                    if (duplicates.Count > 0)
                    {
                        ModelState.AddModelError(string.Empty, $"Trùng lặp ấn phẩm sách trong cấu hình giảm giá (Mã sách: {string.Join(", ", duplicates.Select(d => d.Key))}).");
                    }

                    for (int i = 0; i < vm.ProductDiscounts.Count; i++)
                    {
                        var item = vm.ProductDiscounts[i];
                        if (item.BookId <= 0)
                        {
                            ModelState.AddModelError($"ProductDiscounts[{i}].BookId", "Mã ấn phẩm sách không hợp lệ.");
                        }

                        if (item.DiscountAmount <= 0)
                        {
                            ModelState.AddModelError($"ProductDiscounts[{i}].DiscountAmount", $"Số tiền giảm cho sách #{item.BookId} phải lớn hơn 0 đồng.");
                        }
                        else if (decimal.Truncate(item.DiscountAmount) != item.DiscountAmount)
                        {
                            ModelState.AddModelError($"ProductDiscounts[{i}].DiscountAmount", $"Số tiền giảm cho sách #{item.BookId} phải là số nguyên (VNĐ).");
                        }
                    }
                }
            }
            else
            {
                ModelState.AddModelError(nameof(vm.PromotionType), "Loại khuyến mãi không hợp lệ.");
            }
        }

        #endregion
    }
}
