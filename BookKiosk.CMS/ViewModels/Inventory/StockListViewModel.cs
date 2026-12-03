using BookKiosk.CMS.Models.Inventory;
using BookKiosk.CMS.Models.Common;
using BookKiosk.CMS.Models.Catalog;
using BookKiosk.Application.DTOs.Search;

namespace BookKiosk.CMS.ViewModels.Inventory
{
    public class StockListViewModel
    {
        public PaginatedResult<StockItemDto> Stock { get; set; } = new();
        public IEnumerable<StockItemDto> StockItems => Stock.Items;

        // KPI metrics
        public int TotalItems => StockItems?.Count() ?? 0;
        public int TotalStockQuantity => StockItems?.Sum(s => s.StockQuantity) ?? 0;
        public int LowStockCount => StockItems?.Count(s => s.IsLowStock && s.AvailableStock > 0) ?? 0;
        public int OutOfStockCount => StockItems?.Count(s => s.AvailableStock <= 0) ?? 0;

        // Bộ lọc
        public bool LowOnly { get; set; }
        public string? Keyword { get; set; }
        public int? CategoryId { get; set; }
        public int? AreaId { get; set; }
        public bool? IsActive { get; set; }
        public BookStockStatus? StockStatus { get; set; }
        public int? PhysicalStockMin { get; set; }
        public int? PhysicalStockMax { get; set; }
        public int? ReservedStockMin { get; set; }
        public int? ReservedStockMax { get; set; }
        public int? AvailableStockMin { get; set; }
        public int? AvailableStockMax { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 10;
        public IEnumerable<CategoryDto> Categories { get; set; } = new List<CategoryDto>();
        public IEnumerable<AreaDto> Areas { get; set; } = new List<AreaDto>();

        // Trạng thái lỗi / không khả dụng
        public bool IsUnavailable { get; set; }
        public string? ErrorMessage { get; set; }

        // Model cho popup điều chỉnh kiểm kê
        public AdjustStockDto AdjustModel { get; set; } = new();
    }
}
