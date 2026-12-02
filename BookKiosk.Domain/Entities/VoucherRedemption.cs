using BookKiosk.Domain.Enums;

namespace BookKiosk.Domain.Entities;

public sealed class VoucherRedemption
{
    public int VoucherRedemptionId { get; set; }
    public int PromotionId { get; set; }
    public int OrderId { get; set; }
    public int? MemberId { get; set; }
    public VoucherRedemptionStatus Status { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? RedeemedAt { get; set; }
    public DateTime? ReleasedAt { get; set; }

    public PromotionVoucherDiscount? Voucher { get; set; }
    public Order? Order { get; set; }
    public Member? Member { get; set; }
}
