namespace BookKiosk.Domain.Entities;

public sealed class PromotionOrderDiscountTier
{
    public int PromotionId { get; set; }
    public int TierLevel { get; set; }
    public decimal MinOrderValue { get; set; }
    public decimal DiscountAmount { get; set; }

    public Promotion? Promotion { get; set; }
}
