using BookKiosk.CMS.Models.Inventory;
using BookKiosk.CMS.Models.Common;
using BookKiosk.Application.DTOs.Search;

namespace BookKiosk.CMS.ViewModels.Inventory
{
    public class SupplierListViewModel
    {
        public PaginatedResult<SupplierSearchItemDto> Results { get; set; } = new();
        public IEnumerable<SupplierSearchItemDto> Suppliers => Results.Items;
        public string? SearchKeyword { get; set; }
        public bool ShowInactive { get; set; }
        public bool? IsActive { get; set; }
        public bool? HasImportReceipts { get; set; }
        public DateOnly? LastImportFrom { get; set; }
        public DateOnly? LastImportTo { get; set; }
        public int? ReceiptCountMin { get; set; }
        public int? ReceiptCountMax { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 10;
        public CreateSupplierDto CreateForm { get; set; } = new();
        public UpdateSupplierDto EditForm { get; set; } = new();
        public int? EditId { get; set; }
        public string? ActiveForm { get; set; }
        public string? LoadError { get; set; }
    }
}
