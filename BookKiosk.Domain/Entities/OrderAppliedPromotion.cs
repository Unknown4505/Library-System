using BookKiosk.Domain.Enums;

namespace BookKiosk.Domain.Entities;

/// <summary>Immutable promotion snapshot captured when an order is created.</summary>
public sealed class OrderAppliedPromotion
{
    public int OrderAppliedPromotionId { get; set; }
    public int OrderId { get; set; }
    public int? PromotionId { get; set; }
    public PromotionType PromotionTypeAtTime { get; set; }
    public string PromotionNameAtTime { get; set; } = string.Empty;
    public decimal DiscountAmount { get; set; }
    public int? TierLevelAtTime { get; set; }
    public decimal? MinOrderValueAtTime { get; set; }
    public string? VoucherCodeAtTime { get; set; }

    public Order Order { get; set; } = null!;
    public Promotion? Promotion { get; set; }
}
