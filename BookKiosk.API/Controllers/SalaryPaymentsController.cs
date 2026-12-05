using BookKiosk.Application.DTOs.Common;
using BookKiosk.Application.DTOs.HR;
using BookKiosk.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;

namespace BookKiosk.API.Controllers;

[ApiController,Route("api/salary-payments"),Authorize,ServiceFilter(typeof(BookKiosk.API.Filters.ActiveAccountFilter))]
public sealed class SalaryPaymentsController(ISalaryPaymentService service):ControllerBase
{
    [HttpGet,Authorize(Roles="Admin")]public async Task<IActionResult> Get([FromQuery]SalaryPaymentFilterDto? filter)=>Ok(ApiResponseDto<PaginatedResultDto<SalaryPaymentDto>>.Ok(await service.GetAsync(filter??new())));
    [HttpPost,Authorize(Roles="Admin")]public async Task<IActionResult> Create(CreateSalaryPaymentDto dto)=>StatusCode(StatusCodes.Status201Created,ApiResponseDto<SalaryPaymentDto>.Ok(await service.CreateAsync(dto)));
    [HttpGet("me"),Authorize(Roles="Manager,Staff")]
    public async Task<IActionResult> Mine(
        [FromQuery]int page=1,[FromQuery]int pageSize=10,
        [FromQuery]int? payMonth=null,[FromQuery]int? payYear=null)
    {
        if(!TryActor(out var actor))return Unauthorized(ApiResponseDto<object>.Error("UNAUTHORIZED","Token không chứa định danh hợp lệ."));
        return Ok(ApiResponseDto<PaginatedResultDto<SalaryPaymentDto>>.Ok(
            await service.GetMineAsync(actor,page,pageSize,payMonth,payYear)));
    }
    [HttpGet("{id:int}"),Authorize(Roles="Admin,Manager,Staff")]public async Task<IActionResult> GetById(int id){if(!TryActor(out var actor))return Unauthorized(ApiResponseDto<object>.Error("UNAUTHORIZED","Token không chứa định danh hợp lệ."));var isCurrentAdmin=HttpContext.Items.TryGetValue(BookKiosk.API.Filters.ActiveAccountFilter.CurrentRoleItemKey,out var role)&&role is BookKiosk.Domain.Enums.UserRole.Admin;return Ok(ApiResponseDto<SalaryPaymentDto>.Ok(await service.GetByIdAsync(id,actor,isCurrentAdmin)));}
    [HttpPut("{id:int}"),Authorize(Roles="Admin")]public async Task<IActionResult> Update(int id,UpdateSalaryPaymentDto dto)=>Ok(ApiResponseDto<SalaryPaymentDto>.Ok(await service.UpdateDraftAsync(id,dto)));
    [HttpPost("{id:int}/pay"),Authorize(Roles="Admin")]public async Task<IActionResult> Pay(int id,[FromBody]PaySalaryPaymentDto dto){if(!TryActor(out var actor))return Unauthorized(ApiResponseDto<object>.Error("UNAUTHORIZED","Token không chứa định danh hợp lệ."));return Ok(ApiResponseDto<SalaryPaymentDto>.Ok(await service.PayAsync(id,actor,dto.ConfirmationRevision)));}
    private bool TryActor(out int id){var value=User.FindFirstValue(ClaimTypes.NameIdentifier)??User.FindFirstValue(JwtRegisteredClaimNames.Sub)??User.FindFirstValue("sub");return int.TryParse(value,out id)&&id>0;}
}
