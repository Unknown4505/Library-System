using BookKiosk.Application.DTOs.Books;
using BookKiosk.Application.DTOs.Common;
using BookKiosk.Application.DTOs.HR;
using BookKiosk.Application.DTOs.Inventory;
using BookKiosk.Application.DTOs.Search;

namespace BookKiosk.Application.Interfaces.Repositories;

public interface ICmsSearchRepository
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
