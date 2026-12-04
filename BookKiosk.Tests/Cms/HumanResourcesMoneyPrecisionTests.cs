using System.Net;
using System.Text;
using System.Text.Json;
using BookKiosk.CMS.Services;
using FluentAssertions;

namespace BookKiosk.Tests.Cms;

public sealed class HumanResourcesMoneyPrecisionTests
{
    private static readonly string[] RequiredAmounts =
    [
        "0",
        "1",
        "1000",
        "9007199254740991",
        "9007199254740992",
        "9007199254740993",
        "999999999999999999"
    ];

    public static TheoryData<string> ExactAmounts => new()
    {
        "0",
        "1",
        "1000",
        "9007199254740991",
        "9007199254740992",
        "9007199254740993",
        "999999999999999999"
    };

    public static TheoryData<string> InvalidJsonAmounts => new()
    {
        "\"-1\"",
        "\"1.5\"",
        "\"1e3\"",
        "\"1000000000000000000\"",
        "\"01\"",
        "\"\"",
        "1000"
    };

    public static TheoryData<string> InvalidMoneyPropertyPayloads => new()
    {
        "{\"AllowanceAmount\":\"-1\"}",
        "{\"aLlowanceAmount\":\"1.5\"}",
        "{\"allowanceAmount\":\"1000\",\"AllowanceAmount\":\"9999\"}",
        "{\"AllowanceAmount\":\"9999\",\"allowanceAmount\":\"1000\"}",
        "{\"allowanceAmount\":\"1000\",\"allowanceAmount\":\"9999\"}"
    };

    [Fact]
    public async Task Read_path_converts_every_supported_amount_to_an_exact_json_string()
    {
        var items = string.Join(',', RequiredAmounts.Select(value => $"{{\"netSalary\":{value}}}"));
        using var handler = new StubHandler(_ => Json(HttpStatusCode.OK,
            $"{{\"success\":true,\"code\":\"SUCCESS\",\"data\":{{\"items\":[{items}]}}}}"));
        using var client = new HttpClient(handler) { BaseAddress = new Uri("https://hr.test") };

        var result = await new HumanResourcesApi(client)
            .GetSalaryPaymentsAsync("/api/management/search/salary", CancellationToken.None);

        result.Status.Should().Be(200);
        var actual = result.Data!["items"]!.AsArray()
            .Select(item => item!["netSalary"]!.GetValue<string>());
        actual.Should().Equal(RequiredAmounts);
    }

    [Theory]
    [MemberData(nameof(ExactAmounts))]
    public async Task Write_path_emits_the_exact_decimal_token_without_rounding(string amount)
    {
        string? outbound = null;
        using var handler = new StubHandler(async request =>
        {
            outbound = await request.Content!.ReadAsStringAsync();
            return Json(HttpStatusCode.OK, """{"success":true,"code":"SUCCESS","data":{}}""");
        });
        using var client = new HttpClient(handler) { BaseAddress = new Uri("https://hr.test") };
        using var document = JsonDocument.Parse($$"""{"allowanceAmount":"{{amount}}"}""");

        var result = await new HumanResourcesApi(client).WriteSalaryPaymentAsync(
            HttpMethod.Post, "/api/salary-payments", document.RootElement.Clone(), CancellationToken.None);

        result.Status.Should().Be(200);
        using var sent = JsonDocument.Parse(outbound!);
        sent.RootElement.GetProperty("allowanceAmount").ValueKind.Should().Be(JsonValueKind.Number);
        sent.RootElement.GetProperty("allowanceAmount").GetRawText().Should().Be(amount);
    }

    [Theory]
    [MemberData(nameof(InvalidJsonAmounts))]
    public async Task Write_path_rejects_noncanonical_fractional_negative_or_out_of_range_money(string jsonAmount)
    {
        using var handler = new StubHandler(_ => Task.FromException<HttpResponseMessage>(
            new InvalidOperationException("Invalid request reached Backend.")));
        using var client = new HttpClient(handler) { BaseAddress = new Uri("https://hr.test") };
        using var document = JsonDocument.Parse($$"""{"allowanceAmount":{{jsonAmount}}}""");

        var result = await new HumanResourcesApi(client).WriteSalaryPaymentAsync(
            HttpMethod.Post, "/api/salary-payments", document.RootElement.Clone(), CancellationToken.None);

        result.Status.Should().Be(400);
        handler.CallCount.Should().Be(0);
    }

    [Theory]
    [MemberData(nameof(InvalidMoneyPropertyPayloads))]
    public async Task Write_path_rejects_noncanonical_casing_and_duplicate_money_aliases(string payload)
    {
        using var handler = new StubHandler(_ => Task.FromException<HttpResponseMessage>(
            new InvalidOperationException("Invalid request reached Backend.")));
        using var client = new HttpClient(handler) { BaseAddress = new Uri("https://hr.test") };
        using var document = JsonDocument.Parse(payload);

        var result = await new HumanResourcesApi(client).WriteSalaryPaymentAsync(
            HttpMethod.Post, "/api/salary-payments", document.RootElement.Clone(), CancellationToken.None);

        result.Status.Should().Be(400);
        handler.CallCount.Should().Be(0);
    }

    [Fact]
    public async Task Required_employee_and_salary_writes_reject_missing_payload_without_backend_call()
    {
        using var handler = new StubHandler(_ => Task.FromException<HttpResponseMessage>(
            new InvalidOperationException("Missing request reached Backend.")));
        using var client = new HttpClient(handler) { BaseAddress = new Uri("https://hr.test") };
        var api = new HumanResourcesApi(client);

        (await api.WriteEmployeeAsync(HttpMethod.Post, "/api/employees", null, CancellationToken.None))
            .Status.Should().Be(400);
        (await api.WriteSalaryPaymentAsync(HttpMethod.Post, "/api/salary-payments", null, CancellationToken.None))
            .Status.Should().Be(400);
        handler.CallCount.Should().Be(0);
    }

    [Theory]
    [InlineData("-1")]
    [InlineData("1.5")]
    [InlineData("1000000000000000000")]
    public async Task Read_path_fails_safe_when_backend_returns_invalid_money(string amount)
    {
        using var handler = new StubHandler(_ => Json(HttpStatusCode.OK,
            $"{{\"success\":true,\"code\":\"SUCCESS\",\"data\":{{\"netSalary\":{amount}}}}}"));
        using var client = new HttpClient(handler) { BaseAddress = new Uri("https://hr.test") };

        var result = await new HumanResourcesApi(client)
            .GetSalaryPaymentsAsync("/api/salary-payments/1", CancellationToken.None);

        result.Status.Should().Be(502);
        result.Data.Should().BeNull();
        result.Error.Should().Be("API nhân sự trả phản hồi không đúng định dạng.");
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string body) => new(status)
    {
        Content = new StringContent(body, Encoding.UTF8, "application/json")
    };

    private sealed class StubHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> response) : HttpMessageHandler
    {
        public int CallCount { get; private set; }

        public StubHandler(Func<HttpRequestMessage, HttpResponseMessage> response)
            : this(request => Task.FromResult(response(request))) { }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            CallCount++;
            return response(request);
        }
    }
}
