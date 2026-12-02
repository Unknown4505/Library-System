using BookKiosk.Domain.Enums;

namespace BookKiosk.Application.DTOs.Order;

public sealed class CheckoutPreviewRequestDto
{
    public int? MemberId { get; set; }
    public int? PromotionId { get; set; }
    public string? VoucherCode { get; set; }
    public int PointsToUse { get; set; }
    public List<CheckoutItemDto> Items { get; set; } = new();
}

public sealed class CheckoutPreviewResponseDto
{
    public decimal SubTotal { get; set; }
    public int? PromotionId { get; set; }
    public string? PromotionName { get; set; }
    public PromotionType? PromotionType { get; set; }
    public int? AppliedTierLevel { get; set; }
    public decimal? AppliedMinOrderValue { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal PointsUsedAmount { get; set; }
    public decimal TotalAmount { get; set; }
    public decimal? NextTierMinOrderValue { get; set; }
    public decimal? RemainingAmountToNextTier { get; set; }
    public bool? VoucherValid { get; set; }
}
