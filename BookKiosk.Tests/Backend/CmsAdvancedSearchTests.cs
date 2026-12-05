using BookKiosk.Application.DTOs.Books;
using BookKiosk.Application.DTOs.Common;
using BookKiosk.Application.DTOs.Search;
using BookKiosk.Application.Interfaces.Repositories;
using BookKiosk.Application.Services;
using BookKiosk.CMS.Helpers;
using FluentAssertions;
using Moq;

namespace BookKiosk.Tests.Backend;

public sealed class CmsAdvancedSearchTests
{
    [Fact]
    public async Task Search_normalizes_keyword_and_default_cms_pagination_before_repository()
    {
        var repository = new Mock<ICmsSearchRepository>();
        BookManagementSearchFilter? captured = null;
        repository.Setup(r => r.BooksAsync(It.IsAny<BookManagementSearchFilter>()))
            .Callback<BookManagementSearchFilter>(filter => captured = filter)
            .ReturnsAsync(new PaginatedResultDto<BookDto>());

        await new CmsSearchService(repository.Object).BooksAsync(new BookManagementSearchFilter
        {
            Keyword = "  Clean Code  ", Page = 0, PageSize = 0
        });

        captured.Should().NotBeNull();
        captured!.Keyword.Should().Be("Clean Code");
        captured.Page.Should().Be(1);
        captured.PageSize.Should().Be(10);
    }

    [Theory]
    [InlineData(-1, 10)]
    [InlineData(100, 99)]
    public async Task Book_price_range_rejects_negative_or_reversed_values(decimal min, decimal max)
    {
        var service = new CmsSearchService(Mock.Of<ICmsSearchRepository>());
        var action = () => service.BooksAsync(new BookManagementSearchFilter { SellingPriceMin = min, SellingPriceMax = max });
        await action.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task Book_price_range_rejects_fractional_vnd()
    {
        var service = new CmsSearchService(Mock.Of<ICmsSearchRepository>());
        var action = () => service.BooksAsync(new BookManagementSearchFilter { SellingPriceMin = 1000.5m });
        await action.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task Search_rejects_keyword_longer_than_two_hundred_characters()
    {
        var service = new CmsSearchService(Mock.Of<ICmsSearchRepository>());
        var action = () => service.MembersAsync(new MemberManagementSearchFilter { Keyword = new string('a', 201) });
        await action.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task Date_filter_rejects_from_after_to()
    {
        var service = new CmsSearchService(Mock.Of<ICmsSearchRepository>());
        var action = () => service.PointHistoryAsync(1, new PointHistorySearchFilter
        {
            FromDate = new DateOnly(2026, 12, 4), ToDate = new DateOnly(2026, 12, 3)
        });
        await action.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task Member_context_rejects_non_positive_identifier()
    {
        var service = new CmsSearchService(Mock.Of<ICmsSearchRepository>());
        var action = () => service.PointHistoryAsync(0, new PointHistorySearchFilter());
        await action.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public void Query_string_preserves_filters_with_invariant_values_for_pagination()
    {
        var query = SearchQueryString.Build(new BookManagementSearchFilter
        {
            Keyword = "  C# & SQL  ",
            SellingPriceMin = 1000.5m,
            IsActive = false,
            StockStatus = BookStockStatus.LowStock,
            Direction = SearchSortDirection.Desc,
            Page = 3,
            PageSize = 10
        });

        query.Should().Contain("keyword=C%23%20%26%20SQL");
        query.Should().Contain("sellingPriceMin=1000.5");
        query.Should().Contain("isActive=false");
        query.Should().Contain("stockStatus=2");
        query.Should().Contain("direction=2");
        query.Should().Contain("page=3");
        query.Should().Contain("pageSize=10");
    }
}
