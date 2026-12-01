using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace BookKiosk.CMS.Models.Common
{
    public interface IPagination
    {
        const int ListPageSize = 10;
        int PageIndex { get; }
        int TotalCount { get; }
        int TotalPages { get; }
        bool HasPreviousPage { get; }
        bool HasNextPage { get; }

        static async Task<ApiResult<PaginatedResult<T>>> LoadAsync<T>(
            int page, Func<int, Task<ApiResult<PaginatedResult<T>>>> loadPage)
        {
            page = Math.Max(1, page);
            var result = await loadPage(page);
            if (result.Success && result.Data is { } data && data.PageIndex > Math.Max(1, data.TotalPages))
                return await loadPage(Math.Max(1, data.TotalPages));
            return result;
        }
    }

    public class PaginatedResult<T> : IPagination
    {
        public List<T> Items { get; set; } = new();

        /// <summary>
        /// Đồng bộ với thuộc tính 'page' trả về từ Backend API
        /// </summary>
        [JsonPropertyName("page")]
        public int Page
        {
            get => PageIndex;
            set => PageIndex = value;
        }

        public int PageIndex { get; set; } = 1;
        public int PageSize { get; set; } = 12;
        public int TotalCount { get; set; }

        private int _totalPages;
        public int TotalPages
        {
            get => _totalPages > 0 ? _totalPages : (PageSize > 0 ? (int)Math.Ceiling((double)TotalCount / PageSize) : 0);
            set => _totalPages = value;
        }

        public bool HasPreviousPage => PageIndex > 1;
        public bool HasNextPage => PageIndex < TotalPages;
    }
}
