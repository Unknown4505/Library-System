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

public sealed class AppliedPromotionDto
{
    public int PromotionId { get; set; }
    public string PromotionName { get; set; } = string.Empty;
    public PromotionType PromotionType { get; set; }
    public decimal DiscountAmount { get; set; }
    public int? AppliedTierLevel { get; set; }
    public decimal? AppliedMinOrderValue { get; set; }
    public string? VoucherCode { get; set; }
}

public sealed class CheckoutLinePricingDto
{
    public int BookId { get; set; }
    public string BookTitle { get; set; } = string.Empty;
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal ProductDiscountPerUnit { get; set; }
    public decimal ProductDiscountAmount { get; set; }
    public decimal LineTotal { get; set; }
}

public sealed class VoucherValidationDto
{
    public bool Requested { get; set; }
    public bool IsValid { get; set; }
    public string? Code { get; set; }
    public string? ReasonCode { get; set; }
    public string? Message { get; set; }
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
    public List<AppliedPromotionDto> AppliedPromotions { get; set; } = new();
    public List<CheckoutLinePricingDto> Lines { get; set; } = new();
    public decimal ProductDiscountAmount { get; set; }
    public decimal OrderDiscountAmount { get; set; }
    public decimal AutomaticDiscountAmount { get; set; }
    public decimal AutomaticDiscountRate { get; set; }
    public bool VoucherAllowed { get; set; }
    public string? VoucherBlockReason { get; set; }
    public VoucherValidationDto VoucherValidation { get; set; } = new();
    public decimal VoucherDiscountAmount { get; set; }
    public decimal RemainingBeforePoints { get; set; }
    public int? AvailablePoints { get; set; }
    public int MaxPointsAllowed { get; set; }
    public int PointsUsed { get; set; }
    public bool CheckoutEligible { get; set; }
    public List<string> ValidationMessages { get; set; } = new();
    public string QuoteToken { get; set; } = string.Empty;
}
