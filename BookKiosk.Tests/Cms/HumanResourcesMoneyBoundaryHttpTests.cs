using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using BookKiosk.CMS.Services;
using FluentAssertions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace BookKiosk.Tests.Cms;

public sealed class HumanResourcesMoneyBoundaryHttpTests
{
    public static TheoryData<string> RejectedPayloads => new()
    {
        "{\"AllowanceAmount\":\"-1\"}",
        "{\"aLlowanceAmount\":\"1.5\"}",
        "{\"allowanceAmount\":\"1000\",\"AllowanceAmount\":\"9999\"}",
        "{\"AllowanceAmount\":\"9999\",\"allowanceAmount\":\"1000\"}",
        "{\"allowanceAmount\":\"1000\",\"allowanceAmount\":\"9999\"}",
        "{\"allowanceAmount\":-1}",
        "{\"allowanceAmount\":\"1.5\"}",
        "{\"allowanceAmount\":\"1e3\"}",
        "{\"allowanceAmount\":\"1000000000000000000\"}",
        "{",
        "",
        "null"
    };

    [Theory]
    [MemberData(nameof(RejectedPayloads))]
    public async Task Invalid_or_ambiguous_money_never_reaches_backend_mutation(string payload)
    {
        using var backend = new RecordingHandler();
        using var factory = new LiveHrCmsFactory(backend);
        using var client = Client(factory);
        var token = await AntiforgeryTokenAsync(client, "/SalaryPayments");

        using var request = JsonRequest("/SalaryPayments/Create", payload, token);
        using var response = await client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        backend.CallCount.Should().Be(0);
    }

    [Fact]
    public async Task Canonical_money_crosses_actual_cms_http_boundary_as_exact_decimal_tokens()
    {
        using var backend = new RecordingHandler();
        using var factory = new LiveHrCmsFactory(backend);
        using var client = Client(factory);
        var token = await AntiforgeryTokenAsync(client, "/SalaryPayments");
        const string payload = "{\"allowanceAmount\":\"9007199254740993\",\"deductionAmount\":\"0\"}";

        using var request = JsonRequest("/SalaryPayments/Create", payload, token);
        using var response = await client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        backend.CallCount.Should().Be(1);
        using var outbound = JsonDocument.Parse(backend.LastBody!);
        outbound.RootElement.GetProperty("allowanceAmount").GetRawText().Should().Be("9007199254740993");
        outbound.RootElement.GetProperty("deductionAmount").GetRawText().Should().Be("0");
    }

    private static HttpClient Client(WebApplicationFactory<Program> factory)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://cms.bookkiosk.test/"),
            AllowAutoRedirect = false
        });
        client.DefaultRequestHeaders.Add("X-Test-Roles", "Admin");
        return client;
    }

    private static HttpRequestMessage JsonRequest(string path, string payload, string token)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path)
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json")
        };
        request.Headers.Add("RequestVerificationToken", token);
        return request;
    }

    private static async Task<string> AntiforgeryTokenAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path);
        response.EnsureSuccessStatusCode();
        var html = await response.Content.ReadAsStringAsync();
        var match = Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"",
            RegexOptions.CultureInvariant);
        match.Success.Should().BeTrue($"an antiforgery token must be rendered by {path}");
        return WebUtility.HtmlDecode(match.Groups[1].Value);
    }

    private sealed class LiveHrCmsFactory(RecordingHandler backend) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("Cms:UseMockApi", "false");
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<HumanResourcesApi>();
                services.AddSingleton(new HumanResourcesApi(new HttpClient(backend, disposeHandler: false)
                {
                    BaseAddress = new Uri("https://backend.bookkiosk.test/")
                }));
                services.AddDataProtection().UseEphemeralDataProtectionProvider();
                services.AddAuthentication("Test")
                    .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>("Test", _ => { });
            });
        }
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public int CallCount { get; private set; }
        public string? LastBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            CallCount++;
            LastBody = request.Content is null
                ? null
                : await request.Content.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    "{\"success\":true,\"code\":\"SUCCESS\",\"data\":{}}",
                    Encoding.UTF8,
                    "application/json")
            };
        }
    }
}
