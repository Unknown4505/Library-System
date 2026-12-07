using System;
using System.Collections.Generic;
using System.Security.Claims;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using BookKiosk.CMS.Models.Api.Pos;
using BookKiosk.CMS.Services;
using BookKiosk.CMS.ViewModels.Pos;
using ZXing;
using ZXing.QrCode;

namespace BookKiosk.CMS.Controllers
{
    [Authorize(Roles = "Admin,Staff")]
    public class PosController : Controller
    {
        private readonly IPosApi _posApi;
        private readonly IConfiguration _configuration;
        private readonly IWebHostEnvironment _environment;
        private readonly ILogger<PosController> _logger;

        public PosController(
            IPosApi posApi,
            IConfiguration configuration,
            IWebHostEnvironment environment,
            ILogger<PosController> logger)
        {
            _posApi = posApi;
            _configuration = configuration;
            _environment = environment;
            _logger = logger;
        }

        // ==========================================
        // 1. MÀN HÌNH CHÍNH POS
        // ==========================================
        [HttpGet]
        public async Task<IActionResult> Index()
        {
            ViewData["Title"] = "Bán tại quầy (POS)";

            var cashierName = User.FindFirstValue(ClaimTypes.Name) 
                              ?? User.FindFirstValue(ClaimTypes.NameIdentifier) 
                              ?? "Thu ngân";

            var viewModel = new PosIndexViewModel
            {
                IsDevelopment = _environment.IsDevelopment(),
                UseMockApi = _configuration.GetValue<bool>("Cms:UseMockApi"),
                OrderTimeoutMinutes = _configuration.GetValue<int>("Pos:OrderTimeoutMinutes", 4),
                ShowMemberNameOnReceipt = _configuration.GetValue<bool>("Pos:ShowMemberNameOnReceipt", false),
                CashierName = cashierName
            };

            // Khởi tạo trước danh mục sách cho bộ lọc
            var categoriesResult = await _posApi.GetCategoriesAsync();
            if (categoriesResult.Success && categoriesResult.Data != null)
            {
                viewModel.Categories = categoriesResult.Data;
            }
            var areasResult = await _posApi.GetAreasAsync();
            if (areasResult.Success && areasResult.Data != null) viewModel.Areas = areasResult.Data;

            // Khởi tạo danh sách khuyến mãi đang hoạt động
            var promoResult = await _posApi.GetActivePromotionsAsync();
            if (promoResult.Success && promoResult.Data != null)
            {
                viewModel.ActivePromotions = promoResult.Data;
            }

            return View(viewModel);
        }

        // ==========================================
        // 2. SCAN BARCODE (Súng quét hoặc nhập tay)
        // ==========================================
        [HttpGet]
        public async Task<IActionResult> ScanBarcode(string barcode)
        {
            if (string.IsNullOrWhiteSpace(barcode))
            {
                return Json(new { success = false, message = "Vui lòng nhập hoặc quét mã vạch hợp lệ." });
            }

            var result = await _posApi.GetBookByBarcodeAsync(barcode);
            return FormatApiResponse(result);
        }

        // ==========================================
        // 3. TÌM KIẾM SÁCH THỦ CÔNG (Khi barcode hỏng)
        // ==========================================
        [HttpGet]
        public async Task<IActionResult> SearchBooks(string? keyword, int? categoryId, int? areaId,
            decimal? sellingPriceMin, decimal? sellingPriceMax, bool availableOnly = true, int page = 1)
        {
            var result = await _posApi.SearchBooksAsync(keyword, categoryId, areaId, sellingPriceMin,
                sellingPriceMax, availableOnly, Math.Max(1, page), BookKiosk.CMS.Models.Common.IPagination.ListPageSize);
            return FormatApiResponse(result);
        }

        // ==========================================
        // 4. LẤY DANH SÁCH KHUYẾN MÃI HOÀNG LỰC
        // ==========================================
        [HttpGet]
        public async Task<IActionResult> GetActivePromotions()
        {
            var result = await _posApi.GetActivePromotionsAsync();
            return FormatApiResponse(result);
        }

        // ==========================================
        // 5. TRA CỨU THÀNH VIÊN THEO SỐ ĐIỆN THOẠI
        // ==========================================
        [HttpGet]
        public async Task<IActionResult> LookupMember(string phone)
        {
            if (string.IsNullOrWhiteSpace(phone))
            {
                return Json(new { success = false, message = "Vui lòng cung cấp số điện thoại thành viên." });
            }

            var result = await _posApi.GetMemberByPhoneAsync(phone);
            return FormatApiResponse(result);
        }

