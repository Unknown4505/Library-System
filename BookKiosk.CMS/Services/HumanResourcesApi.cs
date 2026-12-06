using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace BookKiosk.CMS.Services;

public sealed record HumanResourcesApiResult(int Status, JsonNode? Data, string? Error, JsonObject? FieldErrors = null);

public sealed class HumanResourcesApi(HttpClient client)
{
    private const decimal MaxMoney = 999999999999999999m;
    private static readonly string[] WritableMoneyFields =
        ["currentBaseSalary", "hourlyRate", "allowanceAmount", "deductionAmount"];

    public Task<HumanResourcesApiResult> GetEmployeesAsync(string route, CancellationToken token) => SendAsync(HttpMethod.Get, route, null, token);
    public Task<HumanResourcesApiResult> WriteEmployeeAsync(HttpMethod method, string route, JsonElement? body, CancellationToken token) => SendRequiredPayloadAsync(method, route, body, token);
    public Task<HumanResourcesApiResult> GetWorkShiftsAsync(string route, CancellationToken token) => SendAsync(HttpMethod.Get, route, null, token);
    public async Task<HumanResourcesApiResult> GetWorkShiftByIdAsync(int id, CancellationToken token)
    {
        const int pageSize = 100;
        for (var page = 1; ; page++)
        {
            // The API exposes list/search reads, but no GET /api/work-shifts/{id}.
            // Numeric keyword search includes WorkShiftId and returns assignments.
            var result = await GetWorkShiftsAsync(
                $"/api/management/search/work-shifts?keyword={id}&page={page}&pageSize={pageSize}", token);
            if (result.Status != 200) return result;
            if (result.Data is not JsonObject data || data["items"] is not JsonArray items ||
                data["page"] is not JsonValue pageValue || !pageValue.TryGetValue<int>(out var actualPage) || actualPage != page ||
                data["totalPages"] is not JsonValue pagesValue || !pagesValue.TryGetValue<int>(out var totalPages) ||
                totalPages < 0 || items.Count > pageSize)
                return new(502, null, "API nhân sự trả danh sách ca không đúng định dạng.");

            foreach (var item in items)
                if (item is JsonObject shift && shift["workShiftId"] is JsonValue key &&
                    key.TryGetValue<int>(out var foundId) && foundId == id)
                    return new(200, shift.DeepClone(), null);

            if (page >= totalPages) return new(404, null, "Không tìm thấy ca làm.");
        }
    }
    public Task<HumanResourcesApiResult> WriteWorkShiftAsync(HttpMethod method, string route, JsonElement? body, CancellationToken token) => SendAsync(method, route, body, token);
    public Task<HumanResourcesApiResult> GetSalaryPaymentsAsync(string route, CancellationToken token) => SendAsync(HttpMethod.Get, route, null, token);
    public Task<HumanResourcesApiResult> WriteSalaryPaymentAsync(HttpMethod method, string route, JsonElement? body, CancellationToken token) => SendRequiredPayloadAsync(method, route, body, token);
    public Task<HumanResourcesApiResult> GetOperationalDataAsync(string route, CancellationToken token) => SendAsync(HttpMethod.Get, route, null, token);

    private Task<HumanResourcesApiResult> SendRequiredPayloadAsync(
        HttpMethod method, string route, JsonElement? payload, CancellationToken cancellationToken) =>
        payload is null
            ? Task.FromResult(new HumanResourcesApiResult(400, null, ErrorFor(400)))
            : SendAsync(method, route, payload, cancellationToken);

    private async Task<HumanResourcesApiResult> SendAsync(
        HttpMethod method, string route, JsonElement? payload, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, route);
        if (payload is { } body)
        {
            if (body.ValueKind != JsonValueKind.Object) return new(400, null, ErrorFor(400));
            if (!TryReadWritableMoney(body, out var monetaryValues))
                return new(400, null, ErrorFor(400));

            var parsed = JsonSerializer.Deserialize<JsonObject>(body)!;
            foreach (var (key, amount) in monetaryValues)
                parsed[key] = amount;
            request.Content = JsonContent.Create(parsed);
        }

