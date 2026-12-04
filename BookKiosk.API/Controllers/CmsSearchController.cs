using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using BookKiosk.Application.DTOs.Common;
using BookKiosk.Application.DTOs.Search;
using BookKiosk.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BookKiosk.API.Controllers;

[ApiController]
[Route("api/management/search")]
[Authorize]
[ServiceFilter(typeof(BookKiosk.API.Filters.ActiveAccountFilter))]
public sealed class CmsSearchController(ICmsSearchService service) : ControllerBase
{
    [HttpGet("books"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> Books([FromQuery] BookManagementSearchFilter filter) =>
        Ok(ApiResponseDto<object>.Ok(await service.BooksAsync(filter)));

    [HttpGet("members"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> Members([FromQuery] MemberManagementSearchFilter filter) =>
        Ok(ApiResponseDto<object>.Ok(await service.MembersAsync(filter)));

    [HttpGet("receipts"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> Receipts([FromQuery] ReceiptSearchFilter filter) =>
        Ok(ApiResponseDto<object>.Ok(await service.ReceiptsAsync(filter)));

    [HttpGet("stock"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> Stock([FromQuery] StockSearchFilter filter) =>
        Ok(ApiResponseDto<object>.Ok(await service.StockAsync(filter)));

    [HttpGet("promotions"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> Promotions([FromQuery] PromotionSearchFilter filter) =>
        Ok(ApiResponseDto<object>.Ok(await service.PromotionsAsync(filter)));

    [HttpGet("promotions/active"), Authorize(Roles = "Manager,Staff")]
    public async Task<IActionResult> ActivePromotions([FromQuery] PromotionSearchFilter filter)
    {
        // Non-admin users may search only promotions that are effective right now.
        // Ignore a forged status query instead of exposing upcoming, expired or inactive data.
        filter.Status = PromotionRuntimeStatus.Effective;
        return Ok(ApiResponseDto<object>.Ok(await service.PromotionsAsync(filter)));
    }

    [HttpGet("promotions/{promotionId:int}/redemptions"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> Redemptions(int promotionId, [FromQuery] RedemptionSearchFilter filter) =>
        Ok(ApiResponseDto<object>.Ok(await service.RedemptionsAsync(promotionId, filter)));

    [HttpGet("members/{memberId:int}/points"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> PointHistory(int memberId, [FromQuery] PointHistorySearchFilter filter) =>
        Ok(ApiResponseDto<object>.Ok(await service.PointHistoryAsync(memberId, filter)));

    [HttpGet("categories"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> Categories([FromQuery] CatalogSearchFilter filter) =>
        Ok(ApiResponseDto<object>.Ok(await service.CategoriesAsync(filter)));

    [HttpGet("areas"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> Areas([FromQuery] CatalogSearchFilter filter) =>
        Ok(ApiResponseDto<object>.Ok(await service.AreasAsync(filter)));

    [HttpGet("suppliers"), Authorize(Roles = "Admin,Manager")]
    public async Task<IActionResult> Suppliers([FromQuery] SupplierSearchFilter filter) =>
        Ok(ApiResponseDto<object>.Ok(await service.SuppliersAsync(filter)));

    [HttpGet("work-shifts"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> WorkShifts([FromQuery] WorkShiftManagementSearchFilter filter) =>
        Ok(ApiResponseDto<object>.Ok(await service.WorkShiftsAsync(filter)));

    [HttpGet("salary"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> Salary([FromQuery] SalaryManagementSearchFilter filter) =>
        Ok(ApiResponseDto<object>.Ok(await service.SalaryAsync(filter)));

    [HttpGet("salary/me"), Authorize(Roles = "Manager,Staff")]
    public async Task<IActionResult> MySalary([FromQuery] SalaryManagementSearchFilter filter)
    {
        if (!TryGetActorUserId(out var actorUserId))
            return Unauthorized(ApiResponseDto<object>.Error("UNAUTHORIZED", "Token không chứa định danh hợp lệ."));

        return Ok(ApiResponseDto<object>.Ok(await service.SalaryAsync(filter, actorUserId)));
    }

    private bool TryGetActorUserId(out int id)
    {
        var value = User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? User.FindFirstValue(JwtRegisteredClaimNames.Sub)
            ?? User.FindFirstValue("sub");
        return int.TryParse(value, out id) && id > 0;
    }
}
