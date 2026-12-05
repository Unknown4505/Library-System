using BookKiosk.CMS.Models.Catalog;
using BookKiosk.CMS.Models.Common;
using BookKiosk.Application.DTOs.Search;

namespace BookKiosk.CMS.ViewModels.Catalog
{
    public class BookListViewModel
    {
        public PaginatedResult<BookDto> Books { get; set; } = new();

        // Filters
        public string? Keyword { get; set; }
        public int? CategoryId { get; set; }
        public int? AreaId { get; set; }
        public string? Publisher { get; set; }
        public decimal? SellingPriceMin { get; set; }
        public decimal? SellingPriceMax { get; set; }
        public decimal? CostPriceMin { get; set; }
        public decimal? CostPriceMax { get; set; }
        public bool? IsActive { get; set; }
        public BookStockStatus? StockStatus { get; set; }
        public int? MinAvailableStock { get; set; }
        public int? MaxAvailableStock { get; set; }
        public string? Sort { get; set; }
        public SearchSortDirection Direction { get; set; } = SearchSortDirection.Desc;
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 10;

        // Dropdown reference data
        public IEnumerable<CategoryDto> Categories { get; set; } = new List<CategoryDto>();
        public IEnumerable<AreaDto> Areas { get; set; } = new List<AreaDto>();
    }
}
