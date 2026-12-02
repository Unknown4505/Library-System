using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;
using System.Text.Json;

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

    public class PaginatedResult<T> : IPagination, IJsonOnDeserialized
    {
        [JsonRequired]
        public List<T> Items { get; set; } = new();

        /// <summary>
        /// Đồng bộ với thuộc tính 'page' trả về từ Backend API
        /// </summary>
        [JsonPropertyName("page")]
        [JsonRequired]
        public int Page
        {
            get => PageIndex;
            set => PageIndex = value;
        }

        public int PageIndex { get; set; } = 1;
        [JsonRequired]
        public int PageSize { get; set; } = IPagination.ListPageSize;
        [JsonRequired]
        public int TotalCount { get; set; }

        [JsonRequired]
        public int TotalPages { get; set; }

        // The current BE DTO omits hasPreviousPage. Keep that compatibility until #121
        // lands, but honor and validate navigation metadata when it is supplied.
        private bool? _hasPreviousPage;
        private bool? _hasNextPage;
        public bool HasPreviousPage
        {
            get => _hasPreviousPage ?? PageIndex > 1;
            set => _hasPreviousPage = value;
        }
        public bool HasNextPage
        {
            get => _hasNextPage ?? PageIndex < TotalPages;
            set => _hasNextPage = value;
        }

        void IJsonOnDeserialized.OnDeserialized()
        {
            if (Items is null || PageIndex < 1 || PageSize < 1 || TotalCount < 0 ||
                TotalPages != (int)Math.Ceiling((double)TotalCount / PageSize) ||
                Items.Count != Math.Min(PageSize, Math.Max(0L, TotalCount - ((long)PageIndex - 1) * PageSize)) ||
                _hasNextPage is null || HasNextPage != (PageIndex < TotalPages) ||
                HasPreviousPage != (PageIndex > 1))
                throw new JsonException("API trả metadata phân trang không hợp lệ.");
        }
    }
}