        try
        {
            using var response = await client.SendAsync(request, cancellationToken);
            var status = (int)response.StatusCode;
            if (!response.IsSuccessStatusCode && status is not (400 or 403 or 404 or 409))
                return new(status, null, ErrorFor(status));
            var wrapper = await response.Content.ReadFromJsonAsync<JsonObject>(cancellationToken);
            if (response.IsSuccessStatusCode && wrapper?["success"] is JsonValue success &&
                success.TryGetValue<bool>(out var accepted) && accepted &&
                wrapper["code"] is JsonValue code && code.TryGetValue<string>(out var outcome) && outcome == "SUCCESS" &&
                wrapper["data"] is JsonObject or JsonArray)
            {
                var data = wrapper["data"]!;
                PreserveMoneyPrecision(data);
                return new(status, data, null);
            }

            var message = status is 400 or 403 or 404 or 409 &&
                wrapper?["success"] is JsonValue failure && failure.TryGetValue<bool>(out var rejected) && !rejected &&
                wrapper["message"] is JsonValue value && value.TryGetValue<string>(out var safe) &&
                !string.IsNullOrWhiteSpace(safe) ? safe : null;
            var fieldErrors = wrapper?["fieldErrors"] as JsonObject ?? wrapper?["errors"] as JsonObject;
            return new(response.IsSuccessStatusCode ? 502 : status, null, message ?? ErrorFor(status), fieldErrors);
        }
        catch (JsonException) { return new(502, null, "API nhân sự trả phản hồi không đúng định dạng."); }
        catch (HttpRequestException) { return new(503, null, ErrorFor(503)); }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new(504, null, "API nhân sự phản hồi quá lâu. Tải lại dữ liệu trước khi thử lại thao tác ghi.");
        }
    }

    private static string ErrorFor(int status) => status switch
    {
        400 => "Dữ liệu nhập không hợp lệ.",
        401 => "Phiên đăng nhập đã hết hạn. Vui lòng đăng nhập lại.",
        403 => "Bạn không có quyền thực hiện thao tác này.",
        404 => "Không tìm thấy dữ liệu hoặc API nhân sự chưa có trên máy chủ đang chạy.",
        409 => "Dữ liệu đã thay đổi. Tải lại và kiểm tra trước khi thử lại.",
        _ => "Chưa xác nhận được kết quả từ API nhân sự. Tải lại dữ liệu trước khi thử lại thao tác ghi."
    };

    private static bool TryParseCanonicalMoney(string raw, out decimal amount)
    {
        amount = 0;
        if (raw.Length is < 1 or > 18 || (raw.Length > 1 && raw[0] == '0')) return false;
        foreach (var character in raw)
            if (character is < '0' or > '9') return false;
        return decimal.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out amount) &&
               amount is >= 0 and <= MaxMoney;
    }

    private static bool TryReadWritableMoney(JsonElement body, out Dictionary<string, decimal> values)
    {
        values = new(StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in body.EnumerateObject())
        {
            var canonical = WritableMoneyFields.FirstOrDefault(field =>
                string.Equals(field, property.Name, StringComparison.OrdinalIgnoreCase));
            if (canonical is null) continue;

            // ASP.NET Core binds JSON names case-insensitively. Enforce the public
            // camelCase contract and reject aliases/duplicates before JsonObject
            // materialization can collapse them into a last-value-wins payload.
            if (!string.Equals(property.Name, canonical, StringComparison.Ordinal) || !seen.Add(canonical))
                return false;
            if (property.Value.ValueKind == JsonValueKind.Null) continue;
            if (property.Value.ValueKind != JsonValueKind.String ||
                !TryParseCanonicalMoney(property.Value.GetString()!, out var amount))
                return false;
            values.Add(canonical, amount);
        }
        return true;
    }

    private static bool IsMoneyField(string key) => key is
        "currentBaseSalary" or "hourlyRate" or "hourlyRateSnapshot" or "baseSalarySnapshot" or
        "allowanceAmount" or "deductionAmount" or "netSalary";

    private static string RequireExactMoney(JsonValue value)
    {
        if (value.TryGetValue<decimal>(out var numeric))
        {
            if (numeric < 0 || numeric > MaxMoney || decimal.Truncate(numeric) != numeric)
                throw new JsonException("Invalid monetary value in Human Resources response.");
            return numeric.ToString("0", CultureInfo.InvariantCulture);
        }

        if (value.TryGetValue<string>(out var raw) && TryParseCanonicalMoney(raw, out var amount))
            return amount.ToString("0", CultureInfo.InvariantCulture);
        throw new JsonException("Invalid monetary value in Human Resources response.");
    }

    // The HR contract permits 18-digit VND amounts, beyond JavaScript's safe integer range.
    // They cross the CMS JSON boundary as canonical strings so the browser never rounds them.
    private static void PreserveMoneyPrecision(JsonNode node)
    {
        if (node is JsonArray array)
        {
            foreach (var item in array)
                if (item != null) PreserveMoneyPrecision(item);
        }
        else if (node is JsonObject obj)
        {
            foreach (var (key, value) in obj.ToArray())
            {
                if (IsMoneyField(key))
                {
                    if (value is not null)
                        obj[key] = value is JsonValue amount
                            ? RequireExactMoney(amount)
                            : throw new JsonException("Invalid monetary value in Human Resources response.");
                }
                else if (value is JsonObject or JsonArray)
                {
                    PreserveMoneyPrecision(value);
                }
            }
        }
    }
}
