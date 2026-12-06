using BookKiosk.Application.DTOs.Search;
using BookKiosk.CMS.Models.Common;

namespace BookKiosk.CMS.ViewModels.Catalog;

public sealed class CatalogSearchViewModel
{
    public PaginatedResult<CatalogSearchItemDto> Results { get; set; } = new();
    public string? Keyword { get; set; }
    public bool? IsActive { get; set; }
    public bool? HasBooks { get; set; }
    public int? BookCountMin { get; set; }
    public int? BookCountMax { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 10;
    public string? ActiveForm { get; set; }
    public int? EditId { get; set; }
    public string FormName { get; set; } = string.Empty;
    public string? FormDescription { get; set; }
    public string? ListReturnUrl { get; set; }
}
