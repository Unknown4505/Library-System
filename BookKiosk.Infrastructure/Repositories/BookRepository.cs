using BookKiosk.Application.Interfaces.Repositories;
using BookKiosk.Domain.Entities;
using BookKiosk.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using BookKiosk.Application.Exceptions;
using BookKiosk.Domain.Enums;
using System.Data;
using Microsoft.EntityFrameworkCore.Storage;

namespace BookKiosk.Infrastructure.Repositories;

public class BookRepository : IBookRepository
{
    private readonly ApplicationDbContext _context;

    public BookRepository(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<IEnumerable<Book>> GetAllAsync()
    {
        // AsNoTracking() giúp lấy data ra siêu nhanh vì EF không cần theo dõi sự thay đổi của Object
        // Include để lấy luôn thông tin Category và Area (JOIN)
        return await _context.Books
            .Include(b => b.Category)
            .Include(b => b.Area)
            .AsNoTracking()
            .ToListAsync();
    }

    public async Task<(IEnumerable<Book> Items, int TotalCount)> GetPagedAsync(
        int page, int pageSize, string? keyword, int? categoryId, int? areaId = null,
        decimal? sellingPriceMin = null, decimal? sellingPriceMax = null, bool availableOnly = false)
    {
        var query = _context.Books
            .Include(b => b.Category)
            .Include(b => b.Area)
            .Where(b => b.IsActive) // Kiosk chỉ thấy sách đang kinh doanh
            .AsNoTracking();

        // Lọc theo từ khoá tìm kiếm mở rộng (kết hợp OR trên 6 trường: Title, Author, Barcode, Publisher, Category.Name, Area.Name)
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var trimmed = keyword.Trim();
            query = query.Where(b =>
                b.Title.Contains(trimmed) || b.Author.Contains(trimmed) || b.Barcode.Contains(trimmed) ||
                (b.Publisher != null && b.Publisher.Contains(trimmed)) ||
                (b.Category != null && b.Category.Name.Contains(trimmed)) ||
                (b.Area != null && b.Area.Name.Contains(trimmed)));
        }

        // Lọc theo danh mục
        if (categoryId.HasValue)
            query = query.Where(b => b.CategoryId == categoryId.Value);
        if (areaId.HasValue) query = query.Where(b => b.AreaId == areaId.Value);
        if (sellingPriceMin.HasValue) query = query.Where(b => b.SellingPrice >= sellingPriceMin.Value);
        if (sellingPriceMax.HasValue) query = query.Where(b => b.SellingPrice <= sellingPriceMax.Value);
        if (availableOnly) query = query.Where(b => b.StockQuantity - b.ReservedQuantity > 0);

        var totalCount = await query.CountAsync();

        // Fix DEFECT-01: Chống tràn số kiểu int khi page cực lớn (ví dụ: page = int.MaxValue)
        long skip = (long)Math.Max(0, page - 1) * pageSize;
        if (skip >= totalCount || totalCount == 0)
        {
            return (new List<Book>(), totalCount);
        }
        var items = await query
            .OrderBy(b => b.Title) // Sắp xếp nhất quán — tránh random order mỗi lần load
            .ThenBy(b => b.BookId)
            .Skip((int)skip)
            .Take(pageSize)
            .ToListAsync();

        return (items, totalCount);
    }

