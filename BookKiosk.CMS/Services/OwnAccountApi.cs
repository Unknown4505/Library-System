using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BookKiosk.Application.DTOs.Common;
using BookKiosk.CMS.Models.Auth;

namespace BookKiosk.CMS.Services;

public sealed class OwnAccountApi(HttpClient client, bool useMockApi)
{
    public const string Unavailable = "Không thể kết nối dịch vụ tài khoản. Vui lòng thử lại sau.";
    public const string MockUnavailable = "Tính năng tài khoản cá nhân cần kết nối API thật.";
    public bool IsMockMode => useMockApi;

    public async Task<OwnAccountProfilePage> GetProfileAsync(CancellationToken cancellationToken)
    {
        if (IsMockMode) return new(null, MockUnavailable);

        var (response, error) = await SendAsync<OwnAccountProfile>(
            new HttpRequestMessage(HttpMethod.Get, "/api/account/me"), cancellationToken);
        if (response?.Data is { UserId: > 0 } profile &&
            !string.IsNullOrWhiteSpace(profile.Username) && !string.IsNullOrWhiteSpace(profile.Role))
            return new(profile, null);

        return new(null, error ?? Unavailable);
    }

    public async Task<string?> ChangePasswordAsync(string currentPassword, string newPassword, CancellationToken cancellationToken)
    {
        if (IsMockMode) return MockUnavailable;

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/account/change-password")
        {
            Content = JsonContent.Create(new { currentPassword, newPassword })
        };
        var (response, error) = await SendAsync<JsonElement>(request, cancellationToken);
        // JsonElement distinguishes an omitted data property (Undefined) from explicit JSON null.
        return response?.Data.ValueKind == JsonValueKind.Null
            ? null
            : error ?? "API chưa xác nhận kết quả đổi mật khẩu.";
    }

    private async Task<(ApiResponseDto<T>? Response, string? Error)> SendAsync<T>(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        using (request)
        {
            var invalidInput = false;
            try
            {
                using var response = await client.SendAsync(request, cancellationToken);
                if (response.StatusCode == HttpStatusCode.BadRequest)
                {
                    invalidInput = true;
                    var rejection = await response.Content.ReadFromJsonAsync<ApiResponseDto<object>>(cancellationToken);
                    var message = rejection is { Success: false, Code: "BAD_REQUEST" } ? rejection.Message : null;
                    return (null, message switch
                    {
                        "Mật khẩu hiện tại không chính xác." => "Mật khẩu hiện tại không chính xác.",
                        "Mật khẩu mới phải khác mật khẩu hiện tại." => "Mật khẩu mới phải khác mật khẩu hiện tại.",
                        "Mật khẩu mới cần ít nhất 8 ký tự, có chữ hoa, chữ thường, chữ số và không vượt quá 72 byte UTF-8." =>
                            "Mật khẩu mới cần ít nhất 8 ký tự, có chữ hoa, chữ thường, chữ số và không vượt quá 72 byte UTF-8.",
                        _ => "Dữ liệu không hợp lệ. Vui lòng kiểm tra lại."
                    });
                }

                if (response.StatusCode != HttpStatusCode.OK)
                    return (null, response.StatusCode switch
                    {
                        HttpStatusCode.Unauthorized => "Phiên đăng nhập không hợp lệ. Vui lòng đăng xuất rồi đăng nhập lại.",
                        HttpStatusCode.Forbidden => "Bạn không có quyền thực hiện thao tác này.",
                        HttpStatusCode.Conflict => "Tài khoản đã thay đổi. Vui lòng đăng nhập lại trước khi thử lại.",
                        _ => Unavailable
                    });

                var result = await response.Content.ReadFromJsonAsync<ApiResponseDto<T>>(cancellationToken);
                return result is { Success: true, Code: "SUCCESS" } ? (result, null) : (null, Unavailable);
            }
            catch (JsonException)
            {
                return (null, invalidInput ? "Dữ liệu không hợp lệ. Vui lòng kiểm tra lại." : Unavailable);
            }
            catch (HttpRequestException)
            {
                return (null, Unavailable);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                return (null, Unavailable);
            }
        }
    }
}
