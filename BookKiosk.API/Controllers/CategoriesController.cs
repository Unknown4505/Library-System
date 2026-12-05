using BookKiosk.Application.DTOs.Books;
using BookKiosk.Application.DTOs.Common;
using BookKiosk.Domain.Entities;
using BookKiosk.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Data;

namespace BookKiosk.API.Controllers;

[Route("api/[controller]")]
[ApiController]
public class CategoriesController : ControllerBase
{
    private readonly ApplicationDbContext _context;

    public CategoriesController(ApplicationDbContext context)
    {
        _context = context;
    }

    /// <summary>
    /// Lấy danh sách tất cả các danh mục sách (Dùng cho dropdown/filter ở Kiosk và CMS)
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> GetCategories()
    {
        var categories = await _context.Categories
            .Where(c => c.IsActive)
            .OrderBy(c => c.Name)
            .Select(c => new CategoryDto
            {
                CategoryId = c.CategoryId,
                Name = c.Name,
                Description = c.Description
                ,IsActive = c.IsActive
            })
            .ToListAsync();
            
        return Ok(ApiResponseDto<IEnumerable<CategoryDto>>.Ok(categories));
    }

    [HttpGet("management")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> GetManagement([FromQuery] CategoryManagementFilterDto filter)
    {
        var (page, pageSize) = filter.NormalizePagination();
        var query = _context.Categories.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(filter.Keyword)) { var keyword = filter.Keyword.Trim(); query = query.Where(c => c.Name.Contains(keyword)); }
        if (filter.IsActive.HasValue) query = query.Where(c => c.IsActive == filter.IsActive.Value);
        var totalCount = await query.CountAsync();
        var items = await query.OrderBy(c => c.Name).ThenBy(c => c.CategoryId)
            .Skip(PaginationGuard.Offset(page, pageSize)).Take(pageSize).Select(c => new CategoryDto
            { CategoryId = c.CategoryId, Name = c.Name, Description = c.Description, IsActive = c.IsActive }).ToListAsync();
        return Ok(ApiResponseDto<PaginatedResultDto<CategoryDto>>.Ok(new()
        { Items = items, TotalCount = totalCount, Page = page, PageSize = pageSize }));
    }

    [HttpPost]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> CreateCategory([FromBody] CreateCategoryDto request)
    {
        var name = request.Name.Trim();
        if (await _context.Categories.AnyAsync(c => c.Name == name))
            return Conflict(ApiResponseDto<object>.Error("DUPLICATE_NAME", "Tên danh mục đã tồn tại."));

        var category = new Category
        {
            Name = name,
            Description = request.Description?.Trim()
        };
        _context.Categories.Add(category);
        await _context.SaveChangesAsync();

        return StatusCode(StatusCodes.Status201Created, ApiResponseDto<CategoryDto>.Ok(ToDto(category), "Tạo danh mục thành công."));
    }

    [HttpPut("{id:int}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> UpdateCategory(int id, [FromBody] UpdateCategoryDto request)
    {
        var category = await _context.Categories.FindAsync(id);
        if (category == null)
            return NotFound(ApiResponseDto<object>.Error("NOT_FOUND", "Không tìm thấy danh mục."));

        var name = request.Name.Trim();
        if (await _context.Categories.AnyAsync(c => c.CategoryId != id && c.Name == name))
            return Conflict(ApiResponseDto<object>.Error("DUPLICATE_NAME", "Tên danh mục đã tồn tại."));

        category.Name = name;
        category.Description = request.Description?.Trim();
        await _context.SaveChangesAsync();
        return Ok(ApiResponseDto<CategoryDto>.Ok(ToDto(category), "Cập nhật danh mục thành công."));
    }

    [HttpDelete("{id:int}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> DeleteCategory(int id)
    {
        return await SetStatusCore(id, false);
    }

    [HttpPatch("{id:int}/status")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> SetStatus(int id, [FromBody] CatalogStatusRequestDto request) =>
        request.IsActive.HasValue ? await SetStatusCore(id, request.IsActive.Value) :
        BadRequest(ApiResponseDto<object>.Error("VALIDATION_ERROR", "isActive là bắt buộc."));

    private async Task<IActionResult> SetStatusCore(int id, bool isActive)
    {
        await using var transaction = _context.Database.IsRelational()
            ? await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable) : null;
        var category = await _context.Categories.FirstOrDefaultAsync(c => c.CategoryId == id);
        if (category == null) return NotFound(ApiResponseDto<object>.Error("NOT_FOUND", "Không tìm thấy danh mục."));
        if (category.IsActive == isActive) { if (transaction != null) await transaction.CommitAsync(); return Ok(ApiResponseDto<bool>.Ok(true)); }
        if (!isActive && await _context.Books.AnyAsync(b => b.CategoryId == id && b.IsActive))
            return Conflict(ApiResponseDto<object>.Error("CATEGORY_IN_USE", "Không thể ngừng danh mục đang có sách hoạt động."));
        category.IsActive = isActive;
        await _context.SaveChangesAsync();
        if (transaction != null) await transaction.CommitAsync();
        return Ok(ApiResponseDto<bool>.Ok(true, isActive ? "Khôi phục danh mục thành công." : "Ngừng danh mục thành công."));
    }

    private static CategoryDto ToDto(Category category) => new()
    {
        CategoryId = category.CategoryId,
        Name = category.Name,
        Description = category.Description
        ,IsActive = category.IsActive
    };
}
