using BookKiosk.Application.Interfaces.Repositories;
using BookKiosk.Domain.Entities;
using BookKiosk.Domain.Enums;
using BookKiosk.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace BookKiosk.Infrastructure.Repositories;

public class UnitOfWork : IUnitOfWork
{
    private readonly ApplicationDbContext _context;
    private Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction? _transaction;

    public UnitOfWork(ApplicationDbContext context) => _context = context;

    public async Task BeginTransactionAsync() => _transaction = await _context.Database.BeginTransactionAsync();
    public async Task BeginTransactionAsync(System.Data.IsolationLevel isolationLevel) => _transaction = await _context.Database.BeginTransactionAsync(isolationLevel);
    public async Task CommitAsync()
    {
        var transaction = _transaction;
        _transaction = null;
        if (transaction != null)
        {
            var operationFailed = false;
            try
            {
                await transaction.CommitAsync();
            }
            catch
            {
                operationFailed = true;
                throw;
            }
            finally
            {
                try { await transaction.DisposeAsync(); }
                catch when (operationFailed) { /* Preserve the primary commit failure. */ }
            }
        }
    }

    public async Task RollbackAsync()
    {
        var transaction = _transaction;
        _transaction = null;
        if (transaction != null)
        {
            var operationFailed = false;
            try
            {
                await transaction.RollbackAsync();
            }
            catch
            {
                operationFailed = true;
                throw;
            }
            finally
            {
                try { await transaction.DisposeAsync(); }
                catch when (operationFailed) { /* Preserve the primary rollback failure. */ }
            }
        }
    }
    public async Task<int> SaveChangesAsync() => await _context.SaveChangesAsync();
    public void Dispose()
    {
        var transaction = _transaction;
        _transaction = null;
        transaction?.Dispose();
    }
}

public class MemberRepository : IMemberRepository
{
    private readonly ApplicationDbContext _context;
    public MemberRepository(ApplicationDbContext context) => _context = context;
    public async Task<Member?> GetByPhoneAsync(string phone) => await _context.Members.FirstOrDefaultAsync(m => m.PhoneNumber == phone);
    public async Task<Member?> GetByIdAsync(int id) => await _context.Members.FindAsync(id);
    public async Task<bool> CheckPhoneExistsAsync(string phone) => await _context.Members.AnyAsync(m => m.PhoneNumber == phone);
    public async Task AddAsync(Member member) => await _context.Members.AddAsync(member);
    public async Task<IEnumerable<PointTransaction>> GetPointHistoryAsync(int memberId) => await _context.PointTransactions.Where(p => p.MemberId == memberId).OrderByDescending(p => p.CreatedAt).ToListAsync();
    public async Task<(IEnumerable<PointTransaction> Items, int TotalCount)> GetPointHistoryPagedAsync(int memberId, int page, int pageSize)
    {
        var query = _context.PointTransactions.AsNoTracking().Where(p => p.MemberId == memberId);
        var totalCount = await query.CountAsync();
        var items = await query.OrderByDescending(p => p.CreatedAt).ThenByDescending(p => p.PointTransactionId)
            .Skip(BookKiosk.Application.DTOs.Common.PaginationGuard.Offset(page, pageSize)).Take(pageSize).ToListAsync();
        return (items, totalCount);
    }
    public async Task AddPointTransactionAsync(PointTransaction transaction) => await _context.PointTransactions.AddAsync(transaction);
    public async Task<bool> TryDeductPointsAsync(int memberId, int points)
    {
        var affected = await _context.Members
            .Where(m => m.MemberId == memberId && m.Points >= points)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.Points, m => m.Points - points));
        return affected > 0;
    }
    public async Task AddPointsAsync(int memberId, int points)
    {
        await _context.Members
            .Where(m => m.MemberId == memberId)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.Points, m => m.Points + points));
    }
}

public class UserRepository : IUserRepository
{
    private readonly ApplicationDbContext _context;
    public UserRepository(ApplicationDbContext context) => _context = context;
    public async Task<User?> GetByUsernameAsync(string username) => await _context.Users.FirstOrDefaultAsync(u => u.Username.ToLower() == username.ToLower());
    public async Task<User?> GetByIdAsync(int id) => await _context.Users.FindAsync(id);

