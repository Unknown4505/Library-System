using BookKiosk.Application.DTOs.Common;
using BookKiosk.Application.DTOs.HR;
using BookKiosk.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;

namespace BookKiosk.API.Controllers;

[ApiController,Route("api/work-shifts"),Authorize(Roles="Admin"),ServiceFilter(typeof(BookKiosk.API.Filters.ActiveAccountFilter))]
public sealed class WorkShiftsController(IWorkShiftService service):ControllerBase
{
    [HttpGet]public async Task<IActionResult> Get([FromQuery]WorkShiftFilterDto? filter)=>Ok(ApiResponseDto<PaginatedResultDto<WorkShiftDto>>.Ok(await service.GetAsync(filter??new())));
    [HttpPost]public async Task<IActionResult> Create(CreateWorkShiftDto dto)=>StatusCode(StatusCodes.Status201Created,ApiResponseDto<WorkShiftDto>.Ok(await service.CreateAsync(dto)));
    [HttpPut("{id:int}")]public async Task<IActionResult> Update(int id,UpdateWorkShiftDto dto)=>Ok(ApiResponseDto<WorkShiftDto>.Ok(await service.UpdateAsync(id,dto)));
    [HttpPut("{id:int}/assignments")]public async Task<IActionResult> Assignments(int id,UpdateShiftAssignmentsDto dto)=>Ok(ApiResponseDto<WorkShiftDto>.Ok(await service.UpdateAssignmentsAsync(id,dto)));
    [HttpPost("{id:int}/finalize")]public async Task<IActionResult> Finalize(int id)
    {if(!TryActor(out var actor))return Unauthorized(ApiResponseDto<object>.Error("UNAUTHORIZED","Token không chứa định danh hợp lệ."));return Ok(ApiResponseDto<WorkShiftDto>.Ok(await service.FinalizeAsync(id,actor)));}
    private bool TryActor(out int id){var value=User.FindFirstValue(ClaimTypes.NameIdentifier)??User.FindFirstValue(JwtRegisteredClaimNames.Sub)??User.FindFirstValue("sub");return int.TryParse(value,out id)&&id>0;}
}

[ApiController,Route("api/pos"),Authorize(Roles="Admin,Staff"),ServiceFilter(typeof(BookKiosk.API.Filters.ActiveAccountFilter))]
public sealed class PosActiveShiftsController(IWorkShiftService service,IEmployeeResponsibilityService responsibility):ControllerBase
{
    [HttpGet("active-shifts")]public async Task<IActionResult> Get()=>Ok(ApiResponseDto<IReadOnlyList<ActivePosShiftDto>>.Ok(await service.GetActivePosShiftsAsync()));
    [HttpGet("assignment-policy")]public IActionResult Policy()=>Ok(ApiResponseDto<PosAssignmentPolicyDto>.Ok(new(){StrictAssignmentRequired=responsibility.IsStrictPosAssignmentRequired()}));
}
