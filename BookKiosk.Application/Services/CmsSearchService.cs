using BookKiosk.Application.DTOs.Books;
using BookKiosk.Application.DTOs.Common;
using BookKiosk.Application.DTOs.HR;
using BookKiosk.Application.DTOs.Inventory;
using BookKiosk.Application.DTOs.Search;
using BookKiosk.Application.Interfaces.Repositories;

namespace BookKiosk.Application.Services;

public interface ICmsSearchService
{
    Task<PaginatedResultDto<BookDto>> BooksAsync(BookManagementSearchFilter filter);
    Task<PaginatedResultDto<MemberManagementItemDto>> MembersAsync(MemberManagementSearchFilter filter);
    Task<PaginatedResultDto<ImportReceiptDto>> ReceiptsAsync(ReceiptSearchFilter filter);
    Task<PaginatedResultDto<StockItemDto>> StockAsync(StockSearchFilter filter);
    Task<PaginatedResultDto<PromotionSearchItemDto>> PromotionsAsync(PromotionSearchFilter filter);
    Task<PaginatedResultDto<RedemptionSearchItemDto>> RedemptionsAsync(int promotionId, RedemptionSearchFilter filter);
    Task<PointHistorySearchResultDto> PointHistoryAsync(int memberId, PointHistorySearchFilter filter);
    Task<PaginatedResultDto<CatalogSearchItemDto>> CategoriesAsync(CatalogSearchFilter filter);
    Task<PaginatedResultDto<CatalogSearchItemDto>> AreasAsync(CatalogSearchFilter filter);
    Task<PaginatedResultDto<SupplierSearchItemDto>> SuppliersAsync(SupplierSearchFilter filter);
    Task<PaginatedResultDto<WorkShiftDto>> WorkShiftsAsync(WorkShiftManagementSearchFilter filter);
    Task<PaginatedResultDto<SalaryPaymentDto>> SalaryAsync(SalaryManagementSearchFilter filter, int? actorUserId = null);
}

public sealed class CmsSearchService(ICmsSearchRepository repository) : ICmsSearchService
{
    public Task<PaginatedResultDto<BookDto>> BooksAsync(BookManagementSearchFilter f) { Validate(f); Money(f.SellingPriceMin, f.SellingPriceMax); Money(f.CostPriceMin, f.CostPriceMax); Range(f.MinAvailableStock, f.MaxAvailableStock); return repository.BooksAsync(f); }
    public Task<PaginatedResultDto<MemberManagementItemDto>> MembersAsync(MemberManagementSearchFilter f) { Validate(f); Range(f.MinPoints, f.MaxPoints); Dates(f.RegistrationFrom, f.RegistrationTo); return repository.MembersAsync(f); }
    public Task<PaginatedResultDto<ImportReceiptDto>> ReceiptsAsync(ReceiptSearchFilter f) { Validate(f); Money(f.TotalAmountMin, f.TotalAmountMax); Range(f.TotalQuantityMin, f.TotalQuantityMax); Dates(f.FromDate, f.ToDate); return repository.ReceiptsAsync(f); }
    public Task<PaginatedResultDto<StockItemDto>> StockAsync(StockSearchFilter f) { Validate(f); Range(f.PhysicalStockMin, f.PhysicalStockMax); Range(f.ReservedStockMin, f.ReservedStockMax); Range(f.AvailableStockMin, f.AvailableStockMax); return repository.StockAsync(f); }
    public Task<PaginatedResultDto<PromotionSearchItemDto>> PromotionsAsync(PromotionSearchFilter f) { Validate(f); Dates(f.EffectiveFrom, f.EffectiveTo); return repository.PromotionsAsync(f); }
    public Task<PaginatedResultDto<RedemptionSearchItemDto>> RedemptionsAsync(int id, RedemptionSearchFilter f) { Positive(id); Validate(f); Dates(f.CreatedFrom, f.CreatedTo); Dates(f.RedeemedFrom, f.RedeemedTo); Dates(f.ReleasedFrom, f.ReleasedTo); return repository.RedemptionsAsync(id, f); }
    public Task<PointHistorySearchResultDto> PointHistoryAsync(int id, PointHistorySearchFilter f) { Positive(id); Validate(f); Range(f.MinPoints, f.MaxPoints, allowNegative: true); Dates(f.FromDate, f.ToDate); return repository.PointHistoryAsync(id, f); }
    public Task<PaginatedResultDto<CatalogSearchItemDto>> CategoriesAsync(CatalogSearchFilter f) { Validate(f); Range(f.BookCountMin, f.BookCountMax); return repository.CategoriesAsync(f); }
    public Task<PaginatedResultDto<CatalogSearchItemDto>> AreasAsync(CatalogSearchFilter f) { Validate(f); Range(f.BookCountMin, f.BookCountMax); return repository.AreasAsync(f); }
    public Task<PaginatedResultDto<SupplierSearchItemDto>> SuppliersAsync(SupplierSearchFilter f) { Validate(f); Range(f.ReceiptCountMin, f.ReceiptCountMax); Dates(f.LastImportFrom, f.LastImportTo); return repository.SuppliersAsync(f); }
    public Task<PaginatedResultDto<WorkShiftDto>> WorkShiftsAsync(WorkShiftManagementSearchFilter f) { Validate(f); Dates(f.FromDate, f.ToDate); return repository.WorkShiftsAsync(f); }
    public Task<PaginatedResultDto<SalaryPaymentDto>> SalaryAsync(SalaryManagementSearchFilter f, int? actor = null) { Validate(f); Money(f.NetSalaryMin, f.NetSalaryMax); Dates(f.PaidFrom, f.PaidTo); return repository.SalaryAsync(f, actor); }

    private static void Validate(CmsSearchFilter f)
    {
        f.Keyword = string.IsNullOrWhiteSpace(f.Keyword) ? null : f.Keyword.Trim();
        if (f.Keyword?.Length > 200) throw new ArgumentException("Từ khóa tối đa 200 ký tự.");
        (f.Page, f.PageSize) = PaginationGuard.Normalize(f.Page, f.PageSize, 10, 100);
    }
    private static void Money(decimal? min, decimal? max)
    {
        if (min < 0 || max < 0 || min.HasValue && decimal.Truncate(min.Value) != min || max.HasValue && decimal.Truncate(max.Value) != max) throw new ArgumentException("Khoảng tiền phải là số nguyên VND không âm.");
        if (min > max) throw new ArgumentException("Giá trị tối thiểu không được lớn hơn tối đa.");
    }
    private static void Range(int? min, int? max, bool allowNegative = false)
    {
        if (!allowNegative && (min < 0 || max < 0)) throw new ArgumentException("Khoảng số không được âm.");
        if (min > max) throw new ArgumentException("Giá trị tối thiểu không được lớn hơn tối đa.");
    }
    private static void Dates(DateOnly? from, DateOnly? to) { if (from > to) throw new ArgumentException("Ngày bắt đầu không được sau ngày kết thúc."); }
    private static void Positive(int id) { if (id <= 0) throw new ArgumentException("Mã đối tượng không hợp lệ."); }
}
