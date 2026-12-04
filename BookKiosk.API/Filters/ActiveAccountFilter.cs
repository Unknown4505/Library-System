using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using BookKiosk.Application.DTOs.Common;
using BookKiosk.Application.Interfaces.Repositories;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace BookKiosk.API.Filters;

public sealed class ActiveAccountFilter(IUserRepository users) : IAsyncActionFilter
{
    public const string CurrentRoleItemKey = "HumanResources.CurrentDatabaseRole";

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var value = context.HttpContext.User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? context.HttpContext.User.FindFirstValue(JwtRegisteredClaimNames.Sub)
            ?? context.HttpContext.User.FindFirstValue("sub");

        if (!int.TryParse(value, out var userId) || userId <= 0 ||
            await users.GetByIdAsync(userId) is not { IsActive: true } user)
        {
            Deny(context, "Tài khoản không còn hợp lệ hoặc đã bị vô hiệu hóa.");
            return;
        }

        var requiredRoles = context.ActionDescriptor.EndpointMetadata
            .OfType<IAuthorizeData>()
            .SelectMany(metadata => (metadata.Roles ?? string.Empty)
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        if (requiredRoles.Count > 0 && !requiredRoles.Contains(user.Role.ToString()))
        {
            Deny(context, "Quyền tài khoản đã thay đổi và không còn phù hợp với chức năng này.");
            return;
        }

        context.HttpContext.Items[CurrentRoleItemKey] = user.Role;
        await next();
    }

    private static void Deny(ActionExecutingContext context, string message) =>
        context.Result = new ObjectResult(ApiResponseDto<object>.Error("FORBIDDEN", message))
        { StatusCode = StatusCodes.Status403Forbidden };
}
