using System;
using System.Collections.Generic;
using BookKiosk.Domain.Enums;

namespace BookKiosk.Domain.Entities;

public class Order : BaseEntity
{
    public int OrderId { get; set; }
    public string OrderCode { get; set; } = string.Empty;
    public SaleChannel SaleChannel { get; set; }
    public OrderStatus OrderStatus { get; set; }
    public PaymentMethod PaymentMethod { get; set; }
    
    public int? UserId { get; set; }
    public int? EmployeeShiftAssignmentId { get; set; }
    public int? KioskId { get; set; }
    public string? EmployeeCodeAtTime { get; set; }
    public string? EmployeeNameAtTime { get; set; }
    public int? MemberId { get; set; }
    public int? PromotionId { get; set; }
    public string? PromotionNameAtTime { get; set; }
    public PromotionType? PromotionTypeAtTime { get; set; }
    public int? PromotionTierLevelAtTime { get; set; }
    public decimal? PromotionMinOrderValueAtTime { get; set; }
    public string? VoucherCodeAtTime { get; set; }
    
    public decimal SubTotal { get; set; }
    public decimal DiscountAmount { get; set; }
    public int PointsUsed { get; set; }
    public decimal? PointsUsedAmountAtTime { get; set; }
    public decimal TotalAmount { get; set; }
    public DateTime? CompletedAt { get; set; }

    public User? CreatedByUser { get; set; }
    public EmployeeShiftAssignment? EmployeeShiftAssignment { get; set; }
    public Kiosk? Kiosk { get; set; }
    public Member? Member { get; set; }
    public Promotion? Promotion { get; set; }

    public ICollection<OrderDetail> OrderDetails { get; set; } = new List<OrderDetail>();
    public ICollection<OrderAppliedPromotion> AppliedPromotions { get; set; } = new List<OrderAppliedPromotion>();
    public ICollection<PaymentTransaction> PaymentTransactions { get; set; } = new List<PaymentTransaction>();
    public VoucherRedemption? VoucherRedemption { get; set; }
}
