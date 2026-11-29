using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using BookKiosk.CMS.Helpers;
using BookKiosk.CMS.Models.Auth;
using BookKiosk.CMS.Services;

namespace BookKiosk.CMS.Controllers
{
    public class AccountController : Controller
    {
        private readonly ICmsApiClient _apiClient;
        private readonly ILogger<AccountController> _logger;

        public AccountController(ICmsApiClient apiClient, ILogger<AccountController> logger)
        {
            _apiClient = apiClient;
            _logger = logger;
        }

        // GET: /Account/Login
        [HttpGet]
        [AllowAnonymous]
        public IActionResult Login(string? returnUrl = null)
        {
            // Đã đăng nhập rồi → chuyển thẳng vào hệ thống
            if (User.Identity?.IsAuthenticated == true)
            {
                return RedirectToLocal(returnUrl);
            }

            ViewData["ReturnUrl"] = returnUrl;
            return View(new LoginRequestModel());
        }

        // POST: /Account/Login
        [HttpPost]
        [AllowAnonymous]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(LoginRequestModel model, string? returnUrl = null)
        {
            ViewData["ReturnUrl"] = returnUrl;

            if (!ModelState.IsValid)
            {
                return View(model);
            }

            var result = await _apiClient.LoginAsync(model);

            if (!result.Success || result.Data == null)
            {
                // Không lộ tài khoản tồn tại hay không — luôn dùng cùng thông báo
                ModelState.AddModelError(string.Empty, result.Message ?? "Tên đăng nhập hoặc mật khẩu không đúng.");
                return View(model);
            }

            var loginData = result.Data;

            // Tính thời hạn sống của Cookie theo expiresAt từ API
            var cookieExpiry = loginData.ExpiresAt > DateTime.UtcNow
                ? loginData.ExpiresAt
                : DateTime.UtcNow.AddHours(8);

            // Xây dựng Claims Identity
            var claims = new List<Claim>
            {
                new(ClaimTypes.Name, loginData.FullName),
                new(ClaimTypes.NameIdentifier, model.Username),
                new(ClaimTypes.Role, loginData.Role),
                // Đính kèm access_token vào Claim để JwtDelegatingHandler trích xuất
                new("access_token", loginData.AccessToken),
                new("token_expiry", loginData.ExpiresAt.ToString("O"))
            };

            var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
            var principal = new ClaimsPrincipal(identity);

            var authProps = new AuthenticationProperties
            {
                IsPersistent = model.RememberMe,
                ExpiresUtc = cookieExpiry,
                AllowRefresh = true
            };

            // Lưu access_token vào Authentication Properties để GetTokenAsync lấy được
            authProps.StoreTokens(new[]
            {
                new AuthenticationToken { Name = "access_token", Value = loginData.AccessToken },
                new AuthenticationToken { Name = "expires_at",   Value = loginData.ExpiresAt.ToString("O") }
            });

            await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, principal, authProps);

            _logger.LogInformation("Người dùng '{Username}' (vai trò: {Role}) đã đăng nhập thành công.", model.Username, loginData.Role);

            return RedirectToLocal(returnUrl, principal);
        }

        // POST: /Account/Logout
        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout()
        {
            var username = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "Unknown";
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            _logger.LogInformation("Người dùng '{Username}' đã đăng xuất.", username);
            return RedirectToAction("Login", "Account");
        }

        // GET: /Account/AccessDenied
        [HttpGet]
        [AllowAnonymous]
        public IActionResult AccessDenied()
        {
            return View();
        }

        [HttpGet]
        [Authorize]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<IActionResult> Profile([FromServices] OwnAccountApi accountApi, CancellationToken cancellationToken)
        {
            return View(await accountApi.GetProfileAsync(cancellationToken));
        }

        [HttpGet]
        [Authorize]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public IActionResult ChangePassword([FromServices] OwnAccountApi accountApi)
        {
            ViewData["PasswordChangeAvailable"] = !accountApi.IsMockMode;
            return View();
        }

        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<IActionResult> ChangePassword(
            [FromServices] OwnAccountApi accountApi, [FromForm] ChangeOwnPasswordForm form, CancellationToken cancellationToken)
        {
            ViewData["PasswordChangeAvailable"] = !accountApi.IsMockMode;
            if (accountApi.IsMockMode || !ModelState.IsValid)
                return View();

            var error = await accountApi.ChangePasswordAsync(form.CurrentPassword!, form.NewPassword!, cancellationToken);
            if (error != null)
            {
                ModelState.AddModelError(string.Empty, error);
                return View();
            }

            TempData["Success"] = "Đổi mật khẩu thành công. Hãy dùng mật khẩu mới cho lần đăng nhập tiếp theo.";
            return RedirectToAction(nameof(ChangePassword));
        }

        // Helper: Chống Open Redirect & Điều hướng theo ClaimsPrincipal
        private IActionResult RedirectToLocal(string? returnUrl, ClaimsPrincipal? currentPrincipal = null)
        {
            if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
            {
                return Redirect(returnUrl);
            }

            // CMS-AUTH-01 & CMS-MANAGER-01: Ưu tiên dùng principal vừa đăng nhập để kiểm tra vai trò điều hướng tập trung
            var principalToCheck = currentPrincipal ?? User;
            var (action, controller) = principalToCheck.GetDefaultLandingRoute();
            return RedirectToAction(action, controller);
        }
    }
}
