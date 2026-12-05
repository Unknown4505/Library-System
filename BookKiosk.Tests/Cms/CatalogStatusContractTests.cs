using System.Net;
using System.Text;
using System.Text.Json;
using BookKiosk.CMS.Controllers;
using BookKiosk.CMS.Services;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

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

    [Fact]
    public async Task Category_in_use_conflict_is_preserved_and_displayed_by_cms()
    {
        const string message = "Danh mục đang được sử dụng bởi sách đang hoạt động.";
        var handler = new RecordingHandler(HttpStatusCode.Conflict,
            $$"""{"success":false,"code":"CATEGORY_IN_USE","message":"{{message}}"}""");
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://localhost") };
        var client = new CmsApiClient(http, NullLogger<CmsApiClient>.Instance);

        var result = await client.SetCategoryStatusAsync(11, false);
        result.Success.Should().BeFalse();
        result.Message.Should().Be(message);

        var api = new Mock<ICmsApiClient>();
        api.Setup(x => x.SetCategoryStatusAsync(11, false)).ReturnsAsync(result);
        var context = new DefaultHttpContext();
        var controller = new CategoriesController(api.Object, NullLogger<CategoriesController>.Instance)
        {
            ControllerContext = new ControllerContext { HttpContext = context },
            TempData = new TempDataDictionary(context, Mock.Of<ITempDataProvider>())
        };

        await controller.Status(11, false);
        controller.TempData["Error"].Should().Be(message);
        controller.TempData["Success"].Should().BeNull();
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        private readonly HttpStatusCode statusCode;
        private readonly string responseBody;

        public RecordingHandler(HttpStatusCode statusCode = HttpStatusCode.OK,
            string responseBody = "{\"success\":true,\"data\":true}")
        {
            this.statusCode = statusCode;
            this.responseBody = responseBody;
        }

        public HttpMethod? Method { get; private set; }
        public string? Path { get; private set; }
        public string? Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Method = request.Method;
            Path = request.RequestUri?.AbsolutePath;
            Body = request.Content == null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(statusCode)
            {
                Content = new StringContent(responseBody, Encoding.UTF8, "application/json")
            };
        }
    }
}
