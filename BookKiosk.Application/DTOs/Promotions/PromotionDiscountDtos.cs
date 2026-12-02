namespace BookKiosk.Application.DTOs.Promotions;

public sealed class PromotionOrderDiscountDto
{
    public decimal MinOrderValue { get; set; }
    public decimal DiscountAmount { get; set; }
}

public sealed class PromotionOrderDiscountTierDto
{
    public int TierLevel { get; set; }
    public decimal MinOrderValue { get; set; }
    public decimal DiscountAmount { get; set; }
}

public sealed class PromotionProductDiscountDto
{
    public int BookId { get; set; }
    public decimal DiscountAmount { get; set; }
}

public sealed class PromotionVoucherDiscountDto
{
    public string Code { get; set; } = string.Empty;
    public decimal MinOrderValue { get; set; }
    public decimal DiscountAmount { get; set; }
    public int? UsageLimit { get; set; }
    public int? PerMemberLimit { get; set; }
    public bool MemberOnly { get; set; }
    public int ReservedCount { get; set; }
    public int RedeemedCount { get; set; }
    public int? AvailableCount => UsageLimit.HasValue ? Math.Max(0, UsageLimit.Value - ReservedCount - RedeemedCount) : null;
}

public sealed class VoucherRedemptionDto
{
    public int VoucherRedemptionId { get; set; }
    public int PromotionId { get; set; }
    public int OrderId { get; set; }
    public string OrderCode { get; set; } = string.Empty;
    public int? MemberId { get; set; }
    public string? MemberName { get; set; }
    public int Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? RedeemedAt { get; set; }
    public DateTime? ReleasedAt { get; set; }
}
