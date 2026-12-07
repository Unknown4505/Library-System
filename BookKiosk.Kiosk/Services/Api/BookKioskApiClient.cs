using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Configuration;
using BookKiosk.Application.DTOs.Books;
using BookKiosk.Application.DTOs.Common;
using BookKiosk.Application.DTOs.Kiosk;
using BookKiosk.Application.DTOs.Members;
using BookKiosk.Application.DTOs.Order;

namespace BookKiosk.Kiosk.Services.Api;

/// <summary>
/// Triển khai toàn bộ API call của Kiosk — tất cả lỗi mạng được bắt ở đây,
/// đảm bảo Kiosk KHÔNG BAO GIỜ bị crash vì network exception.
/// </summary>
public class BookKioskApiClient : IBookKioskApiClient
{
    private readonly HttpClient _httpClient;
    private readonly IConfiguration? _configuration;

    public BookKioskApiClient(HttpClient httpClient, IConfiguration? configuration = null)
    {
        _httpClient = httpClient;
        _configuration = configuration;
    }

    // ── Helper Wrapper ────────────────────────────────────────────────────────

    /// <summary>
    /// Bọc mọi HTTP request — bắt lỗi mạng, parse JSON, trả về ApiResponseDto nhất quán.
    /// FE không cần try/catch, chỉ cần kiểm tra .Success
    /// </summary>
    private async Task<ApiResponseDto<T>?> SendAsync<T>(Func<Task<HttpResponseMessage>> requestFunc)
    {
        try
        {
            var response = await requestFunc();

            var result = await response.Content.ReadFromJsonAsync<ApiResponseDto<T>>(
                new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true });

            return result ?? ApiResponseDto<T>.Error("JSON_PARSE_ERROR", "Không thể đọc dữ liệu từ Server.");
        }
        catch (HttpRequestException ex)
        {
            return ApiResponseDto<T>.Error("NETWORK_ERROR", $"Lỗi kết nối tới máy chủ: {ex.Message}");
        }
        catch (TaskCanceledException)
        {
            return ApiResponseDto<T>.Error("TIMEOUT_ERROR", "Yêu cầu tới Server bị hết giờ (timeout 30s).");
        }
        catch (Exception ex)
        {
            return ApiResponseDto<T>.Error("UNKNOWN_ERROR", $"Lỗi không xác định: {ex.Message}");
        }
    }

    // ── BOOKS ─────────────────────────────────────────────────────────────────

    public async Task<ApiResponseDto<PaginatedResultDto<BookDto>>?> GetBooksAsync(
        int page = 1, int pageSize = 12, string? keyword = null, int? categoryId = null)
    {
        var query = $"api/books?page={page}&pageSize={pageSize}";
        if (!string.IsNullOrWhiteSpace(keyword))
            query += $"&keyword={Uri.EscapeDataString(keyword)}";
        if (categoryId.HasValue)
            query += $"&categoryId={categoryId.Value}";

        return await SendAsync<PaginatedResultDto<BookDto>>(() => _httpClient.GetAsync(query));
    }

    public async Task<ApiResponseDto<BookDto>?> GetBookByBarcodeAsync(string barcode)
    {
        return await SendAsync<BookDto>(() => _httpClient.GetAsync($"api/books/barcode/{Uri.EscapeDataString(barcode)}"));
    }

    public async Task<ApiResponseDto<BookDto>?> GetBookByIdAsync(int bookId)
    {
        return await SendAsync<BookDto>(() => _httpClient.GetAsync($"api/books/{bookId}"));
    }

    // ── CATEGORIES & AREAS ───────────────────────────────────────────────────

    public async Task<ApiResponseDto<List<CategoryDto>>?> GetCategoriesAsync()
    {
        return await SendAsync<List<CategoryDto>>(() => _httpClient.GetAsync("api/categories"));
    }

    public async Task<ApiResponseDto<List<AreaDto>>?> GetAreasAsync()
    {
        return await SendAsync<List<AreaDto>>(() => _httpClient.GetAsync("api/areas"));
    }

    // ── MEMBERS ───────────────────────────────────────────────────────────────

    public async Task<ApiResponseDto<MemberDto>?> GetMemberByPhoneAsync(string phoneNumber)
    {
        return await SendAsync<MemberDto>(() => _httpClient.GetAsync($"api/members/{Uri.EscapeDataString(phoneNumber)}"));
    }

    public async Task<ApiResponseDto<MemberDto>?> CreateMemberAsync(CreateMemberDto request)
    {
        return await SendAsync<MemberDto>(() => _httpClient.PostAsJsonAsync("api/members", request));
    }

    // ── ORDERS & CHECKOUT (Bypass SendAsync) ──────────────────────────────────

    public async Task<ApiResponseDto<CheckoutResponseDto>?> CheckoutAsync(CheckoutRequestDto request)
    {
        try
        {
            var secret = _configuration?["KioskSettings:CheckoutDeviceSecret"];
            var useIdentity = _configuration?.GetValue<bool>("KioskSettings:UseCheckoutDeviceIdentity") == true
                || !string.IsNullOrWhiteSpace(secret);
            using var message = new HttpRequestMessage(HttpMethod.Post, "api/orders/kiosk/checkout");
            if (useIdentity)
            {
                if (!int.TryParse(_configuration?["KioskSettings:KioskId"], out var kioskId) || kioskId <= 0
                    || string.IsNullOrWhiteSpace(secret) || secret.Any(ch => ch < 33 || ch > 126))
                    return ApiResponseDto<CheckoutResponseDto>.Error("DEVICE_CONFIGURATION",
                        "Máy chưa được cấu hình định danh thanh toán. Vui lòng liên hệ nhân viên hỗ trợ.");

                message.Headers.Add("X-KIOSK-SECRET", secret);
                message.Content = JsonContent.Create(new { kioskId, request.MemberId, request.PointsToUse, request.VoucherCode, request.AcceptedQuoteToken, request.Items });
            }
            else
            {
                message.Content = JsonContent.Create(request);
            }

            using var response = await _httpClient.SendAsync(message);
            if (response.StatusCode is System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden)
                return ApiResponseDto<CheckoutResponseDto>.Error("CHECKOUT_UNAUTHORIZED",
                    "Máy chưa được xác thực để tạo đơn. Vui lòng liên hệ nhân viên hỗ trợ.");

            var result = await response.Content.ReadFromJsonAsync<ApiResponseDto<CheckoutResponseDto>>(
                new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true });

            if (!response.IsSuccessStatusCode && (result == null || result.Success))
                return ApiResponseDto<CheckoutResponseDto>.Error("CHECKOUT_FAILED",
                    "Máy chủ từ chối tạo đơn. Vui lòng liên hệ nhân viên hỗ trợ.");
            return result ?? ApiResponseDto<CheckoutResponseDto>.Error("PARSE_ERROR", "Lỗi parse JSON");
        }
        catch (HttpRequestException)
        {
            return ApiResponseDto<CheckoutResponseDto>.Error("NETWORK_ERROR", "Không thể kết nối máy chủ để tạo đơn.");
        }
        catch (Exception)
        {
            return ApiResponseDto<CheckoutResponseDto>.Error("ERROR", "Không xác nhận được kết quả tạo đơn. Vui lòng liên hệ nhân viên hỗ trợ.");
        }
    }

    public Task<ApiResponseDto<CheckoutPreviewResponseDto>?> PreviewCheckoutAsync(CheckoutPreviewRequestDto request) =>
        SendAsync<CheckoutPreviewResponseDto>(() => _httpClient.PostAsJsonAsync("api/orders/kiosk/checkout-preview", request));

    public async Task<ApiResponseDto<object>?> CancelOrderAsync(int orderId)
    {
        try
        {
            var response = await _httpClient.PostAsync($"api/orders/kiosk/{orderId}/cancel", null);
            var result = await response.Content.ReadFromJsonAsync<ApiResponseDto<object>>(
                new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                
            return result ?? ApiResponseDto<object>.Error("PARSE_ERROR", "Lỗi parse JSON");
        }
        catch (HttpRequestException ex)
        {
            return ApiResponseDto<object>.Error("NETWORK_ERROR", $"Lỗi kết nối tới máy chủ: {ex.Message}");
        }
        catch (Exception ex)
        {
            return ApiResponseDto<object>.Error("ERROR", ex.Message);
        }
    }

    // ── PAYMENT POLLING ───────────────────────────────────────────────────────

    public async Task<ApiResponseDto<PaymentStatusDto>?> GetPaymentStatusAsync(int orderId)
    {
        try
        {
            var response = await _httpClient.GetAsync($"api/orders/kiosk/{orderId}/payment-status");
            var result = await response.Content.ReadFromJsonAsync<ApiResponseDto<PaymentStatusDto>>(
                new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            
            return result ?? ApiResponseDto<PaymentStatusDto>.Error("PARSE_ERROR", "Lỗi parse JSON");
        }
        catch (HttpRequestException ex)
        {
            return ApiResponseDto<PaymentStatusDto>.Error("NETWORK_ERROR", $"Lỗi kết nối tới máy chủ: {ex.Message}");
        }
        catch (Exception ex)
        {
            return ApiResponseDto<PaymentStatusDto>.Error("ERROR", ex.Message);
        }
    }

    // ── RECEIPT ───────────────────────────────────────────────────────────────

    /// <summary>
    /// Lấy hóa đơn chính thức từ server cho đơn hàng Kiosk đã thanh toán (Task 8.2.1, Issue #29).
    /// Phân loại: Success(ReceiptDto) | NotFound(404) | Conflict(409) | Timeout | Network | ServerError (5xx).
    /// </summary>
    public async Task<ApiResponseDto<ReceiptDto>?> GetReceiptAsync(int orderId, CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _httpClient.GetAsync($"api/orders/kiosk/{orderId}/receipt", cancellationToken);

            if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                var msg = "Không tìm thấy hóa đơn cho đơn hàng này.";
                try
                {
                    var errorObj = await response.Content.ReadFromJsonAsync<ApiResponseDto<ReceiptDto>>(
                        new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true }, cancellationToken);
                    if (!string.IsNullOrWhiteSpace(errorObj?.Message) && !errorObj.Message.TrimStart().StartsWith("<"))
                    {
                        msg = errorObj.Message;
                    }
                }
                catch
                {
                    // Body không phải JSON (HTML trang lỗi proxy, body rỗng...) -> giữ nguyên thông điệp an toàn
                }
                return ApiResponseDto<ReceiptDto>.Error("NOT_FOUND", msg);
            }

            if (response.StatusCode == System.Net.HttpStatusCode.Conflict)
            {
                var msg = "Đơn hàng chưa hoàn tất thanh toán hoặc đã bị hủy.";
                try
                {
                    var errorObj = await response.Content.ReadFromJsonAsync<ApiResponseDto<ReceiptDto>>(
                        new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true }, cancellationToken);
                    if (!string.IsNullOrWhiteSpace(errorObj?.Message) && !errorObj.Message.TrimStart().StartsWith("<"))
                    {
                        msg = errorObj.Message;
                    }
                }
                catch
                {
                    // Body không phải JSON (HTML trang lỗi proxy, body rỗng...) -> giữ nguyên thông điệp an toàn
                }
                return ApiResponseDto<ReceiptDto>.Error("CONFLICT", msg);
            }

            if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
            {
                return ApiResponseDto<ReceiptDto>.Error("UNAUTHORIZED", "Kiosk chưa được xác thực truy cập máy chủ.");
            }

            if (response.StatusCode == System.Net.HttpStatusCode.Forbidden)
            {
                return ApiResponseDto<ReceiptDto>.Error("FORBIDDEN", "Kiosk không có quyền truy cập hóa đơn này.");
            }

            if (!response.IsSuccessStatusCode)
            {
                return ApiResponseDto<ReceiptDto>.Error("SERVER_ERROR", $"Lỗi máy chủ (HTTP {(int)response.StatusCode}). Vui lòng liên hệ nhân viên hỗ trợ.");
            }

            ApiResponseDto<ReceiptDto>? result = null;
            try
            {
                result = await response.Content.ReadFromJsonAsync<ApiResponseDto<ReceiptDto>>(
                    new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true }, cancellationToken);
            }
            catch (Exception)
            {
                return ApiResponseDto<ReceiptDto>.Error("PARSE_ERROR", "Dữ liệu hóa đơn từ máy chủ không hợp lệ.");
            }

            if (result == null || !result.Success || result.Data == null)
            {
                var errCode = string.IsNullOrWhiteSpace(result?.Code) ? "PARSE_ERROR" : result.Code;
                var errMsg = string.IsNullOrWhiteSpace(result?.Message) ? "Dữ liệu hóa đơn từ máy chủ rỗng hoặc không hợp lệ." : result.Message;
                return ApiResponseDto<ReceiptDto>.Error(errCode, errMsg);
            }

            return result;
        }
        catch (HttpRequestException ex)
        {
            return ApiResponseDto<ReceiptDto>.Error("NETWORK_ERROR", $"Lỗi kết nối tới máy chủ: {ex.Message}");
        }
        catch (TaskCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return ApiResponseDto<ReceiptDto>.Error("CANCELLED", "Yêu cầu lấy hóa đơn đã bị hủy.");
        }
        catch (TaskCanceledException)
        {
            return ApiResponseDto<ReceiptDto>.Error("TIMEOUT_ERROR", "Yêu cầu tới máy chủ bị hết giờ (timeout 30s).");
        }
        catch (Exception ex)
        {
            return ApiResponseDto<ReceiptDto>.Error("UNKNOWN_ERROR", $"Lỗi không xác định: {ex.Message}");
        }
    }

    // ── KIOSK HEARTBEAT ───────────────────────────────────────────────────────

    public async Task<ApiResponseDto<object>?> SendHeartbeatAsync(int kioskId, int status = 1, string? errorCode = null, string? errorMessage = null)
    {
        return await SendAsync<object>(() => _httpClient.PostAsJsonAsync("api/kiosk/heartbeat", new { kioskId, status, errorCode, errorMessage }));
    }

    public Task<ApiResponseDto<object>?> SendHeartbeatAsync(string kioskId)
    {
        return int.TryParse(kioskId, out var databaseId)
            ? SendHeartbeatAsync(databaseId)
            : Task.FromResult<ApiResponseDto<object>?>(
                ApiResponseDto<object>.Error("INVALID_KIOSK_ID", "Kiosk ID must be the numeric ID assigned by the database."));
    }

    public async Task<ApiResponseDto<object>?> SimulatePaymentWebhookAsync(string orderCode, decimal amount)
    {
        var payload = new
        {
            referenceCode = "DEV-" + DateTime.Now.Ticks.ToString(),
            amountIn = amount,
            transactionContent = orderCode
        };

        return await SendAsync<object>(() => _httpClient.PostAsJsonAsync("api/payments/sepay-webhook", payload));
    }

    public async Task<ApiResponseDto<object>?> DevSimulatePaymentSuccessAsync(string orderCode)
    {
        return await SendAsync<object>(() => _httpClient.PostAsync($"api/payments/dev-simulate-success/{Uri.EscapeDataString(orderCode)}", null));
    }

    // ── ADVERTISING ─────────────────────────────────────────────────────────────

    public async Task<ApiResponseDto<KioskAdvertisingDto>?> GetAdvertisingAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _httpClient.GetAsync("api/kiosk/advertising", cancellationToken);

            if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
            {
                return ApiResponseDto<KioskAdvertisingDto>.Error("UNAUTHORIZED", "Kiosk chưa được xác thực truy cập máy chủ.");
            }

            if (response.StatusCode == System.Net.HttpStatusCode.Forbidden)
            {
                return ApiResponseDto<KioskAdvertisingDto>.Error("FORBIDDEN", "Kiosk không có quyền truy cập dữ liệu quảng cáo.");
            }

            if (response.StatusCode == System.Net.HttpStatusCode.ServiceUnavailable)
            {
                var msg = "Nội dung quảng cáo tạm thời không khả dụng.";
                try
                {
                    var errorObj = await response.Content.ReadFromJsonAsync<ApiResponseDto<KioskAdvertisingDto>>(
                        new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true }, cancellationToken);
                    if (!string.IsNullOrWhiteSpace(errorObj?.Message) && !errorObj.Message.TrimStart().StartsWith("<"))
                    {
                        msg = errorObj.Message;
                    }
                }
                catch
                {
                    // Body không phải JSON -> giữ thông điệp an toàn
                }
                return ApiResponseDto<KioskAdvertisingDto>.Error("SERVICE_UNAVAILABLE", msg);
            }

            if (!response.IsSuccessStatusCode)
            {
                return ApiResponseDto<KioskAdvertisingDto>.Error("SERVER_ERROR", $"Lỗi máy chủ (HTTP {(int)response.StatusCode}). Vui lòng liên hệ nhân viên hỗ trợ.");
            }

            ApiResponseDto<KioskAdvertisingDto>? result = null;
            try
            {
                result = await response.Content.ReadFromJsonAsync<ApiResponseDto<KioskAdvertisingDto>>(
                    new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true }, cancellationToken);
            }
            catch (Exception)
            {
                return ApiResponseDto<KioskAdvertisingDto>.Error("JSON_PARSE_ERROR", "Dữ liệu quảng cáo từ máy chủ không hợp lệ.");
            }

            if (result == null)
            {
                return ApiResponseDto<KioskAdvertisingDto>.Error("JSON_PARSE_ERROR", "Không thể đọc dữ liệu phản hồi quảng cáo từ máy chủ.");
            }

            // Nếu success = true: Cả "SUCCESS" và "PARTIAL_SUCCESS" đều là hợp lệ (PARTIAL_SUCCESS chứa unavailableSections)
            if (result.Success)
            {
                if (result.Data == null)
                {
                    result.Data = new KioskAdvertisingDto();
                }
                return result;
            }

            // Nếu wrapper trả về success = false
            var errCode = string.IsNullOrWhiteSpace(result.Code) ? "SERVER_ERROR" : result.Code;
            var errMsg = string.IsNullOrWhiteSpace(result.Message) ? "Máy chủ từ chối yêu cầu quảng cáo." : result.Message;
            return ApiResponseDto<KioskAdvertisingDto>.Error(errCode, errMsg);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return ApiResponseDto<KioskAdvertisingDto>.Error("CANCELLED", "Yêu cầu tải quảng cáo đã bị hủy.");
        }
        catch (TaskCanceledException)
        {
            return ApiResponseDto<KioskAdvertisingDto>.Error("TIMEOUT_ERROR", "Yêu cầu tải quảng cáo bị hết giờ (timeout).");
        }
        catch (HttpRequestException ex)
        {
            return ApiResponseDto<KioskAdvertisingDto>.Error("NETWORK_ERROR", $"Lỗi kết nối tới máy chủ khi tải quảng cáo: {ex.Message}");
        }
        catch (Exception ex)
        {
            return ApiResponseDto<KioskAdvertisingDto>.Error("UNKNOWN_ERROR", $"Lỗi không xác định khi tải quảng cáo: {ex.Message}");
        }
    }
}
