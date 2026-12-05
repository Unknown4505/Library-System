using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using BookKiosk.CMS.Models.Catalog;
using BookKiosk.CMS.Models.Common;
using BookKiosk.CMS.Models.Inventory;
using BookKiosk.CMS.Services;
using BookKiosk.CMS.ViewModels.Promotions;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Moq;

namespace BookKiosk.Tests.Cms;

public sealed class VndAmountModelBindingTests : IDisposable
{
    private readonly VndMutationProbe _probe = new();
    private readonly WebApplicationFactory<Program> _factory;
    private readonly HttpClient _client;

    public VndAmountModelBindingTests()
    {
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("Cms:UseMockApi", "true");
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton(_probe);
                services.AddControllersWithViews()
                    .AddApplicationPart(typeof(VndBindingProbeController).Assembly);
            });
        });
        _client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri("https://localhost")
        });
    }

    [Fact]
    public async Task CanonicalInteger_BindsAndSendsExactMutationPayload()
    {
        var response = await PostBookAsync("150000");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var payload = await response.Content.ReadFromJsonAsync<VndBindingResult>();
        payload.Should().NotBeNull();
        payload!.RequiredAmount.Should().Be(150000m);
        _probe.Calls.Should().Be(1);
        _probe.LastAmount.Should().Be(150000m);
    }

    [Theory]
    [InlineData("1.5")]
    [InlineData("1000.50")]
    [InlineData("abc")]
    [InlineData("1e5")]
    [InlineData("79228162514264337593543950336")]
    [InlineData("-1")]
    [InlineData("")]
    [InlineData("9007199254740992")]
    [InlineData("150.000")]
    public async Task InvalidCanonicalAmount_RejectsBeforeMutation(string input)
    {
        var response = await PostBookAsync(input);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        _probe.Calls.Should().Be(0);
    }

    [Fact]
    public async Task NullableEmpty_BindsNull()
    {
        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["RequiredAmount"] = "150000",
            ["OptionalAmount"] = ""
        });

        var response = await _client.PostAsync("/__tests/vnd-binding/book", form);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var payload = await response.Content.ReadFromJsonAsync<VndBindingResult>();
        payload!.OptionalAmount.Should().BeNull();
        _probe.Calls.Should().Be(1);
    }

    [Fact]
    public async Task Zero_BindsAndDefersFieldSpecificBusinessRules()
    {
        var response = await PostBookAsync("0");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        _probe.LastAmount.Should().Be(0m);
    }

    [Fact]
    public async Task InvalidDynamicInventoryItem_RejectsBeforeMutation()
    {
        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["SupplierId"] = "1",
            ["Items[0].BookId"] = "10",
            ["Items[0].Quantity"] = "10",
            ["Items[0].CostPrice"] = "1.5",
            ["Items[0].ImportPrice"] = "150000"
        });

        var response = await _client.PostAsync("/__tests/vnd-binding/inventory", form);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        _probe.Calls.Should().Be(0);
    }

    [Fact]
    public async Task ValidDynamicInventoryItem_SendsCanonicalQuantityAndAmount()
    {
        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["SupplierId"] = "1",
            ["Items[0].BookId"] = "10",
            ["Items[0].Quantity"] = "10",
            ["Items[0].CostPrice"] = "150000",
            ["Items[0].ImportPrice"] = "150000"
        });

        var response = await _client.PostAsync("/__tests/vnd-binding/inventory", form);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        _probe.Calls.Should().Be(1);
        _probe.LastQuantity.Should().Be(10);
        _probe.LastAmount.Should().Be(150000m);
    }

    [Fact]
    public async Task InvalidDynamicPromotionDiscount_RejectsBeforeMutation()
    {
        using var form = PromotionForm("1000.50");

        var response = await _client.PostAsync("/__tests/vnd-binding/promotion", form);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        _probe.Calls.Should().Be(0);
    }

    [Fact]
    public async Task ValidDynamicPromotionDiscount_UsesSameCompletePayloadAndMutatesOnce()
    {
        using var form = PromotionForm("150000");

        var response = await _client.PostAsync("/__tests/vnd-binding/promotion", form);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        _probe.Calls.Should().Be(1);
        _probe.LastAmount.Should().Be(150000m);
    }

    [Fact]
    public async Task ActualBooksCreate_DecimalCostPrice_DoesNotCallMutationApi()
    {
        var (factory, client, api, token) = await CreateBooksClientAsync();
        using (factory)
        using (client)
        using (var form = BookForm(token, "1.5"))
        {
            var response = await client.PostAsync("/Books/Create", form);

            response.StatusCode.Should().Be(HttpStatusCode.OK);
            api.Verify(x => x.CreateBookAsync(It.IsAny<CreateBookDto>()), Times.Never);
        }
    }

    [Fact]
    public async Task ActualBooksCreate_CanonicalMoney_SendsExactMutationPayload()
    {
        var (factory, client, api, token) = await CreateBooksClientAsync();
        CreateBookDto? captured = null;
        api.Setup(x => x.CreateBookAsync(It.IsAny<CreateBookDto>()))
            .Callback<CreateBookDto>(dto => captured = dto)
            .ReturnsAsync(ApiResult<int>.Ok(123));
        using (factory)
        using (client)
        using (var form = BookForm(token, "150000"))
        {
            var response = await client.PostAsync("/Books/Create", form);

            response.StatusCode.Should().Be(HttpStatusCode.Redirect);
            api.Verify(x => x.CreateBookAsync(It.IsAny<CreateBookDto>()), Times.Once);
            captured.Should().NotBeNull();
            captured!.CostPrice.Should().Be(150000m);
            captured.SellingPrice.Should().Be(200000m);
        }
    }

    private Task<HttpResponseMessage> PostBookAsync(string amount)
    {
        _probe.Reset();
        return _client.PostAsync("/__tests/vnd-binding/book", new FormUrlEncodedContent(
            new Dictionary<string, string> { ["RequiredAmount"] = amount }));
    }

    private static async Task<(WebApplicationFactory<Program> Factory, HttpClient Client,
        Mock<ICmsApiClient> Api, string Token)> CreateBooksClientAsync()
    {
        var api = new Mock<ICmsApiClient>(MockBehavior.Strict);
        api.Setup(x => x.GetCategoriesAsync())
            .ReturnsAsync(ApiResult<IEnumerable<CategoryDto>>.Ok(Array.Empty<CategoryDto>()));
        api.Setup(x => x.GetAreasAsync())
            .ReturnsAsync(ApiResult<IEnumerable<AreaDto>>.Ok(Array.Empty<AreaDto>()));
        var factory = new CustomWebApplicationFactory().WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<ICmsApiClient>();
                services.AddSingleton(api.Object);
            }));
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri("https://localhost")
        });
        var page = await client.GetStringAsync("/Books/Create");
        var match = Regex.Match(page, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"");
        match.Success.Should().BeTrue("Books/Create must render an antiforgery token");
        return (factory, client, api, WebUtility.HtmlDecode(match.Groups[1].Value));
    }

    private static FormUrlEncodedContent BookForm(string token, string costPrice) => new(new Dictionary<string, string>
    {
        ["__RequestVerificationToken"] = token,
        ["Barcode"] = "QA-MONEY-128",
        ["Title"] = "QA Money Binder",
        ["Author"] = "QA",
        ["CostPrice"] = costPrice,
        ["SellingPrice"] = "200000",
        ["StockQuantity"] = "0",
        ["CategoryId"] = "1",
        ["IsActive"] = "true"
    });

    private static FormUrlEncodedContent PromotionForm(string discountAmount) => new(new Dictionary<string, string>
    {
        ["Name"] = "QA Promotion Money",
        ["PromotionType"] = "2",
        ["StartDate"] = "2026-12-01",
        ["EndDate"] = "2026-12-31",
        ["IsActive"] = "true",
        ["ProductDiscounts[0].BookId"] = "10",
        ["ProductDiscounts[0].BookTitle"] = "QA Book",
        ["ProductDiscounts[0].DiscountAmount"] = discountAmount
    });

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }
}