    public async Task<(IEnumerable<User> Items, int TotalCount)> GetUsersPagedAsync(
        int page, int pageSize, string? keyword, UserRole? role, bool? isActive)
    {
        var query = _context.Users.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var kw = keyword.Trim().ToLower();
            query = query.Where(u =>
                (u.Username != null && u.Username.ToLower().Contains(kw)) ||
                (u.FullName != null && u.FullName.ToLower().Contains(kw)));
        }

        if (role.HasValue)
        {
            query = query.Where(u => u.Role == role.Value);
        }

        if (isActive.HasValue)
        {
            query = query.Where(u => u.IsActive == isActive.Value);
        }

        var totalCount = await query.CountAsync();

        // Fix DEFECT-02: Chống tràn số kiểu int khi page cực lớn (ví dụ: page = int.MaxValue)
        long skip = (long)Math.Max(0, page - 1) * pageSize;
        if (skip >= totalCount || totalCount == 0)
        {
            return (new List<User>(), totalCount);
        }

        var items = await query
            .OrderBy(u => u.UserId)
            .Skip((int)skip)
            .Take(pageSize)
            .ToListAsync();

        return (items, totalCount);
    }

    public async Task AddAsync(User user) => await _context.Users.AddAsync(user);

    public Task UpdateAsync(User user)
    {
        _context.Users.Update(user);
        return Task.CompletedTask;
    }

    public async Task<bool> ExistsByUsernameAsync(string username)
    {
        var normalized = username.Trim().ToLower();
        return await _context.Users.AnyAsync(u => u.Username.ToLower() == normalized);
    }

    public async Task<int> CountActiveAdminsAsync()
    {
        return await _context.Users.CountAsync(u => u.Role == UserRole.Admin && u.IsActive);
    }
}

public class SupplierRepository : ISupplierRepository
{
    private readonly ApplicationDbContext _context;
    public SupplierRepository(ApplicationDbContext context) => _context = context;
    public async Task<IEnumerable<Supplier>> GetAllAsync() => await _context.Suppliers.AsNoTracking().Where(s => s.IsActive).OrderBy(s => s.Name).ThenBy(s => s.SupplierId).ToListAsync();
    public async Task<(IEnumerable<Supplier> Items, int TotalCount)> GetPagedAsync(int page, int pageSize, string? keyword, bool? isActive)
    {
        var query = _context.Suppliers.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var value = keyword.Trim();
            query = query.Where(s => s.Name.Contains(value) || (s.ContactName != null && s.ContactName.Contains(value)) ||
                (s.PhoneNumber != null && s.PhoneNumber.Contains(value)) || (s.Email != null && s.Email.Contains(value)));
        }
        if (isActive.HasValue) query = query.Where(s => s.IsActive == isActive.Value);
        var totalCount = await query.CountAsync();
        var items = await query.OrderBy(s => s.Name).ThenBy(s => s.SupplierId)
            .Skip(BookKiosk.Application.DTOs.Common.PaginationGuard.Offset(page, pageSize)).Take(pageSize).ToListAsync();
        return (items, totalCount);
    }
    public async Task<Supplier?> GetByIdAsync(int id) => await _context.Suppliers.FindAsync(id);
    public async Task<bool> HasLinkedReceiptsAsync(int id) => await _context.ImportReceipts.AnyAsync(r => r.SupplierId == id);
    public async Task AddAsync(Supplier supplier) => await _context.Suppliers.AddAsync(supplier);
    public Task UpdateAsync(Supplier supplier)
    {
        _context.Suppliers.Update(supplier);
        return Task.CompletedTask;
    }
    public Task DeleteAsync(Supplier supplier)
    {
        _context.Suppliers.Remove(supplier);
        return Task.CompletedTask;
    }
}

