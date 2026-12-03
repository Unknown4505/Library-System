using BookKiosk.Application.Interfaces.Repositories;
using BookKiosk.Domain.Entities;
using BookKiosk.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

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
        await _context.Books.AddAsync(book);
        await _context.SaveChangesAsync();
    }

    public async Task UpdateAsync(Book book)
    {
        _context.Books.Update(book);
        await _context.SaveChangesAsync();
    }

    public async Task DeleteAsync(Book book)
    {
        _context.Books.Remove(book);
        await _context.SaveChangesAsync();
    }
}
