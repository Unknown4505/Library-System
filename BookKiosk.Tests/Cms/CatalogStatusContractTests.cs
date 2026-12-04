using System.Net;
using System.Text;
using System.Text.Json;
using BookKiosk.CMS.Services;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;

namespace BookKiosk.Tests.Cms;

public sealed class CatalogStatusContractTests
{
    [Theory]
    [InlineData("categories", 11, true)]
    [InlineData("areas", 12, false)]
    [InlineData("books", 13, true)]
    [InlineData("suppliers", 14, false)]
    public async Task Status_methods_use_patch_contract(string resource, int id, bool isActive)
    {
        var handler = new RecordingHandler();
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://localhost") };
        var client = new CmsApiClient(http, NullLogger<CmsApiClient>.Instance);

        var result = resource switch
        {
            "categories" => await client.SetCategoryStatusAsync(id, isActive),
            "areas" => await client.SetAreaStatusAsync(id, isActive),
            "books" => await client.SetBookStatusAsync(id, isActive),
            "suppliers" => await client.SetSupplierStatusAsync(id, isActive),
            _ => throw new ArgumentOutOfRangeException(nameof(resource))
        };

        result.Success.Should().BeTrue();
        handler.Method.Should().Be(HttpMethod.Patch);
        handler.Path.Should().Be($"/api/{resource}/{id}/status");
        using var body = JsonDocument.Parse(handler.Body!);
        body.RootElement.GetProperty("isActive").GetBoolean().Should().Be(isActive);
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public HttpMethod? Method { get; private set; }
        public string? Path { get; private set; }
        public string? Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Method = request.Method;
            Path = request.RequestUri?.AbsolutePath;
            Body = request.Content == null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"success\":true,\"data\":true}", Encoding.UTF8, "application/json")
            };
        }
    }
}
