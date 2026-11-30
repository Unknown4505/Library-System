using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BookKiosk.CMS.Controllers;

[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class MiniHrController : Controller
{
    [HttpGet("/Employees")]
    [Authorize(Roles = "Admin")]
    public IActionResult Employees() => View();

    [HttpGet("/WorkShifts")]
    [Authorize(Roles = "Admin")]
    public IActionResult WorkShifts() => View();

    [HttpGet("/SalaryPayments")]
    [Authorize(Roles = "Admin,Manager,Staff")]
    public IActionResult SalaryPayments() => View();
}
