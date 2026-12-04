using BookKiosk.Application.DTOs.Common;
using BookKiosk.Application.DTOs.Books;
using BookKiosk.Application.Interfaces.Repositories;
using BookKiosk.Application.Interfaces.Services;
using BookKiosk.Domain.Entities;

namespace BookKiosk.Application.Services;

public class BookService : IBookService
{
    private readonly IBookRepository _bookRepository;

    public BookService(IBookRepository bookRepository)
    {
        _bookRepository = bookRepository;
    }

    public async Task<ApiResponseDto<IEnumerable<BookDto>>> GetAllBooksAsync()
    {
        var books = await _bookRepository.GetAllAsync();
        
        var dtos = books.Select(MapToDto).ToList();
        
        return ApiResponseDto<IEnumerable<BookDto>>.Ok(dtos);
    }

    public async Task<ApiResponseDto<PaginatedResultDto<BookDto>>> GetBooksAsync(
        int page, int pageSize, string? keyword, int? categoryId, int? areaId = null,
        decimal? sellingPriceMin = null, decimal? sellingPriceMax = null, bool availableOnly = false)
    {
        // Guard: tránh page/pageSize không hợp lệ
        if (page < 1) page = 1;
        if (pageSize < 1 || pageSize > 100) pageSize = 12;

        keyword = string.IsNullOrWhiteSpace(keyword) ? null : keyword.Trim();
        if (keyword?.Length > 200) throw new ArgumentException("Từ khóa tối đa 200 ký tự.");
        if (sellingPriceMin < 0 || sellingPriceMax < 0 ||
            sellingPriceMin.HasValue && decimal.Truncate(sellingPriceMin.Value) != sellingPriceMin ||
            sellingPriceMax.HasValue && decimal.Truncate(sellingPriceMax.Value) != sellingPriceMax)
            throw new ArgumentException("Khoảng giá phải là số nguyên VND không âm.");
        if (sellingPriceMin > sellingPriceMax) throw new ArgumentException("Giá tối thiểu không được lớn hơn giá tối đa.");

        var (items, totalCount) = await _bookRepository.GetPagedAsync(page, pageSize, keyword, categoryId,
            areaId, sellingPriceMin, sellingPriceMax, availableOnly);

        var result = new PaginatedResultDto<BookDto>
        {
            Items = items.Select(MapToDto).ToList(),
            TotalCount = totalCount,
            Page = page,
            PageSize = pageSize
        };

        return ApiResponseDto<PaginatedResultDto<BookDto>>.Ok(result);
    }

    public async Task<ApiResponseDto<PaginatedResultDto<BookDto>>> GetManagementBooksAsync(BookManagementFilterDto filter)
    {
        var (page, pageSize) = filter.NormalizePagination();
        var (items, totalCount) = await _bookRepository.GetManagementPagedAsync(
            page, pageSize, filter.Keyword, filter.CategoryId, filter.IsActive);
        return ApiResponseDto<PaginatedResultDto<BookDto>>.Ok(new PaginatedResultDto<BookDto>
        {
            Items = items.Select(MapToDto).ToList(), TotalCount = totalCount, Page = page, PageSize = pageSize
        });
    }

    public async Task<ApiResponseDto<BookDto>> GetBookByIdAsync(int id)
    {
        var book = await _bookRepository.GetByIdAsync(id);
        if (book == null)
        {
            return ApiResponseDto<BookDto>.Error("NOT_FOUND", $"Không tìm thấy sách với ID = {id}");
        }

        return ApiResponseDto<BookDto>.Ok(MapToDto(book));
    }

    public async Task<ApiResponseDto<BookDto>> GetBookByBarcodeAsync(string barcode)
    {
        var book = await _bookRepository.GetByBarcodeAsync(barcode);
        if (book == null || !book.IsActive)
        {
            return ApiResponseDto<BookDto>.Error("NOT_FOUND", $"Không tìm thấy sách với mã vạch = {barcode}");
        }

        return ApiResponseDto<BookDto>.Ok(MapToDto(book));
    }

    public async Task<ApiResponseDto<int>> CreateBookAsync(CreateBookDto dto)
    {
        // 1. Kiểm tra trùng Barcode
        var isExists = await _bookRepository.IsBarcodeExistsAsync(dto.Barcode);
        if (isExists)
        {
            return ApiResponseDto<int>.Error("BAD_REQUEST", "Mã vạch này đã tồn tại trong hệ thống.");
        }

        // 2. Map từ Dto sang Entity
        var book = new Book
        {
            Barcode = dto.Barcode,
            Title = dto.Title,
            Author = dto.Author,
            Publisher = dto.Publisher,
            ImageUrl = dto.ImageUrl,
            CostPrice = dto.CostPrice,
            SellingPrice = dto.SellingPrice,
            StockQuantity = dto.StockQuantity,
            ReservedQuantity = 0,
            CategoryId = dto.CategoryId,
            AreaId = dto.AreaId,
            IsActive = dto.IsActive
        };

        // 3. Lưu vào Database
        await _bookRepository.AddAsync(book);

        return ApiResponseDto<int>.Ok(book.BookId, "Thêm sách thành công.");
    }

    public async Task<ApiResponseDto<bool>> UpdateBookAsync(int id, UpdateBookDto dto)
    {
        var book = new Book
        {
            BookId = id, Title = dto.Title, Author = dto.Author, Publisher = dto.Publisher,
            ImageUrl = dto.ImageUrl, CostPrice = dto.CostPrice, SellingPrice = dto.SellingPrice,
            StockQuantity = dto.StockQuantity, CategoryId = dto.CategoryId, AreaId = dto.AreaId,
            IsActive = dto.IsActive
        };
        try { await _bookRepository.UpdateAsync(book); }
        catch (KeyNotFoundException)
        {
            return ApiResponseDto<bool>.Error("NOT_FOUND", $"Không tìm thấy sách với ID = {id}");
        }

        return ApiResponseDto<bool>.Ok(true, "Cập nhật sách thành công.");
    }

    public async Task<ApiResponseDto<bool>> DeleteBookAsync(int id)
    {
        return await SetBookStatusAsync(id, false);
    }

    public async Task<ApiResponseDto<bool>> SetBookStatusAsync(int id, bool isActive)
    {
        try { await _bookRepository.SetStatusAsync(id, isActive); }
        catch (KeyNotFoundException) { return ApiResponseDto<bool>.Error("NOT_FOUND", $"Không tìm thấy sách với ID = {id}"); }
        return ApiResponseDto<bool>.Ok(true, isActive ? "Khôi phục sách thành công." : "Ngừng kinh doanh sách thành công.");
    }

    // Hàm phụ trợ ánh xạ thủ công để đảm bảo code tường minh, không cần xài thư viện AutoMapper phức tạp
    private static BookDto MapToDto(Book book)
    {
        return new BookDto
        {
            BookId = book.BookId,
            Barcode = book.Barcode,
            Title = book.Title,
            Author = book.Author,
            Publisher = book.Publisher,
            ImageUrl = book.ImageUrl,
            CostPrice = book.CostPrice,
            SellingPrice = book.SellingPrice,
            StockQuantity = book.StockQuantity,
            ReservedQuantity = book.ReservedQuantity,
            AvailableStock = book.AvailableStock, // Gọi property tính toán sẵn trong Entity
            IsActive = book.IsActive,
            CategoryId = book.CategoryId,
            CategoryName = book.Category?.Name ?? string.Empty,
            AreaId = book.AreaId,
            AreaName = book.Area?.Name
        };
    }
}
