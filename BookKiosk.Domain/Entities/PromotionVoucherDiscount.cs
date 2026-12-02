namespace BookKiosk.Domain.Entities;

public sealed class PromotionVoucherDiscount
{
    public int PromotionId { get; set; }
    public string Code { get; set; } = string.Empty;
    public decimal MinOrderValue { get; set; }
    public decimal DiscountAmount { get; set; }
    public int? UsageLimit { get; set; }
    public int? PerMemberLimit { get; set; }
    public bool MemberOnly { get; set; }

    public Promotion? Promotion { get; set; }
    public ICollection<VoucherRedemption> Redemptions { get; set; } = new List<VoucherRedemption>();
}
