using BookKiosk.Domain.Entities;
using BookKiosk.Domain.Enums;
using BookKiosk.Application.DTOs.Reports;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace BookKiosk.Application.Interfaces.Repositories;

public interface IUnitOfWork : System.IDisposable
{
    Task BeginTransactionAsync();
    Task BeginTransactionAsync(System.Data.IsolationLevel isolationLevel);
    Task CommitAsync();
    Task RollbackAsync();
    Task<int> SaveChangesAsync();
}

public interface IUserRepository
{
    Task<User?> GetByUsernameAsync(string username);
    Task<User?> GetByIdAsync(int id);
    Task<(IEnumerable<User> Items, int TotalCount)> GetUsersPagedAsync(
        int page, int pageSize, string? keyword, UserRole? role, bool? isActive);
    Task AddAsync(User user);
    Task UpdateAsync(User user);
    Task<bool> ExistsByUsernameAsync(string username);
    Task<int> CountActiveAdminsAsync();
}

public interface ISupplierRepository
{
    Task<IEnumerable<Supplier>> GetAllAsync();
    Task<(IEnumerable<Supplier> Items, int TotalCount)> GetPagedAsync(int page, int pageSize, string? keyword, bool? isActive);
    Task<Supplier?> GetByIdAsync(int id);
    Task<bool> HasLinkedReceiptsAsync(int id);
    Task AddAsync(Supplier supplier);
    Task UpdateAsync(Supplier supplier);
    Task DeleteAsync(Supplier supplier);
}

public interface IMemberRepository
{
    Task<Member?> GetByPhoneAsync(string phone);
    Task<Member?> GetByIdAsync(int id);
    Task<bool> CheckPhoneExistsAsync(string phone);
    Task AddAsync(Member member);
    Task<IEnumerable<PointTransaction>> GetPointHistoryAsync(int memberId);
    Task<(IEnumerable<PointTransaction> Items, int TotalCount)> GetPointHistoryPagedAsync(int memberId, int page, int pageSize);
    Task AddPointTransactionAsync(PointTransaction transaction);
    Task<int> GetEarnedPointsForOrderAsync(int orderId);
    Task<bool> TryDeductPointsAsync(int memberId, int points);
    Task AddPointsAsync(int memberId, int points);
}

public interface IPromotionRepository
{
    Task<IEnumerable<Promotion>> GetAllActiveAsync();
    Task<IEnumerable<Promotion>> GetAllAsync();
    Task<(IEnumerable<Promotion> Items, int TotalCount)> GetPagedAsync(int page, int pageSize);
    Task<IReadOnlyDictionary<int, (int Reserved, int Redeemed)>> GetVoucherUsageByPromotionIdsAsync(
        IEnumerable<int> promotionIds);
    Task<Promotion?> GetByIdAsync(int id);
    Task AddAsync(Promotion promotion);
    Task<bool> ToggleActiveAsync(int id, bool isActive);
    Task<List<int>> GetExistingBookIdsAsync(IEnumerable<int> bookIds);
    Task ClearPromotionDetailsAsync(int promotionId);
    Task<PromotionVoucherDiscount?> GetVoucherByCodeAsync(string normalizedCode, bool forUpdate = false);
    Task<bool> VoucherCodeExistsAsync(string normalizedCode, int? excludePromotionId = null);
    Task<(int Reserved, int Redeemed)> GetVoucherUsageAsync(int promotionId, int? memberId = null);
    Task AddVoucherRedemptionAsync(VoucherRedemption redemption);
    Task<bool> TransitionVoucherRedemptionAsync(int orderId, VoucherRedemptionStatus from, VoucherRedemptionStatus to, System.DateTime changedAt);
    Task<bool> HasPromotionHistoryAsync(int promotionId);
    Task<(IEnumerable<VoucherRedemption> Items, int TotalCount)> GetVoucherRedemptionsAsync(int promotionId, int page, int pageSize);
}

