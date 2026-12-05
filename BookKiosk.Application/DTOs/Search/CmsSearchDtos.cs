using System.ComponentModel.DataAnnotations;
using BookKiosk.Application.DTOs.Common;
using BookKiosk.Application.DTOs.HR;
using BookKiosk.Domain.Enums;

namespace BookKiosk.Application.DTOs.Search;

public enum SearchSortDirection { Asc = 1, Desc = 2 }
public enum BookStockStatus { Available = 1, LowStock = 2, OutOfStock = 3 }
public enum PromotionRuntimeStatus { Effective = 1, Upcoming = 2, Expired = 3, Inactive = 4 }
public enum VoucherQuotaStatus { Unlimited = 1, Available = 2, Exhausted = 3 }

public abstract class CmsSearchFilter
{
    [MaxLength(200)] public string? Keyword { get; set; }
    [Range(1, int.MaxValue)] public int Page { get; set; } = 1;
    [Range(1, 100)] public int PageSize { get; set; } = 10;
    [MaxLength(40)] public string? Sort { get; set; }
    public SearchSortDirection Direction { get; set; } = SearchSortDirection.Asc;
}

public sealed class BookManagementSearchFilter : CmsSearchFilter
{
    public int? CategoryId { get; set; }
    public int? AreaId { get; set; }
    [MaxLength(255)] public string? Publisher { get; set; }
    public decimal? SellingPriceMin { get; set; }
    public decimal? SellingPriceMax { get; set; }
    public decimal? CostPriceMin { get; set; }
    public decimal? CostPriceMax { get; set; }
    public bool? IsActive { get; set; }
    public BookStockStatus? StockStatus { get; set; }
    public int? MinAvailableStock { get; set; }
    public int? MaxAvailableStock { get; set; }
}

public sealed class MemberManagementSearchFilter : CmsSearchFilter
{
    public int? MinPoints { get; set; }
    public int? MaxPoints { get; set; }
    public DateOnly? RegistrationFrom { get; set; }
    public DateOnly? RegistrationTo { get; set; }
    public bool? HasTransactions { get; set; }
}

public sealed class ReceiptSearchFilter : CmsSearchFilter
{
    public int? SupplierId { get; set; }
    public int? CreatedByUserId { get; set; }
    public DateOnly? FromDate { get; set; }
    public DateOnly? ToDate { get; set; }
    public decimal? TotalAmountMin { get; set; }
    public decimal? TotalAmountMax { get; set; }
    public int? TotalQuantityMin { get; set; }
    public int? TotalQuantityMax { get; set; }
}

public sealed class StockSearchFilter : CmsSearchFilter
{
    public int? CategoryId { get; set; }
    public int? AreaId { get; set; }
    public bool? IsActive { get; set; }
    public BookStockStatus? StockStatus { get; set; }
    public int? PhysicalStockMin { get; set; }
    public int? PhysicalStockMax { get; set; }
    public int? ReservedStockMin { get; set; }
    public int? ReservedStockMax { get; set; }
    public int? AvailableStockMin { get; set; }
    public int? AvailableStockMax { get; set; }
    public bool LowOnly { get; set; }
}

public sealed class PromotionSearchFilter : CmsSearchFilter
{
    public PromotionType? PromotionType { get; set; }
    public PromotionRuntimeStatus? Status { get; set; }
    public DateOnly? EffectiveFrom { get; set; }
    public DateOnly? EffectiveTo { get; set; }
    public VoucherQuotaStatus? VoucherQuota { get; set; }
    public bool? MemberOnly { get; set; }
}

public sealed class RedemptionSearchFilter : CmsSearchFilter
{
    public VoucherRedemptionStatus? Status { get; set; }
    public bool? IsMember { get; set; }
    public DateOnly? CreatedFrom { get; set; }
    public DateOnly? CreatedTo { get; set; }
    public DateOnly? RedeemedFrom { get; set; }
    public DateOnly? RedeemedTo { get; set; }
    public DateOnly? ReleasedFrom { get; set; }
    public DateOnly? ReleasedTo { get; set; }
}

