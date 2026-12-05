using System.Net;
using System.Text.RegularExpressions;
using BookKiosk.Application.DTOs.Search;
using BookKiosk.Application.DTOs.Users;
using BookKiosk.CMS.Models.Common;
using BookKiosk.CMS.Services;
using BookKiosk.Domain.Enums;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Moq;

namespace BookKiosk.Tests.Cms;

public sealed class PaginationRedisplayHttpTests : IDisposable
{
    private readonly WebApplicationFactory<Program> factory;
    private readonly HttpClient client;

    public PaginationRedisplayHttpTests()
    {
        var api = new Mock<ICmsApiClient>();
        api.Setup(service => service.GetAsync<PaginatedResult<CatalogSearchItemDto>>(It.IsAny<string>()))
            .ReturnsAsync(ApiResult<PaginatedResult<CatalogSearchItemDto>>.Ok(Page(
                Enumerable.Range(1, 10).Select(id => new CatalogSearchItemDto { Id = id, Name = $"Mục {id}" }).ToList(),
                page: 2, pageSize: 10, totalCount: 20)));
        api.Setup(service => service.GetUsersAsync(
                It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<bool?>()))
            .ReturnsAsync((int page, int pageSize, string? _, string? _, bool? _) =>
            {
                var totalCount = 20;
                var count = Math.Min(pageSize, Math.Max(0, totalCount - (page - 1) * pageSize));
                return ApiResult<PaginatedResult<UserDto>>.Ok(Page(
                    Enumerable.Range(1, count).Select(id => new UserDto
                    {
                        UserId = id, Username = $"qa{id}", FullName = $"QA {id}", Role = UserRole.Staff, IsActive = true
                    }).ToList(), page, pageSize, totalCount));
            });

        factory = new CustomWebApplicationFactory().WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<ICmsApiClient>();
                services.AddSingleton(api.Object);
            }));
        client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri("https://localhost")
        });
    }

    [Fact]
    public async Task Category_post_error_renders_get_pagination_links_with_original_filters()
    {
        var html = await PostInvalidAsync("/Categories", "/Categories/Create", new()
        {
            ["Name"] = " ", ["Description"] = "draft",
            ["returnUrl"] = "/Categories?keyword=van-hoc&page=2&bookCountMin=1"
        });

        html.Should().MatchRegex("href=\"/Categories\\?[^\"]*keyword=van-hoc[^\"]*bookCountMin=1[^\"]*page=1[^\"]*pageSize=10");
        html.Should().NotContain("href=\"/Categories/Create");
    }

    [Fact]
    public async Task Area_post_error_renders_get_pagination_links_with_original_filters()
    {
        var html = await PostInvalidAsync("/Areas", "/Areas/Create", new()
        {
            ["Name"] = " ",
            ["returnUrl"] = "/Areas?hasBooks=true&page=2"
        });

        html.Should().MatchRegex("href=\"/Areas\\?[^\"]*hasBooks=true[^\"]*page=1[^\"]*pageSize=10");
        html.Should().NotContain("href=\"/Areas/Create");
    }

    [Fact]
    public async Task User_post_error_renders_get_pagination_links_without_nested_list_query()
    {
        const string listQuery = "?search=qa&role=Staff&page=2";
        var html = await PostInvalidAsync("/Users", $"/Users/Create?listQuery={Uri.EscapeDataString(listQuery)}", new()
        {
            ["Username"] = "qa_user", ["FullName"] = "QA User", ["Password"] = "weak",
            ["confirmPassword"] = "different", ["Role"] = "Staff"
        });

        html.Should().MatchRegex("href=\"/Users\\?[^\"]*search=qa[^\"]*role=Staff[^\"]*page=1[^\"]*pageSize=10");
        html.Should().NotContain("href=\"/Users?listQuery=");
    }

    private async Task<string> PostInvalidAsync(string getPath, string postPath, Dictionary<string, string> values)
    {
        var get = await client.GetAsync(getPath);
        get.EnsureSuccessStatusCode();
        var getHtml = await get.Content.ReadAsStringAsync();
        var token = Regex.Match(getHtml, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;
        token.Should().NotBeEmpty();
        values["__RequestVerificationToken"] = WebUtility.HtmlDecode(token);

        using var content = new FormUrlEncodedContent(values);
        var response = await client.PostAsync(postPath, content);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
    }

    private static PaginatedResult<T> Page<T>(List<T> items, int page, int pageSize, int totalCount) => new()
    {
        Items = items,
        Page = page,
        PageSize = pageSize,
        TotalCount = totalCount,
        TotalPages = (int)Math.Ceiling((double)totalCount / pageSize),
        HasPreviousPage = page > 1,
        HasNextPage = page < (int)Math.Ceiling((double)totalCount / pageSize)
    };

    public void Dispose()
    {
        client.Dispose();
        factory.Dispose();
    }
}