public class PromotionRepository : IPromotionRepository
{
    private readonly ApplicationDbContext _context;
    public PromotionRepository(ApplicationDbContext context) => _context = context;
    public async Task<IEnumerable<Promotion>> GetAllActiveAsync()
    {
        var now = DateTime.UtcNow;
        return await _context.Promotions
            .Include(p => p.OrderDiscount)
            .Include(p => p.ProductDiscounts)
            .Where(p => p.IsActive && p.StartDate <= now && p.EndDate >= now)
            .ToListAsync();
    }
    public async Task<IEnumerable<Promotion>> GetAllAsync() =>
        await _context.Promotions
            .Include(p => p.OrderDiscount)
            .Include(p => p.ProductDiscounts)
            .OrderByDescending(p => p.PromotionId)
            .ToListAsync();
    public async Task<(IEnumerable<Promotion> Items, int TotalCount)> GetPagedAsync(int page, int pageSize)
    {
        var query = _context.Promotions.AsNoTracking().Include(p => p.OrderDiscount).Include(p => p.ProductDiscounts);
        var totalCount = await query.CountAsync();
        var items = await query.OrderByDescending(p => p.PromotionId)
            .Skip(BookKiosk.Application.DTOs.Common.PaginationGuard.Offset(page, pageSize)).Take(pageSize).ToListAsync();
        return (items, totalCount);
    }
    public async Task<Promotion?> GetByIdAsync(int id) =>
        await _context.Promotions
            .Include(p => p.OrderDiscount)
            .Include(p => p.ProductDiscounts)
            .FirstOrDefaultAsync(p => p.PromotionId == id);
    public async Task AddAsync(Promotion promotion) => await _context.Promotions.AddAsync(promotion);
    public async Task<bool> ToggleActiveAsync(int id, bool isActive)
    {
        var affected = await _context.Promotions
            .Where(p => p.PromotionId == id)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.IsActive, isActive));
        return affected > 0;
    }
    public async Task<List<int>> GetExistingBookIdsAsync(IEnumerable<int> bookIds)
    {
        return await _context.Books
            .Where(b => bookIds.Contains(b.BookId))
            .Select(b => b.BookId)
            .ToListAsync();
    }
    public async Task ClearPromotionDetailsAsync(int promotionId)
    {
        var orderDiscounts = await _context.PromotionOrderDiscounts
            .Where(od => od.PromotionId == promotionId)
            .ToListAsync();
        if (orderDiscounts.Count != 0)
        {
            _context.PromotionOrderDiscounts.RemoveRange(orderDiscounts);
        }

        var productDiscounts = await _context.PromotionProductDiscounts
            .Where(pd => pd.PromotionId == promotionId)
            .ToListAsync();
        if (productDiscounts.Count != 0)
        {
            _context.PromotionProductDiscounts.RemoveRange(productDiscounts);
        }

        await _context.SaveChangesAsync();
    }
}

public partial class ReportRepository : IReportRepository
{
    private readonly ApplicationDbContext _context;
    public ReportRepository(ApplicationDbContext context) => _context = context;
    public async Task<object> GetRevenueByMonthAsync(int year)
    {
        // Inspect each contributing row in the same SQL query as the sums. A separate
        // precheck could race; a positive monthly SUM can hide a negative Paid order.
        var rawData = await _context.Orders
            .Where(o => o.OrderStatus == OrderStatus.Paid && o.CompletedAt.HasValue && o.CompletedAt.Value.Year == year)
            .GroupBy(o => o.CompletedAt!.Value.Month)
            .Select(g => new
            {
                Month = g.Key,
                Revenue = g.Sum(o => o.TotalAmount),
                TotalOrders = g.Count(),
                InvalidOrders = g.Count(o => o.TotalAmount <= 0)
            }).ToListAsync();

        if (rawData.Any(m => m.InvalidOrders > 0))
        {
            // GlobalExceptionHandlerMiddleware logs this exception and returns the
            // existing safe 500 INTERNAL_ERROR wrapper, never partial monthly totals.
            throw new System.Data.DataException($"Revenue integrity violation for year {year}: Paid order amount must be positive.");
        }
        return Enumerable.Range(1, 12).Select(m => new { Month = m, Revenue = rawData.FirstOrDefault(d => d.Month == m)?.Revenue ?? 0, TotalOrders = rawData.FirstOrDefault(d => d.Month == m)?.TotalOrders ?? 0 }).ToList();
    }
    public async Task<object> GetTopSellingBooksAsync(int top)
    {
        return await _context.OrderDetails.Include(od => od.Order).Include(od => od.Book).Where(od => od.Order != null && od.Order.OrderStatus == OrderStatus.Paid).GroupBy(od => new { od.BookId, od.Book!.Title, od.Book.ImageUrl }).Select(g => new { BookId = g.Key.BookId, Title = g.Key.Title, ImageUrl = g.Key.ImageUrl, TotalSold = g.Sum(od => od.Quantity), TotalRevenue = g.Sum(od => od.LineTotal) }).OrderByDescending(x => x.TotalSold).Take(top).ToListAsync();
    }
}