public sealed class PointHistorySearchFilter : CmsSearchFilter
{
    public PointTransactionType? TransactionType { get; set; }
    public DateOnly? FromDate { get; set; }
    public DateOnly? ToDate { get; set; }
    public int? MinPoints { get; set; }
    public int? MaxPoints { get; set; }
}

public sealed class CatalogSearchFilter : CmsSearchFilter
{
    public bool? IsActive { get; set; }
    public bool? HasBooks { get; set; }
    public int? BookCountMin { get; set; }
    public int? BookCountMax { get; set; }
}

public sealed class SupplierSearchFilter : CmsSearchFilter
{
    public bool? IsActive { get; set; }
    public bool? HasImportReceipts { get; set; }
    public DateOnly? LastImportFrom { get; set; }
    public DateOnly? LastImportTo { get; set; }
    public int? ReceiptCountMin { get; set; }
    public int? ReceiptCountMax { get; set; }
}

public sealed class WorkShiftManagementSearchFilter : CmsSearchFilter
{
    public DateOnly? FromDate { get; set; }
    public DateOnly? ToDate { get; set; }
    public WorkShiftStatus? Status { get; set; }
    public int? EmployeeId { get; set; }
    public int? KioskId { get; set; }
    public bool? AssignmentActive { get; set; }
}

public sealed class SalaryManagementSearchFilter : CmsSearchFilter
{
    public int? EmployeeId { get; set; }
    public EmploymentType? EmploymentType { get; set; }
    public int? PayMonth { get; set; }
    public int? PayYear { get; set; }
    public SalaryPaymentStatus? Status { get; set; }
    public decimal? NetSalaryMin { get; set; }
    public decimal? NetSalaryMax { get; set; }
    public DateOnly? PaidFrom { get; set; }
    public DateOnly? PaidTo { get; set; }
}

public sealed class MemberManagementItemDto
{
    public int MemberId { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string PhoneNumber { get; set; } = string.Empty;
    public int Points { get; set; }
    public DateTime CreatedAt { get; set; }
    public int TransactionCount { get; set; }
    public int OrderCount { get; set; }
}

public sealed class CatalogSearchItemDto
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public bool IsActive { get; set; }
    public int BookCount { get; set; }
    public int ActiveBookCount { get; set; }
}

public sealed class SupplierSearchItemDto
{
    public int SupplierId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? ContactName { get; set; }
    public string? PhoneNumber { get; set; }
    public string? Email { get; set; }
    public string? Address { get; set; }
    public bool IsActive { get; set; }
    public int ReceiptCount { get; set; }
    public DateTime? LastImportAt { get; set; }
}

public sealed class PromotionSearchItemDto
{
    public int PromotionId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public PromotionType PromotionType { get; set; }
    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }
    public bool IsActive { get; set; }
    public string? VoucherCode { get; set; }
    public bool? MemberOnly { get; set; }
    public int? UsageLimit { get; set; }
    public int ReservedCount { get; set; }
    public int RedeemedCount { get; set; }
    public int ProductCount { get; set; }
    public int TierCount { get; set; }
}

public sealed class RedemptionSearchItemDto
{
    public int VoucherRedemptionId { get; set; }
    public int PromotionId { get; set; }
    public int OrderId { get; set; }
    public string OrderCode { get; set; } = string.Empty;
    public int? MemberId { get; set; }
    public string? MemberName { get; set; }
    public string? MemberPhone { get; set; }
    public VoucherRedemptionStatus Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? RedeemedAt { get; set; }
    public DateTime? ReleasedAt { get; set; }
}

public sealed class PointHistorySearchItemDto
{
    public int PointTransactionId { get; set; }
    public int MemberId { get; set; }
    public int? OrderId { get; set; }
    public string? OrderCode { get; set; }
    public PointTransactionType Type { get; set; }
    public int Points { get; set; }
    public string? Description { get; set; }
    public DateTime CreatedAt { get; set; }
}

public sealed class PointHistorySearchResultDto : PaginatedResultDto<PointHistorySearchItemDto>
{
    public int TotalEarnedPoints { get; set; }
    public int TotalRedeemedPoints { get; set; }
}
