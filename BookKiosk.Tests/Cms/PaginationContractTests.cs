using System.Text.Json;
using BookKiosk.CMS.Models.Common;
using FluentAssertions;

namespace BookKiosk.Tests.Cms;

public sealed class PaginationContractTests
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void Empty_metadata_matches_backend_contract(int page)
    {
        var json = $$"""{"items":[],"page":{{page}},"pageSize":10,"totalCount":0,"totalPages":0,"hasNextPage":false,"hasPreviousPage":false}""";
        var result = JsonSerializer.Deserialize<PaginatedResult<int>>(json, Web);
        result.Should().NotBeNull();
        result!.HasPreviousPage.Should().BeFalse();
    }

    [Fact]
    public async Task Page_two_empty_reloads_page_one_once_with_same_loader()
    {
        var calls = new List<int>();
        Task<ApiResult<PaginatedResult<int>>> Load(int page)
        {
            calls.Add(page);
            return Task.FromResult(ApiResult<PaginatedResult<int>>.Ok(new PaginatedResult<int>
            {
                Items = [], Page = page, PageSize = 10, TotalCount = 0, TotalPages = 0,
                HasNextPage = false, HasPreviousPage = false
            }));
        }
        var result = await IPagination.LoadAsync(2, Load);
        result.Success.Should().BeTrue();
        calls.Should().Equal(2, 1);
    }

    [Fact]
    public void Invalid_empty_previous_flag_remains_rejected()
    {
        const string json = """{"items":[],"page":2,"pageSize":10,"totalCount":0,"totalPages":0,"hasNextPage":false,"hasPreviousPage":true}""";
        var action = () => JsonSerializer.Deserialize<PaginatedResult<int>>(json, Web);
        action.Should().Throw<JsonException>();
    }

    [Fact]
    public void Reduced_last_page_remains_valid()
    {
        const string json = """{"items":[11,12,13,14,15],"page":2,"pageSize":10,"totalCount":15,"totalPages":2,"hasNextPage":false,"hasPreviousPage":true}""";
        JsonSerializer.Deserialize<PaginatedResult<int>>(json, Web)!.Items.Should().HaveCount(5);
    }
}
