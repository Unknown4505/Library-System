namespace BookKiosk.Application.DTOs.Common;

public static class PaginationGuard
{
    public static (int Page, int PageSize) Normalize(int requestedPage, int requestedPageSize, int defaultPageSize = 20, int maxPageSize = 100)
    {
        var pageSize = requestedPageSize < 1 ? defaultPageSize : Math.Min(requestedPageSize, maxPageSize);
        var page = Math.Max(1, requestedPage);
        var maxSafePage = Math.Min(int.MaxValue, ((long)int.MaxValue / pageSize) + 1L);
        return (Math.Min(page, (int)maxSafePage), pageSize);
    }

    public static int Offset(int page, int pageSize)
    {
        var offset = ((long)Math.Max(1, page) - 1L) * Math.Max(1, pageSize);
        return (int)Math.Min(offset, int.MaxValue);
    }
}