public class InventoryRepository : IInventoryRepository
{
    private readonly ApplicationDbContext _context;
    public InventoryRepository(ApplicationDbContext context) => _context = context;
    public async Task AddImportReceiptAsync(ImportReceipt receipt) => await _context.ImportReceipts.AddAsync(receipt);
    public async Task<Book?> GetBookByIdAsync(int bookId) => await _context.Books.FindAsync(bookId);
    public async Task<(IEnumerable<Book> Items, int TotalCount)> GetStockPagedAsync(bool lowOnly, string? keyword, int page, int pageSize)
    {
        var query = _context.Books
            .Include(b => b.Category)
            .Include(b => b.Area)
            .AsNoTracking()
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var kw = keyword.Trim().ToLower();
            query = query.Where(b => b.Title.ToLower().Contains(kw) || b.Author.ToLower().Contains(kw) || b.Barcode.ToLower().Contains(kw));
        }

        if (lowOnly)
        {
            query = query.Where(b => (b.StockQuantity - b.ReservedQuantity) <= 5);
        }

        var totalCount = await query.CountAsync();
        var items = await query.OrderBy(b => b.Title).ThenBy(b => b.BookId)
            .Skip(BookKiosk.Application.DTOs.Common.PaginationGuard.Offset(page, pageSize)).Take(pageSize).ToListAsync();
        return (items, totalCount);
    }
    public Task<bool> IsSupplierActiveAsync(int supplierId) =>
        _context.Suppliers.AnyAsync(s => s.SupplierId == supplierId && s.IsActive);
    public async Task<bool> AdjustStockAsync(int bookId, int actualQuantity)
    {
        var book = await _context.Books.FindAsync(bookId);
        if (book == null) return false;
        book.StockQuantity = actualQuantity;
        await _context.SaveChangesAsync();
        return true;
    }
    public async Task<(IEnumerable<ImportReceipt> Items, int TotalCount)> GetReceiptsPagedAsync(int? supplierId, DateTime? fromDate, DateTime? toDate, int page, int pageSize)
    {
        var query = _context.ImportReceipts
            .Include(r => r.Supplier)
            .Include(r => r.CreatedByUser)
            .Include(r => r.ImportReceiptDetails)
            .AsNoTracking()
            .AsQueryable();

        if (supplierId.HasValue && supplierId.Value > 0)
        {
            query = query.Where(r => r.SupplierId == supplierId.Value);
        }

        if (fromDate.HasValue)
        {
            query = query.Where(r => r.CreatedAt >= fromDate.Value);
        }

        if (toDate.HasValue)
        {
            query = query.Where(r => r.CreatedAt <= toDate.Value);
        }

        var totalCount = await query.CountAsync();

        var items = await query
            .OrderByDescending(r => r.ImportReceiptId)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        return (items, totalCount);
    }
    public async Task<ImportReceipt?> GetReceiptDetailAsync(int id)
    {
        return await _context.ImportReceipts
            .Include(r => r.Supplier)
            .Include(r => r.CreatedByUser)
            .Include(r => r.ImportReceiptDetails)
                .ThenInclude(d => d.Book)
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.ImportReceiptId == id);
    }
}

