using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using BookKiosk.CMS.Models.Promotions;
using BookKiosk.CMS.Models.Common;
using BookKiosk.Application.DTOs.Search;
using BookKiosk.Domain.Enums;

namespace BookKiosk.CMS.ViewModels.Promotions
{
    public class PromotionListViewModel
    {
        public PaginatedResult<PromotionSearchItemDto> Results { get; set; } = new();
        public string? Keyword { get; set; }
        public string CurrentStatus { get; set; } = "all"; // all, active, upcoming, expired, inactive
        public PromotionType? PromotionType { get; set; }
        public DateOnly? EffectiveFrom { get; set; }
        public DateOnly? EffectiveTo { get; set; }
        public VoucherQuotaStatus? VoucherQuota { get; set; }
        public bool? MemberOnly { get; set; }
        public int Page { get; set; } = 1;
        
        public int? TotalCount { get; set; }
        public int? ActiveCount { get; set; }
        public int? UpcomingCount { get; set; }
        public int? ExpiredCount { get; set; }
        public int? InactiveCount { get; set; }

        public bool IsAdmin { get; set; }
        public string? LoadError { get; set; }
    }

    public class ProductDiscountItemViewModel
    {
        public int BookId { get; set; }
        public string BookTitle { get; set; } = string.Empty;
        public string? Barcode { get; set; }
        public decimal SellingPrice { get; set; }
        public int StockQuantity { get; set; }
        [BookKiosk.CMS.Models.Common.VndAmount]
        public decimal DiscountAmount { get; set; } = 10000;
    }

    public sealed class RedemptionListViewModel
    {
        public int PromotionId { get; set; }
        public string PromotionName { get; set; } = string.Empty;
        public PaginatedResult<RedemptionSearchItemDto> Results { get; set; } = new();
        public string? Keyword { get; set; }
        public VoucherRedemptionStatus? Status { get; set; }
        public bool? IsMember { get; set; }
        public DateOnly? CreatedFrom { get; set; }
        public DateOnly? CreatedTo { get; set; }
        public DateOnly? RedeemedFrom { get; set; }
        public DateOnly? RedeemedTo { get; set; }
        public DateOnly? ReleasedFrom { get; set; }
        public DateOnly? ReleasedTo { get; set; }
        public int Page { get; set; } = 1;
    }

    public class OrderDiscountTierViewModel
    {
        public int TierLevel { get; set; }
        public decimal? MinOrderValue { get; set; }
        public decimal? DiscountAmount { get; set; }
    }

    public class PromotionFormViewModel
    {
        public int PromotionId { get; set; }

        [Required(ErrorMessage = "Tên chương trình khuyến mãi không được để trống")]
        [MaxLength(255, ErrorMessage = "Tên chương trình tối đa 255 ký tự")]
        [Display(Name = "Tên chương trình khuyến mãi")]
        public string Name { get; set; } = string.Empty;

        [MaxLength(500, ErrorMessage = "Mô tả thể lệ tối đa 500 ký tự")]
        [Display(Name = "Mô tả thể lệ / Điều kiện")]
        public string? Description { get; set; }

        [Required(ErrorMessage = "Vui lòng chọn loại hình khuyến mãi")]
        [Display(Name = "Hình thức khuyến mãi")]
        public int PromotionType { get; set; } = 1;

        [Required(ErrorMessage = "Ngày bắt đầu áp dụng không được để trống")]
        [Display(Name = "Ngày bắt đầu")]
        public DateTime StartDate { get; set; } = DateTime.Today;

        [Required(ErrorMessage = "Ngày kết thúc áp dụng không được để trống")]
        [Display(Name = "Ngày kết thúc")]
        public DateTime EndDate { get; set; } = DateTime.Today.AddMonths(1);

        public string? OriginalStartDateUtc { get; set; }
        public string? OriginalEndDateUtc { get; set; }

        [Display(Name = "Kích hoạt hiệu lực")]
        public bool IsActive { get; set; } = true;

        // --- Cấu hình cho Loại 1: Giảm theo Hóa đơn (OrderDiscount) ---
        [Display(Name = "Giá trị đơn hàng tối thiểu (VNĐ)")]
        [BookKiosk.CMS.Models.Common.VndAmount]
        public decimal? OrderMinOrderValue { get; set; } = 0;

        [Display(Name = "Mức giảm đơn hàng (VNĐ)")]
        [BookKiosk.CMS.Models.Common.VndAmount]
        public decimal? OrderDiscountAmount { get; set; } = 10000;
        public List<OrderDiscountTierViewModel> OrderDiscountTiers { get; set; } = new()
        {
            new() { TierLevel = 1 }, new() { TierLevel = 2 }, new() { TierLevel = 3 }
        };

        // --- Cấu hình cho Loại 2: Giảm theo Sách (ProductDiscount) ---
        public List<ProductDiscountItemViewModel> ProductDiscounts { get; set; } = new();

        public string? VoucherCode { get; set; }
        public decimal? VoucherMinOrderValue { get; set; }
        public decimal? VoucherDiscountAmount { get; set; }
        public int? VoucherUsageLimit { get; set; }
        public int? VoucherPerMemberLimit { get; set; }
        public bool VoucherMemberOnly { get; set; }
        public bool IsLegacyOrderDiscount { get; set; }

        public bool IsEditMode => PromotionId > 0;
    }
}
