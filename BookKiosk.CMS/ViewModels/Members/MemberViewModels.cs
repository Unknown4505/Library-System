using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using BookKiosk.CMS.Models.Members;
using BookKiosk.CMS.Models.Common;
using BookKiosk.Application.DTOs.Search;
using BookKiosk.Domain.Enums;

namespace BookKiosk.CMS.ViewModels.Members
{
    public class MemberIndexViewModel
    {
        [Display(Name = "Số điện thoại thành viên")]
        public string? PhoneNumber { get; set; }

        public MemberDto? Member { get; set; }
        public IEnumerable<PointTransactionDto> RecentHistory { get; set; } = new List<PointTransactionDto>();

        public bool IsSearched { get; set; }
        public bool IsNotFound { get; set; }
        public string? Message { get; set; }
        public PaginatedResult<MemberManagementItemDto> Members { get; set; } = new();
        public string? Keyword { get; set; }
        public int? MinPoints { get; set; }
        public int? MaxPoints { get; set; }
        public DateOnly? RegistrationFrom { get; set; }
        public DateOnly? RegistrationTo { get; set; }
        public bool? HasTransactions { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 10;
    }

    public class MemberFormViewModel
    {
        public int MemberId { get; set; }

        [Required(ErrorMessage = "Số điện thoại thành viên không được để trống")]
        [RegularExpression(@"^(03|05|07|08|09)\d{8}$", ErrorMessage = "Số điện thoại không đúng định dạng di động Việt Nam (10 số, bắt đầu bằng 03, 05, 07, 08, 09)")]
        [Display(Name = "Số điện thoại thành viên")]
        public string PhoneNumber { get; set; } = string.Empty;

        [Required(ErrorMessage = "Họ và tên thành viên không được để trống")]
        [MaxLength(255, ErrorMessage = "Họ và tên tối đa 255 ký tự")]
        [Display(Name = "Họ và tên thành viên")]
        public string FullName { get; set; } = string.Empty;

        [Display(Name = "Điểm tích lũy hiện tại")]
        public int Points { get; set; }

        public bool IsEditMode => MemberId > 0;
    }

    public class MemberDetailsViewModel
    {
        public MemberDto Member { get; set; } = new();
        public PointHistorySearchResultDto PointHistory { get; set; } = new();
        public PaginatedResult<PointHistorySearchItemDto> PointHistoryPage => new()
        {
            Items = PointHistory.Items,
            Page = PointHistory.Page,
            PageSize = PointHistory.PageSize,
            TotalCount = PointHistory.TotalCount,
            TotalPages = PointHistory.TotalPages,
            HasNextPage = PointHistory.HasNextPage,
            HasPreviousPage = PointHistory.HasPreviousPage
        };
        public string? Keyword { get; set; }
        public PointTransactionType? TransactionType { get; set; }
        public DateOnly? FromDate { get; set; }
        public DateOnly? ToDate { get; set; }
        public int? MinPoints { get; set; }
        public int? MaxPoints { get; set; }
        public int Page { get; set; } = 1;
    }
}
