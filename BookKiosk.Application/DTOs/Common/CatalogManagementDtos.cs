using System.ComponentModel.DataAnnotations;

namespace BookKiosk.Application.DTOs.Common;

/// <summary>
/// Shared idempotent status request for CMS catalog resources.
/// Business guards are enforced by the owning Application service.
/// </summary>
public sealed class CatalogStatusRequestDto
{
    [Required]
    public bool? IsActive { get; set; }
}

/// <summary>
/// Shared management-list contract. CMS always requests ten records per page.
/// </summary>
public abstract class CatalogManagementFilterDto
{
    public string? Keyword { get; set; }
    public bool? IsActive { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 10;

    public (int Page, int PageSize) NormalizePagination() =>
        PaginationGuard.Normalize(Page, PageSize, defaultPageSize: 10, maxPageSize: 100);
}

public sealed class BookManagementFilterDto : CatalogManagementFilterDto
{
    public int? CategoryId { get; set; }
}

public sealed class CategoryManagementFilterDto : CatalogManagementFilterDto
{
}

public sealed class AreaManagementFilterDto : CatalogManagementFilterDto
{
}

public sealed class SupplierManagementFilterDto : CatalogManagementFilterDto
{
}
