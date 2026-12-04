using BookKiosk.Application.DTOs.Common;
using BookKiosk.Application.DTOs.HR;
using BookKiosk.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BookKiosk.API.Controllers;

[ApiController,Route("api/[controller]"),Authorize(Roles="Admin"),ServiceFilter(typeof(BookKiosk.API.Filters.ActiveAccountFilter))]
public sealed class EmployeesController(IEmployeeService service):ControllerBase
{
    [HttpGet]public async Task<IActionResult> Get([FromQuery]EmployeeFilterDto? filter)=>Ok(ApiResponseDto<PaginatedResultDto<EmployeeDto>>.Ok(await service.GetAsync(filter??new())));
    [HttpGet("account-candidates")]public async Task<IActionResult> AccountCandidates([FromQuery]EmployeeAccountLookupFilterDto? filter)=>Ok(ApiResponseDto<PaginatedResultDto<EmployeeAccountLookupDto>>.Ok(await service.GetAccountCandidatesAsync(filter??new())));
    [HttpGet("{id:int}")]public async Task<IActionResult> GetById(int id)=>(await service.GetByIdAsync(id)) is { } value?Ok(ApiResponseDto<EmployeeDto>.Ok(value)):NotFound(ApiResponseDto<object>.Error("NOT_FOUND","Không tìm thấy nhân viên."));
    [HttpPost]public async Task<IActionResult> Create(CreateEmployeeDto dto)=>StatusCode(StatusCodes.Status201Created,ApiResponseDto<EmployeeDto>.Ok(await service.CreateAsync(dto),"Tạo nhân viên thành công."));
    [HttpPut("{id:int}")]public async Task<IActionResult> Update(int id,UpdateEmployeeDto dto)=>Ok(ApiResponseDto<EmployeeDto>.Ok(await service.UpdateAsync(id,dto),"Cập nhật nhân viên thành công."));
    [HttpPatch("{id:int}/status")]public async Task<IActionResult> Status(int id,UpdateEmployeeStatusDto dto)
    {if(dto.IsActive is null)return BadRequest(ApiResponseDto<object>.Error("BAD_REQUEST","Trường isActive là bắt buộc."));return Ok(ApiResponseDto<EmployeeDto>.Ok(await service.UpdateStatusAsync(id,dto.IsActive.Value)));}
}