public class OrderRepository : IOrderRepository
{
    private readonly ApplicationDbContext _context;
    public OrderRepository(ApplicationDbContext context) => _context = context;
    public async Task<Dictionary<int, Book>> GetBooksByIdsAsync(IEnumerable<int> bookIds) => await _context.Books.Where(b => bookIds.Contains(b.BookId)).ToDictionaryAsync(b => b.BookId);
    public async Task IncreaseReservedQuantityAsync(int bookId, int quantity) => await _context.Books.Where(b => b.BookId == bookId).ExecuteUpdateAsync(s => s.SetProperty(b => b.ReservedQuantity, b => b.ReservedQuantity + quantity));
    public async Task DecreaseStockAndReservedQuantityAsync(int bookId, int quantity) => await _context.Books.Where(b => b.BookId == bookId).ExecuteUpdateAsync(s => s.SetProperty(b => b.StockQuantity, b => b.StockQuantity - quantity).SetProperty(b => b.ReservedQuantity, b => b.ReservedQuantity - quantity));
    public async Task AddOrderAsync(Order order) => await _context.Orders.AddAsync(order);
    public async Task<bool> TryIncreaseReservedQuantityAsync(int bookId, int quantity)
    {
        var affected = await _context.Books
            .Where(b => b.BookId == bookId && b.IsActive && (b.StockQuantity - b.ReservedQuantity) >= quantity)
            .ExecuteUpdateAsync(s => s.SetProperty(b => b.ReservedQuantity, b => b.ReservedQuantity + quantity));
        return affected > 0;
    }
    public async Task<bool> TryTransitionOrderStatusAsync(int orderId, OrderStatus fromStatus, OrderStatus toStatus, DateTime? completedAt = null)
    {
        var query = _context.Orders.Where(o => o.OrderId == orderId && o.OrderStatus == fromStatus);
        // Recheck persisted amount in the same SQL UPDATE as the Paid transition.
        if (toStatus == OrderStatus.Paid)
            query = query.Where(o => o.TotalAmount > 0);
        int affected;
        if (completedAt.HasValue)
        {
            affected = await query.ExecuteUpdateAsync(s => s.SetProperty(o => o.OrderStatus, toStatus).SetProperty(o => o.CompletedAt, completedAt.Value));
        }
        else
        {
            affected = await query.ExecuteUpdateAsync(s => s.SetProperty(o => o.OrderStatus, toStatus));
        }
        return affected > 0;
    }
    public async Task<bool> TryPayOrderAsync(int orderId, decimal expectedTotalAmount, DateTime completedAt)
    {
        if (expectedTotalAmount <= 0) return false;
        // One SQL UPDATE performs validation and transition; its write lock remains held
        // through the caller's transaction, so a later amount edit cannot race the ledger.
        var affected = await _context.Orders
            .Where(o => o.OrderId == orderId && o.OrderStatus == OrderStatus.Pending &&
                o.TotalAmount > 0 && o.TotalAmount == expectedTotalAmount)
            .ExecuteUpdateAsync(s => s.SetProperty(o => o.OrderStatus, OrderStatus.Paid)
                .SetProperty(o => o.CompletedAt, completedAt));
        return affected > 0;
    }

    public async Task<Order?> GetPendingOrderByCodeAsync(string orderCode) => await _context.Orders.Include(o => o.OrderDetails).FirstOrDefaultAsync(o => o.OrderCode == orderCode && o.OrderStatus == OrderStatus.Pending);
    public async Task<Order?> GetOrderByCodeAsync(string orderCode) => await _context.Orders.Include(o => o.OrderDetails).FirstOrDefaultAsync(o => o.OrderCode == orderCode);
    public async Task<Order?> GetOrderByIdAsync(int orderId) => await _context.Orders.Include(o => o.OrderDetails).FirstOrDefaultAsync(o => o.OrderId == orderId);
    // F01: Đọc trực tiếp từ DB bỏ qua EF tracking cache, dùng sau rollback để xác định trạng thái thật
    public async Task<Order?> GetOrderByCodeNoTrackingAsync(string orderCode) => await _context.Orders.AsNoTracking().Include(o => o.OrderDetails).FirstOrDefaultAsync(o => o.OrderCode == orderCode);
    public async Task<Order?> GetOrderForPaymentReconciliationAsync(string orderCode)
    {
        if (_context.Database.CurrentTransaction == null)
            throw new InvalidOperationException("Payment reconciliation requires an active transaction.");

        // SQL Server update/range locks are retained until the surrounding transaction ends.
        // A plain AsNoTracking reread would allow amount changes between validation and INSERT.
        return await _context.Orders
            .FromSqlInterpolated($"SELECT * FROM [Orders] WITH (UPDLOCK, HOLDLOCK) WHERE [OrderCode] = {orderCode}")
            .AsNoTracking().SingleOrDefaultAsync();
    }
    public async Task<Order?> GetReceiptOrderByIdAsync(int orderId) =>
        await _context.Orders
            .AsNoTracking()
            .Include(o => o.Promotion)
            .Include(o => o.OrderDetails)
                .ThenInclude(od => od.Book)
            .FirstOrDefaultAsync(o => o.OrderId == orderId);
    public async Task ReleaseReservedQuantityAsync(int bookId, int quantity)
    {
        await _context.Books
            .Where(b => b.BookId == bookId)
            .ExecuteUpdateAsync(s => s.SetProperty(b => b.ReservedQuantity, b => b.ReservedQuantity - quantity));
    }
    public async Task<(IEnumerable<Order> Items, int TotalCount)> GetOrdersPagedAsync(DateTime? fromDate, DateTime? toDate, OrderStatus? status, SaleChannel? channel, PaymentMethod? paymentMethod, string? keyword, bool? needsSupportOnly, int page, int pageSize)
    {
        var query = _context.Orders
            .Include(o => o.OrderDetails)
            .Include(o => o.PaymentTransactions)
            .Include(o => o.Member)
            .Include(o => o.CreatedByUser)
            .AsNoTracking()
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var kw = keyword.Trim().ToLower();
            query = query.Where(o => o.OrderCode.ToLower().Contains(kw));
        }