    public async Task<(IEnumerable<Book> Items, int TotalCount)> GetManagementPagedAsync(
        int page, int pageSize, string? keyword, int? categoryId, bool? isActive)
    {
        var query = _context.Books.Include(b => b.Category).Include(b => b.Area).AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var value = keyword.Trim();
            if (value.Length > 500) return (Array.Empty<Book>(), 0);
            query = query.Where(b => b.Title.Contains(value) || b.Author.Contains(value) || b.Barcode.Contains(value) ||
                (b.Publisher != null && b.Publisher.Contains(value)) ||
                (b.Category != null && b.Category.Name.Contains(value)) ||
                (b.Area != null && b.Area.Name.Contains(value)));
        }
        if (categoryId.HasValue) query = query.Where(b => b.CategoryId == categoryId.Value);
        if (isActive.HasValue) query = query.Where(b => b.IsActive == isActive.Value);
        var totalCount = await query.CountAsync();
        var offset = BookKiosk.Application.DTOs.Common.PaginationGuard.Offset(page, pageSize);
        var items = offset >= totalCount ? new List<Book>() : await query
            .OrderBy(b => b.Title).ThenBy(b => b.BookId).Skip(offset).Take(pageSize).ToListAsync();
        return (items, totalCount);
    }

    public async Task<Book?> GetByIdAsync(int id)
    {
        return await _context.Books
            .Include(b => b.Category)
            .Include(b => b.Area)
            .FirstOrDefaultAsync(b => b.BookId == id);
    }

    public async Task<Book?> GetByBarcodeAsync(string barcode)
    {
        return await _context.Books
            .Include(b => b.Category)
            .Include(b => b.Area)
            .FirstOrDefaultAsync(b => b.Barcode == barcode);
    }

    public async Task<bool> IsBarcodeExistsAsync(string barcode)
    {
        return await _context.Books.AnyAsync(b => b.Barcode == barcode);
    }

    public async Task AddAsync(Book book)
    {
        await using var transaction = await BeginSerializableIfSupportedAsync();
        await ValidatePlacementAsync(book.CategoryId, book.AreaId);
        await _context.Books.AddAsync(book);
        await _context.SaveChangesAsync();
        if (transaction != null) await transaction.CommitAsync();
    }

    public async Task UpdateAsync(Book book)
    {
        await using var transaction = await BeginSerializableIfSupportedAsync();
        var current = await _context.Books.FirstOrDefaultAsync(b => b.BookId == book.BookId)
            ?? throw new KeyNotFoundException($"Không tìm thấy sách với ID = {book.BookId}");
        await ValidatePlacementAsync(book.CategoryId, book.AreaId);
        if (current.IsActive && !book.IsActive)
        {
            var hasPendingOrder = await _context.OrderDetails.AnyAsync(d => d.BookId == book.BookId &&
                d.Order != null && d.Order.OrderStatus == OrderStatus.Pending);
            if (current.ReservedQuantity > 0 || hasPendingOrder)
                throw new ConflictException("Không thể ngừng kinh doanh sách đang được giữ chỗ hoặc thuộc đơn hàng chờ thanh toán.");
        }
        current.Title = book.Title;
        current.Author = book.Author;
        current.Publisher = book.Publisher;
        current.ImageUrl = book.ImageUrl;
        current.CostPrice = book.CostPrice;
        current.SellingPrice = book.SellingPrice;
        // Inventory is owned by receipt/adjustment/checkout/payment flows. Catalog edits
        // must never overwrite a quantity that changed concurrently in one of those flows.
        current.CategoryId = book.CategoryId;
        current.AreaId = book.AreaId;
        current.IsActive = book.IsActive;
        await _context.SaveChangesAsync();
        if (transaction != null) await transaction.CommitAsync();
    }

    public async Task SetStatusAsync(int id, bool isActive)
    {
        await using var transaction = await BeginSerializableIfSupportedAsync();
        var book = await _context.Books.FirstOrDefaultAsync(b => b.BookId == id)
            ?? throw new KeyNotFoundException($"Không tìm thấy sách với ID = {id}");
        if (book.IsActive == isActive) { if (transaction != null) await transaction.CommitAsync(); return; }
        if (isActive)
        {
            await ValidatePlacementAsync(book.CategoryId, book.AreaId);
        }
        else
        {
            var hasPendingOrder = await _context.OrderDetails.AnyAsync(d => d.BookId == id &&
                d.Order != null && d.Order.OrderStatus == OrderStatus.Pending);
            if (book.ReservedQuantity > 0 || hasPendingOrder)
                throw new ConflictException("Không thể ngừng kinh doanh sách đang được giữ chỗ hoặc thuộc đơn hàng chờ thanh toán.");
        }
        book.IsActive = isActive;
        await _context.SaveChangesAsync();
        if (transaction != null) await transaction.CommitAsync();
    }

    private async Task ValidatePlacementAsync(int categoryId, int? areaId)
    {
        if (!await _context.Categories.AnyAsync(c => c.CategoryId == categoryId && c.IsActive))
            throw new ConflictException("Danh mục không tồn tại hoặc đã ngừng hoạt động.");
        if (areaId.HasValue && !await _context.Areas.AnyAsync(a => a.AreaId == areaId.Value && a.IsActive))
            throw new ConflictException("Khu vực không tồn tại hoặc đã ngừng hoạt động.");
    }

    private async Task<IDbContextTransaction?> BeginSerializableIfSupportedAsync()
    {
        if (!_context.Database.IsRelational()) return null;
        return await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
    }

    public async Task DeleteAsync(Book book)
    {
        _context.Books.Remove(book);
        await _context.SaveChangesAsync();
    }
}
