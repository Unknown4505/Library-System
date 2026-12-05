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

    [Fact]
    public void Own_salary_second_page_requires_two_items_for_twelve_records()
    {
        const string invalid = """{"items":[11],"page":2,"pageSize":10,"totalCount":12,"totalPages":2,"hasNextPage":false,"hasPreviousPage":true}""";
        const string valid = """{"items":[11,12],"page":2,"pageSize":10,"totalCount":12,"totalPages":2,"hasNextPage":false,"hasPreviousPage":true}""";
        Action deserialize = () => JsonSerializer.Deserialize<PaginatedResult<int>>(invalid, Web);
        deserialize.Should().Throw<JsonException>();
        JsonSerializer.Deserialize<PaginatedResult<int>>(valid, Web)!.Items.Should().Equal(11, 12);
    }

    [Fact]
    public async Task Out_of_range_page_with_remaining_data_reloads_last_page_once()
    {
        var calls = new List<int>();
        Task<ApiResult<PaginatedResult<int>>> Load(int page)
        {
            calls.Add(page);
            return Task.FromResult(ApiResult<PaginatedResult<int>>.Ok(page == 4
                ? new PaginatedResult<int> { Items = [], Page = 4, PageSize = 10, TotalCount = 15, TotalPages = 2, HasNextPage = false, HasPreviousPage = true }
                : new PaginatedResult<int> { Items = [11, 12, 13, 14, 15], Page = 2, PageSize = 10, TotalCount = 15, TotalPages = 2, HasNextPage = false, HasPreviousPage = true }));
        }
        var result = await IPagination.LoadAsync(4, Load);
        result.Data!.Items.Should().HaveCount(5);
        calls.Should().Equal(4, 2);
    }

    [Fact]
    public void Member_point_history_uses_shared_mvc_pagination()
    {
        var view = ReadCms("Views", "Members", "Details.cshtml");
        view.Should().Contain("<partial name=\"_Pagination\" model=\"Model.PointHistoryPage\"");
        view.Should().NotContain("<ul class=\"pagination justify-content-end");
    }

    [Fact]
    public void Supplier_stock_and_member_lists_force_shared_page_size_and_boundary_recovery()
    {
        var suppliers = ReadCms("Controllers", "SuppliersController.cs");
        var inventory = ReadCms("Controllers", "InventoryController.cs");
        var members = ReadCms("Controllers", "MembersController.cs");
        suppliers.Should().Contain("PageSize = IPagination.ListPageSize").And.Contain("IPagination.LoadAsync");
        inventory.Should().Contain("PageSize = IPagination.ListPageSize").And.Contain("IPagination.LoadAsync(vm.Page");
        members.Should().Contain("PageSize = IPagination.ListPageSize").And.Contain("LoadHistory(Math.Max(1, history.TotalPages))");
        suppliers.Should().NotContain("Math.Clamp(pageSize");
        inventory.Should().NotContain("Math.Clamp(pageSize");
        members.Should().NotContain("Math.Clamp(pageSize");
    }

    private static string ReadCms(params string[] parts)
    {
        var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "BookKiosk.CMS"));
        return File.ReadAllText(Path.Combine([root, .. parts]));
    }
}
