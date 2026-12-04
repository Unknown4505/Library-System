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
public class AreasController : ControllerBase
{
    private readonly ApplicationDbContext _context;

    public AreasController(ApplicationDbContext context)
    {
        _context = context;
    }

    /// <summary>
    /// Lấy danh sách các khu vực/kệ sách (Dùng để hiển thị vị trí sách trên Kiosk)
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> GetAreas()
    {
        var areas = await _context.Areas
            .Where(a => a.IsActive)
            .OrderBy(a => a.Name)
            .Select(a => new AreaDto
            {
                AreaId = a.AreaId,
                Name = a.Name,
                MapCoordinates = a.MapCoordinates
                ,IsActive = a.IsActive
            })
            .ToListAsync();
            
        return Ok(ApiResponseDto<IEnumerable<AreaDto>>.Ok(areas));
    }

    [HttpGet("management")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> GetManagement([FromQuery] AreaManagementFilterDto filter)
    {
        var (page, pageSize) = filter.NormalizePagination();
        var query = _context.Areas.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(filter.Keyword)) { var keyword = filter.Keyword.Trim(); query = query.Where(a => a.Name.Contains(keyword)); }
        if (filter.IsActive.HasValue) query = query.Where(a => a.IsActive == filter.IsActive.Value);
        var totalCount = await query.CountAsync();
        var items = await query.OrderBy(a => a.Name).ThenBy(a => a.AreaId)
            .Skip(PaginationGuard.Offset(page, pageSize)).Take(pageSize).Select(a => new AreaDto
            { AreaId = a.AreaId, Name = a.Name, MapCoordinates = a.MapCoordinates, IsActive = a.IsActive }).ToListAsync();
        return Ok(ApiResponseDto<PaginatedResultDto<AreaDto>>.Ok(new()
        { Items = items, TotalCount = totalCount, Page = page, PageSize = pageSize }));
    }

    [HttpPost]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> CreateArea([FromBody] CreateAreaDto request)
    {
        var name = request.Name.Trim();
        if (await _context.Areas.AnyAsync(a => a.Name == name))
            return Conflict(ApiResponseDto<object>.Error("DUPLICATE_NAME", "Tên khu vực đã tồn tại."));

        var area = new Area
        {
            Name = name,
            MapCoordinates = request.MapCoordinates?.Trim()
        };
        _context.Areas.Add(area);
        await _context.SaveChangesAsync();

        return StatusCode(StatusCodes.Status201Created, ApiResponseDto<AreaDto>.Ok(ToDto(area), "Tạo khu vực thành công."));
    }

    [HttpPut("{id:int}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> UpdateArea(int id, [FromBody] UpdateAreaDto request)
    {
        var area = await _context.Areas.FindAsync(id);
        if (area == null)
            return NotFound(ApiResponseDto<object>.Error("NOT_FOUND", "Không tìm thấy khu vực."));

        var name = request.Name.Trim();
        if (await _context.Areas.AnyAsync(a => a.AreaId != id && a.Name == name))
            return Conflict(ApiResponseDto<object>.Error("DUPLICATE_NAME", "Tên khu vực đã tồn tại."));

        area.Name = name;
        if (request.MapCoordinates is not null)
        {
            area.MapCoordinates = string.IsNullOrWhiteSpace(request.MapCoordinates)
                ? null
                : request.MapCoordinates.Trim();
        }
        await _context.SaveChangesAsync();
        return Ok(ApiResponseDto<AreaDto>.Ok(ToDto(area), "Cập nhật khu vực thành công."));
    }

    [HttpDelete("{id:int}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> DeleteArea(int id)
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
        var area = await _context.Areas.FirstOrDefaultAsync(a => a.AreaId == id);
        if (area == null) return NotFound(ApiResponseDto<object>.Error("NOT_FOUND", "Không tìm thấy khu vực."));
        if (area.IsActive == isActive) { if (transaction != null) await transaction.CommitAsync(); return Ok(ApiResponseDto<bool>.Ok(true)); }
        if (!isActive && await _context.Books.AnyAsync(b => b.AreaId == id))
            return Conflict(ApiResponseDto<object>.Error("AREA_IN_USE", "Không thể ngừng khu vực đang được sách sử dụng."));
        area.IsActive = isActive;
        await _context.SaveChangesAsync();
        if (transaction != null) await transaction.CommitAsync();
        return Ok(ApiResponseDto<bool>.Ok(true, isActive ? "Khôi phục khu vực thành công." : "Ngừng khu vực thành công."));
    }

    private static AreaDto ToDto(Area area) => new()
    {
        AreaId = area.AreaId,
        Name = area.Name,
        MapCoordinates = area.MapCoordinates
        ,IsActive = area.IsActive
    };
}