public sealed class VndBindingRequest
{
    [Required]
    [Range(0d, 9_007_199_254_740_991d)]
    [VndAmount]
    public decimal RequiredAmount { get; set; }

    [VndAmount]
    public decimal? OptionalAmount { get; set; }
}

public sealed record VndBindingResult(decimal RequiredAmount, decimal? OptionalAmount);

public sealed class VndMutationProbe
{
    public int Calls { get; private set; }
    public decimal LastAmount { get; private set; }
    public int LastQuantity { get; private set; }

    public void Mutate(decimal amount, int quantity = 0)
    {
        Calls++;
        LastAmount = amount;
        LastQuantity = quantity;
    }

    public void Reset()
    {
        Calls = 0;
        LastAmount = 0;
        LastQuantity = 0;
    }
}

[Route("__tests/vnd-binding")]
public sealed class VndBindingProbeController(VndMutationProbe probe) : ControllerBase
{
    [HttpPost("book")]
    public IActionResult Book([FromForm] VndBindingRequest request)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState);
        probe.Mutate(request.RequiredAmount);
        return Ok(new VndBindingResult(request.RequiredAmount, request.OptionalAmount));
    }

    [HttpPost("inventory")]
    public IActionResult Inventory([FromForm] CreateImportReceiptDto request)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState);
        var item = request.Items.Single();
        probe.Mutate(item.ImportPrice, item.Quantity);
        return Ok();
    }

    [HttpPost("promotion")]
    public IActionResult Promotion([FromForm] PromotionFormViewModel request)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState);
        probe.Mutate(request.ProductDiscounts.Single().DiscountAmount);
        return Ok();
    }
}