public interface IReportRepository
{
    Task<object> GetRevenueByMonthAsync(int year);
    Task<object> GetTopSellingBooksAsync(int top);
    Task<AnalyticsReportDto> GetAnalyticsAsync(string section, ResolvedReportPeriod period, ReportPeriodFilter filter, int? routeBookId = null, bool includeDetails = true);
    Task<ReportDetailsDto> GetAnalyticsExportDetailsAsync(string section, ResolvedReportPeriod period, ReportPeriodFilter filter, int? routeBookId = null);
}

public interface IInventoryRepository
{
    Task AddImportReceiptAsync(ImportReceipt receipt);
    Task<Book?> GetBookByIdAsync(int bookId);
    Task<(IEnumerable<Book> Items, int TotalCount)> GetStockPagedAsync(bool lowOnly, string? keyword, int page, int pageSize);
    Task<bool> IsSupplierActiveAsync(int supplierId);
    Task<bool> AdjustStockAsync(int bookId, int actualQuantity);
    Task<(IEnumerable<ImportReceipt> Items, int TotalCount)> GetReceiptsPagedAsync(int? supplierId, System.DateTime? fromDate, System.DateTime? toDate, int page, int pageSize);
    Task<ImportReceipt?> GetReceiptDetailAsync(int id);
}

public interface IOrderRepository
{
    Task<Dictionary<int, Book>> GetBooksByIdsAsync(IEnumerable<int> bookIds);
    Task IncreaseReservedQuantityAsync(int bookId, int quantity);
    Task DecreaseStockAndReservedQuantityAsync(int bookId, int quantity);
    Task AddOrderAsync(Order order);
    Task<bool> TryIncreaseReservedQuantityAsync(int bookId, int quantity);
    Task<bool> TryTransitionOrderStatusAsync(int orderId, BookKiosk.Domain.Enums.OrderStatus fromStatus, BookKiosk.Domain.Enums.OrderStatus toStatus, System.DateTime? completedAt = null);
    // Atomic Paid transition must bind the persisted total to the amount being paid.
    Task<bool> TryPayOrderAsync(int orderId, decimal expectedTotalAmount, System.DateTime completedAt);
    Task<Order?> GetPendingOrderByCodeAsync(string orderCode);
    Task<Order?> GetOrderByCodeAsync(string orderCode);
    Task<Order?> GetOrderByIdAsync(int orderId);
    /// <summary>Đọc trạng thái order mới nhất từ DB, bỏ qua EF tracking cache. Dùng sau rollback để xác định trạng thái thật (F01).</summary>
    Task<Order?> GetOrderByCodeNoTrackingAsync(string orderCode);
    // Requires an active transaction; lock persisted amount until reconciliation commits/rolls back.
    Task<Order?> GetOrderForPaymentReconciliationAsync(string orderCode);
    /// <summary>Đọc dữ liệu hóa đơn snapshot cho đơn hàng đã thanh toán kèm OrderDetails và Book (AsNoTracking).</summary>
    Task<Order?> GetReceiptOrderByIdAsync(int orderId);
    Task ReleaseReservedQuantityAsync(int bookId, int quantity);
    Task<(IEnumerable<Order> Items, int TotalCount)> GetOrdersPagedAsync(System.DateTime? fromDate, System.DateTime? toDate, BookKiosk.Domain.Enums.OrderStatus? status, BookKiosk.Domain.Enums.SaleChannel? channel, BookKiosk.Domain.Enums.PaymentMethod? paymentMethod, string? keyword, bool? needsSupportOnly, int page, int pageSize);
    Task<Order?> GetOrderDetailWithRelationsAsync(int orderId);
}

public interface IPaymentRepository
{
    Task<bool> CheckTransactionExistsAsync(string referenceCode);
    Task<PaymentTransaction?> GetByReferenceCodeAsync(string referenceCode);
    Task AddTransactionAsync(PaymentTransaction transaction);
}

public interface IKioskRepository
{
    Task<Kiosk?> GetByIdAsync(int id);
    Task AddIncidentAsync(KioskIncident incident);
    Task<KioskIncident?> GetOpenIncidentAsync(int kioskId, string errorCode);
}