        if (status.HasValue)
        {
            query = query.Where(o => o.OrderStatus == status.Value);
        }

        if (channel.HasValue)
        {
            query = query.Where(o => o.SaleChannel == channel.Value);
        }

        if (paymentMethod.HasValue)
        {
            query = query.Where(o => o.PaymentMethod == paymentMethod.Value);
        }

        if (fromDate.HasValue)
        {
            query = query.Where(o => o.CreatedAt >= fromDate.Value);
        }

        if (toDate.HasValue)
        {
            query = query.Where(o => o.CreatedAt <= toDate.Value);
        }

        if (needsSupportOnly.HasValue && needsSupportOnly.Value)
        {
            query = query.Where(o => o.OrderStatus != OrderStatus.Paid && o.PaymentTransactions.Any(pt => pt.Amount > 0));
        }

        var totalCount = await query.CountAsync();

        var items = await query
            .OrderByDescending(o => o.OrderId)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        return (items, totalCount);
    }
    public async Task<Order?> GetOrderDetailWithRelationsAsync(int orderId)
    {
        return await _context.Orders
            .Include(o => o.OrderDetails)
                .ThenInclude(od => od.Book)
            .Include(o => o.PaymentTransactions)
            .Include(o => o.Member)
            .Include(o => o.CreatedByUser)
            .Include(o => o.Promotion)
            .AsNoTracking()
            .FirstOrDefaultAsync(o => o.OrderId == orderId);
    }
}

public class PaymentRepository : IPaymentRepository
{
    private readonly ApplicationDbContext _context;
    public PaymentRepository(ApplicationDbContext context) => _context = context;
    public async Task<bool> CheckTransactionExistsAsync(string referenceCode) => await _context.PaymentTransactions.AnyAsync(pt => pt.ReferenceCode == referenceCode);
    public async Task<PaymentTransaction?> GetByReferenceCodeAsync(string referenceCode) => await _context.PaymentTransactions.FirstOrDefaultAsync(pt => pt.ReferenceCode == referenceCode);
    public async Task AddTransactionAsync(PaymentTransaction transaction) => await _context.PaymentTransactions.AddAsync(transaction);
}

public class KioskRepository : IKioskRepository
{
    private readonly ApplicationDbContext _context;
    public KioskRepository(ApplicationDbContext context) => _context = context;
    public async Task<Kiosk?> GetByIdAsync(int id) => await _context.Kiosks.FindAsync(id);
    public async Task AddIncidentAsync(KioskIncident incident) => await _context.KioskIncidents.AddAsync(incident);
    public async Task<KioskIncident?> GetOpenIncidentAsync(int kioskId, string errorCode) => await _context.KioskIncidents.FirstOrDefaultAsync(i => i.KioskId == kioskId && i.ErrorCode == errorCode && i.ResolvedAt == null);
}
