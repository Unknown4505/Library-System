using BookKiosk.Application.DTOs.Common;
using BookKiosk.Application.DTOs.HR;
using BookKiosk.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BookKiosk.API.Controllers;

[ApiController]
[Route("api/hr/kiosks")]
[Authorize(Roles = "Admin")]
[ServiceFilter(typeof(BookKiosk.API.Filters.ActiveAccountFilter))]
public sealed class HrKiosksController(IWorkShiftService service) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get() =>
        Ok(ApiResponseDto<IReadOnlyList<HrKioskLookupDto>>.Ok(await service.GetKioskLookupAsync()));
}
