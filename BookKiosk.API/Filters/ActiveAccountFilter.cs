using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using BookKiosk.Application.DTOs.Common;
using BookKiosk.Application.Interfaces.Repositories;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace BookKiosk.API.Filters;

public sealed class ActiveAccountFilter(IUserRepository users) : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var value = context.HttpContext.User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? context.HttpContext.User.FindFirstValue(JwtRegisteredClaimNames.Sub)
            ?? context.HttpContext.User.FindFirstValue("sub");

        if (!int.TryParse(value, out var userId) || userId <= 0 ||
            await users.GetByIdAsync(userId) is not { IsActive: true })
        {
            context.Result = new ObjectResult(ApiResponseDto<object>.Error(
                "FORBIDDEN", "Tài khoản không còn hợp lệ hoặc đã bị vô hiệu hóa."))
            { StatusCode = StatusCodes.Status403Forbidden };
            return;
        }

        await next();
    }
}