        // ==========================================
        // 6. ĐĂNG KÝ NHANH THÀNH VIÊN TẠI QUẦY
        // ==========================================
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> QuickRegisterMember([FromBody] PosCreateMemberDto dto)
        {
            if (!ModelState.IsValid)
            {
                return Json(new { success = false, message = "Dữ liệu đăng ký thành viên không hợp lệ." });
            }

            var result = await _posApi.CreateMemberAsync(dto);
            return FormatApiResponse(result);
        }

        // ==========================================
        // 7. CHECKOUT ĐƠN HÀNG QUẦY (Đơn nháp Pending)
        // ==========================================
        [HttpGet]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<IActionResult> ActiveShifts([FromServices] HumanResourcesApi api, System.Threading.CancellationToken cancellationToken)
        {
            if (_configuration.GetValue<bool>("Cms:UseMockApi")) return NotFound();
            var result = await api.GetOperationalDataAsync("/api/pos/active-shifts", cancellationToken);
            return StatusCode(result.Status, new { data = result.Data, message = result.Error });
        }

        [HttpGet]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<IActionResult> AssignmentPolicy([FromServices] HumanResourcesApi api, System.Threading.CancellationToken cancellationToken)
        {
            if (_configuration.GetValue<bool>("Cms:UseMockApi")) return NotFound();
            var result = await api.GetOperationalDataAsync("/api/pos/assignment-policy", cancellationToken);
            return StatusCode(result.Status, new { data = result.Data, message = result.Error });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Checkout([FromBody] CounterCheckoutRequestDto dto)
        {
            if (dto == null || dto.Items == null || dto.Items.Count == 0)
            {
                return Json(new { success = false, message = "Giỏ hàng rỗng, không thể tạo đơn hàng." });
            }

            foreach (var item in dto.Items)
            {
                if (item.Quantity <= 0)
                {
                    return Json(new { success = false, message = $"Số lượng sách #{item.BookId} phải lớn hơn 0." });
                }
            }

            if (dto.PointsToUse < 0 || dto.PointsToUse > 100)
            {
                return Json(new { success = false, message = "Số điểm sử dụng phải từ 0 đến 100 điểm." });
            }

            var result = await _posApi.CheckoutCounterAsync(dto);
            return FormatApiResponse(result);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CheckoutPreview([FromBody] PosCheckoutPreviewRequestDto dto)
        {
            if (dto?.Items == null || dto.Items.Count == 0)
                return Json(new { success = false, message = "Giỏ hàng rỗng." });
            return FormatApiResponse(await _posApi.PreviewCheckoutAsync(dto));
        }

        // ==========================================
        // 8. XÁC NHẬN THANH TOÁN (Thu tiền mặt hoặc QR)
        // ==========================================
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ConfirmPayment(int orderId)
        {
            if (orderId <= 0)
            {
                return Json(new { success = false, message = "Mã đơn hàng không hợp lệ." });
            }

            var result = await _posApi.ConfirmPaymentAsync(orderId);
            
            // Xử lý bảo mật thông tin trên Hóa đơn K80 & nạp thông tin cửa hàng
            if (result.Success && result.Data != null)
            {
                // Nạp thông tin cửa hàng từ appsettings (Pos:StoreInfo)
                result.Data.StoreName = _configuration.GetValue<string>("Pos:StoreInfo:Name") ?? result.Data.StoreName;
                result.Data.StoreAddress = _configuration.GetValue<string>("Pos:StoreInfo:Address") ?? result.Data.StoreAddress;
                result.Data.StoreHotline = _configuration.GetValue<string>("Pos:StoreInfo:Hotline") ?? result.Data.StoreHotline;
                result.Data.StoreWebsite = _configuration.GetValue<string>("Pos:StoreInfo:Website") ?? result.Data.StoreWebsite;

                // Quy tắc bảo mật: Mặc định không in tên thành viên trừ khi cấu hình cho phép
                var showMemberName = _configuration.GetValue<bool>("Pos:ShowMemberNameOnReceipt", false);
                if (!showMemberName && result.Data.MemberDisplayName != "Khách vãng lai")
                {
                    result.Data.MemberDisplayName = "Thành viên";
                }
            }

            return FormatApiResponse(result);
        }

        // ==========================================
        // 9. HỦY ĐƠN HÀNG QUẦY (Nhả kho giữ chỗ)
        // ==========================================
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CancelOrder(int orderId)
        {
            if (orderId <= 0)
            {
                return Json(new { success = false, message = "Mã đơn hàng không hợp lệ." });
            }

            var result = await _posApi.CancelOrderAsync(orderId);
            return FormatApiResponse(result);
        }

        // ==========================================
        // 10. POLLING TRẠNG THÁI ĐƠN HÀNG (Nhánh QR)
        // ==========================================
        [HttpGet]
        public async Task<IActionResult> PollStatus(int orderId)
        {
            if (orderId <= 0)
            {
                return Json(new { success = false, message = "Mã đơn hàng không hợp lệ." });
            }

            var result = await _posApi.GetOrderStatusAsync(orderId);
            return FormatApiResponse(result);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SimulateQrPayment(int orderId)
        {
            if (!_environment.IsDevelopment()) return NotFound();
            if (orderId <= 0)
                return Json(new { success = false, message = "Mã đơn hàng không hợp lệ." });
            return FormatApiResponse(await _posApi.SimulateQrPaymentAsync(orderId));
        }

        [HttpGet]
        public IActionResult DemoQr(string orderCode)
        {
            if (!_environment.IsDevelopment()) return NotFound();
            if (string.IsNullOrWhiteSpace(orderCode) ||
                !Regex.IsMatch(orderCode, @"^ORD-[A-Za-z0-9-]{1,48}$")) return BadRequest();

            // QR hợp lệ để quét thử, nhưng nội dung không phải lệnh chuyển khoản ngân hàng.
            var matrix = new QRCodeWriter().encode(
                $"BOOKKIOSK DEMO | {orderCode} | NO PAYMENT REQUIRED", BarcodeFormat.QR_CODE, 1, 1);
            var svg = new StringBuilder($"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 {matrix.Width} {matrix.Height}\" width=\"256\" height=\"256\" shape-rendering=\"crispEdges\"><rect width=\"100%\" height=\"100%\" fill=\"white\"/><path fill=\"black\" d=\"");
            for (var y = 0; y < matrix.Height; y++)
            {
                for (var x = 0; x < matrix.Width; x++)
                {
                    if (matrix[x, y]) svg.Append($"M{x} {y}h1v1h-1z");
                }
            }
            svg.Append("\"/></svg>");
            Response.Headers.CacheControl = "no-store";
            return Content(svg.ToString(), "image/svg+xml");
        }

        // ==========================================
        // 11. CONTRACT VALIDATION TEST (Bước C & D - Chỉ chạy ở Dev/Debug)
        // ==========================================
#if DEBUG
        [HttpGet]
        [AllowAnonymous]
        public IActionResult ValidateContracts()
        {
            var candidates = new[]
            {
                System.IO.Path.Combine(System.AppContext.BaseDirectory, "..", "..", "..", "Tests", "Fixtures"),
                System.IO.Path.Combine(System.IO.Directory.GetCurrentDirectory(), "Tests", "Fixtures"),
                System.IO.Path.Combine(System.IO.Directory.GetCurrentDirectory(), "BookKiosk.CMS", "Tests", "Fixtures")
            };

            string? fixturesDir = null;
            foreach (var candidate in candidates)
            {
                if (System.IO.Directory.Exists(candidate))
                {
                    fixturesDir = candidate;
                    break;
                }
            }

            if (fixturesDir == null)
            {
                return Json(new { success = false, message = "Không tìm thấy thư mục Tests/Fixtures" });
            }

            var passed = BookKiosk.CMS.Tests.PosContractValidator.ValidateAll(fixturesDir, out var errors);
            return Json(new
            {
                success = passed,
                fixtureCount = 4,
                errorCount = errors.Count,
                errors,
                fixturesPath = fixturesDir
            });
        }
#endif

        // ==========================================
        // HELPER CHUNG: Chuẩn hóa Response JSON cho UI
        // ==========================================
        private JsonResult FormatApiResponse<T>(Models.Common.ApiResult<T> result)
        {
            if (result.IsEndpointUnavailable)
            {
                return Json(new
                {
                    success = false,
                    isEndpointUnavailable = true,
                    statusCode = result.StatusCode,
                    message = result.Message
                });
            }

            return Json(new
            {
                success = result.Success,
                isEndpointUnavailable = false,
                statusCode = result.StatusCode,
                code = result.Code,
                message = result.Message,
                data = result.Data
            });
        }
    }
}
