using BookKiosk.Application.DTOs.Books;
using BookKiosk.Application.DTOs.Common;
using BookKiosk.Application.DTOs.HR;
using BookKiosk.Application.DTOs.Inventory;
using BookKiosk.Application.DTOs.Search;
using BookKiosk.Application.Interfaces.Repositories;
using BookKiosk.Domain.Entities;
using BookKiosk.Domain.Enums;
using BookKiosk.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace BookKiosk.Infrastructure.Repositories;

public sealed class CmsSearchRepository(ApplicationDbContext context) : ICmsSearchRepository
{
    private const int LowStockThreshold = 5;

    public async Task<PaginatedResultDto<BookDto>> BooksAsync(BookManagementSearchFilter f)
    {
        var q = context.Books.AsNoTracking().AsQueryable();
        if (f.Keyword is { } k) q = q.Where(b => b.Title.Contains(k) || b.Author.Contains(k) || b.Barcode.Contains(k) ||
            (b.Publisher != null && b.Publisher.Contains(k)) || b.Category!.Name.Contains(k) || (b.Area != null && b.Area.Name.Contains(k)));
        if (f.CategoryId.HasValue) q = q.Where(b => b.CategoryId == f.CategoryId);
        if (f.AreaId.HasValue) q = q.Where(b => b.AreaId == f.AreaId);
        if (!string.IsNullOrWhiteSpace(f.Publisher)) q = q.Where(b => b.Publisher != null && b.Publisher.Contains(f.Publisher.Trim()));
        if (f.SellingPriceMin.HasValue) q = q.Where(b => b.SellingPrice >= f.SellingPriceMin);
        if (f.SellingPriceMax.HasValue) q = q.Where(b => b.SellingPrice <= f.SellingPriceMax);
        if (f.CostPriceMin.HasValue) q = q.Where(b => b.CostPrice >= f.CostPriceMin);
        if (f.CostPriceMax.HasValue) q = q.Where(b => b.CostPrice <= f.CostPriceMax);
        if (f.IsActive.HasValue) q = q.Where(b => b.IsActive == f.IsActive);
        q = ApplyStock(q, f.StockStatus, f.MinAvailableStock, f.MaxAvailableStock);
        q = (f.Sort?.ToLowerInvariant(), f.Direction) switch
        {
            ("title", SearchSortDirection.Desc) => q.OrderByDescending(b => b.Title).ThenByDescending(b => b.BookId),
            ("title", _) => q.OrderBy(b => b.Title).ThenBy(b => b.BookId),
            ("sellingprice", SearchSortDirection.Desc) => q.OrderByDescending(b => b.SellingPrice).ThenByDescending(b => b.BookId),
            ("sellingprice", _) => q.OrderBy(b => b.SellingPrice).ThenBy(b => b.BookId),
            ("availablestock", SearchSortDirection.Desc) => q.OrderByDescending(b => b.StockQuantity - b.ReservedQuantity).ThenByDescending(b => b.BookId),
            ("availablestock", _) => q.OrderBy(b => b.StockQuantity - b.ReservedQuantity).ThenBy(b => b.BookId),
            (_, SearchSortDirection.Asc) => q.OrderBy(b => b.BookId),
            _ => q.OrderByDescending(b => b.BookId)
        };
        var count = await q.CountAsync();
        var items = await q.Skip(PaginationGuard.Offset(f.Page, f.PageSize)).Take(f.PageSize).Select(b => new BookDto
        {
            BookId=b.BookId,Barcode=b.Barcode,Title=b.Title,Author=b.Author,Publisher=b.Publisher,ImageUrl=b.ImageUrl,
            CostPrice=b.CostPrice,SellingPrice=b.SellingPrice,StockQuantity=b.StockQuantity,ReservedQuantity=b.ReservedQuantity,
            AvailableStock=b.StockQuantity-b.ReservedQuantity,IsActive=b.IsActive,CategoryId=b.CategoryId,
            CategoryName=b.Category!.Name,AreaId=b.AreaId,AreaName=b.Area == null ? null : b.Area.Name
        }).ToListAsync();
        return Page(items, count, f);
    }

    public async Task<PaginatedResultDto<MemberManagementItemDto>> MembersAsync(MemberManagementSearchFilter f)
    {
        var q = context.Members.AsNoTracking().AsQueryable();
        if (f.Keyword is { } k)
        {
            var id = int.TryParse(k, out var parsed) ? parsed : -1;
            q = q.Where(m => m.FullName.Contains(k) || m.PhoneNumber.Contains(k) || m.MemberId == id);
        }
        if (f.MinPoints.HasValue) q = q.Where(m => m.Points >= f.MinPoints);
        if (f.MaxPoints.HasValue) q = q.Where(m => m.Points <= f.MaxPoints);
        ApplyUtcDates(ref q, f.RegistrationFrom, f.RegistrationTo, m => m.CreatedAt);
        if (f.HasTransactions.HasValue) q = f.HasTransactions.Value ? q.Where(m => m.PointTransactions.Any()) : q.Where(m => !m.PointTransactions.Any());
        q = f.Direction == SearchSortDirection.Asc ? q.OrderBy(m => m.FullName).ThenBy(m => m.MemberId) : q.OrderByDescending(m => m.CreatedAt).ThenByDescending(m => m.MemberId);
        var count = await q.CountAsync();
        var items = await q.Skip(PaginationGuard.Offset(f.Page,f.PageSize)).Take(f.PageSize).Select(m => new MemberManagementItemDto
        { MemberId=m.MemberId,FullName=m.FullName,PhoneNumber=m.PhoneNumber,Points=m.Points,CreatedAt=m.CreatedAt,TransactionCount=m.PointTransactions.Count,OrderCount=m.Orders.Count }).ToListAsync();
        return Page(items,count,f);
    }

    public async Task<PaginatedResultDto<ImportReceiptDto>> ReceiptsAsync(ReceiptSearchFilter f)
    {
        var q = context.ImportReceipts.AsNoTracking().AsQueryable();
        if (f.Keyword is { } k)
        {
            var numeric = int.TryParse(k.Replace("PNK-", "", StringComparison.OrdinalIgnoreCase), out var id) ? id : -1;
            q = q.Where(r => r.ImportReceiptId == numeric || (r.CreatedByUser != null && r.CreatedByUser.FullName.Contains(k)) ||
                r.ImportReceiptDetails.Any(d => d.Book != null && (d.Book.Title.Contains(k) || d.Book.Barcode.Contains(k))));
        }
        if (f.SupplierId.HasValue) q=q.Where(r=>r.SupplierId==f.SupplierId);
        if (f.CreatedByUserId.HasValue) q=q.Where(r=>r.UserId==f.CreatedByUserId);
        ApplyUtcDates(ref q,f.FromDate,f.ToDate,r=>r.CreatedAt);
        if(f.TotalAmountMin.HasValue)q=q.Where(r=>r.TotalAmount>=f.TotalAmountMin);
        if(f.TotalAmountMax.HasValue)q=q.Where(r=>r.TotalAmount<=f.TotalAmountMax);
        if(f.TotalQuantityMin.HasValue)q=q.Where(r=>r.ImportReceiptDetails.Sum(d=>d.Quantity)>=f.TotalQuantityMin);
        if(f.TotalQuantityMax.HasValue)q=q.Where(r=>r.ImportReceiptDetails.Sum(d=>d.Quantity)<=f.TotalQuantityMax);
        q=q.OrderByDescending(r=>r.CreatedAt).ThenByDescending(r=>r.ImportReceiptId);
        var count=await q.CountAsync();
        var items=await q.Skip(PaginationGuard.Offset(f.Page,f.PageSize)).Take(f.PageSize).Select(r=>new ImportReceiptDto
        {ImportReceiptId=r.ImportReceiptId,SupplierId=r.SupplierId,SupplierName=r.Supplier!.Name,UserId=r.UserId,CreatedByName=r.CreatedByUser!.FullName,CreatedAt=r.CreatedAt,TotalAmount=r.TotalAmount,Note=r.Note,ItemCount=r.ImportReceiptDetails.Count,TotalQuantity=r.ImportReceiptDetails.Sum(d=>d.Quantity)}).ToListAsync();
        return Page(items,count,f);
    }

    public async Task<PaginatedResultDto<StockItemDto>> StockAsync(StockSearchFilter f)
    {
        var q=context.Books.AsNoTracking().AsQueryable();
        if(f.Keyword is { } k)q=q.Where(b=>b.Title.Contains(k)||b.Author.Contains(k)||b.Barcode.Contains(k));
        if(f.CategoryId.HasValue)q=q.Where(b=>b.CategoryId==f.CategoryId);
        if(f.AreaId.HasValue)q=q.Where(b=>b.AreaId==f.AreaId);
        if(f.IsActive.HasValue)q=q.Where(b=>b.IsActive==f.IsActive);
        q=ApplyStock(q,f.LowOnly?BookStockStatus.LowStock:f.StockStatus,f.AvailableStockMin,f.AvailableStockMax);
        if(f.PhysicalStockMin.HasValue)q=q.Where(b=>b.StockQuantity>=f.PhysicalStockMin);
        if(f.PhysicalStockMax.HasValue)q=q.Where(b=>b.StockQuantity<=f.PhysicalStockMax);
        if(f.ReservedStockMin.HasValue)q=q.Where(b=>b.ReservedQuantity>=f.ReservedStockMin);
        if(f.ReservedStockMax.HasValue)q=q.Where(b=>b.ReservedQuantity<=f.ReservedStockMax);
        q=q.OrderBy(b=>b.Title).ThenBy(b=>b.BookId);
        var count=await q.CountAsync();
        var items=await q.Skip(PaginationGuard.Offset(f.Page,f.PageSize)).Take(f.PageSize).Select(b=>new StockItemDto
        {BookId=b.BookId,Barcode=b.Barcode,Title=b.Title,Author=b.Author,ImageUrl=b.ImageUrl,CategoryName=b.Category!.Name,AreaName=b.Area==null?null:b.Area.Name,StockQuantity=b.StockQuantity,ReservedQuantity=b.ReservedQuantity,AvailableStock=b.StockQuantity-b.ReservedQuantity,CostPrice=b.CostPrice,SellingPrice=b.SellingPrice,IsActive=b.IsActive}).ToListAsync();
        return Page(items,count,f);
    }

    public async Task<PaginatedResultDto<PromotionSearchItemDto>> PromotionsAsync(PromotionSearchFilter f)
    {
        var now=DateTime.UtcNow;var q=context.Promotions.AsNoTracking().AsQueryable();
        if(f.Keyword is { } k)q=q.Where(p=>p.Name.Contains(k)||(p.Description!=null&&p.Description.Contains(k))||(p.VoucherDiscount!=null&&p.VoucherDiscount.Code.Contains(k))||p.ProductDiscounts.Any(d=>d.Book!=null&&(d.Book.Title.Contains(k)||d.Book.Barcode.Contains(k))));
        if(f.PromotionType.HasValue)q=q.Where(p=>p.PromotionType==f.PromotionType);
        if(f.Status.HasValue)q=f.Status switch{PromotionRuntimeStatus.Effective=>q.Where(p=>p.IsActive&&p.StartDate<=now&&p.EndDate>=now),PromotionRuntimeStatus.Upcoming=>q.Where(p=>p.IsActive&&p.StartDate>now),PromotionRuntimeStatus.Expired=>q.Where(p=>p.IsActive&&p.EndDate<now),_=>q.Where(p=>!p.IsActive)};
        var (from,to)=UtcRange(f.EffectiveFrom,f.EffectiveTo);if(from.HasValue)q=q.Where(p=>p.EndDate>=from);if(to.HasValue)q=q.Where(p=>p.StartDate<to);
        if(f.MemberOnly.HasValue)q=q.Where(p=>p.VoucherDiscount!=null&&p.VoucherDiscount.MemberOnly==f.MemberOnly);
        if(f.VoucherQuota.HasValue)q=f.VoucherQuota switch{VoucherQuotaStatus.Unlimited=>q.Where(p=>p.VoucherDiscount!=null&&!p.VoucherDiscount.UsageLimit.HasValue),VoucherQuotaStatus.Available=>q.Where(p=>p.VoucherDiscount!=null&&(!p.VoucherDiscount.UsageLimit.HasValue||p.VoucherDiscount.Redemptions.Count(r=>r.Status==VoucherRedemptionStatus.Reserved||r.Status==VoucherRedemptionStatus.Redeemed)<p.VoucherDiscount.UsageLimit)),_=>q.Where(p=>p.VoucherDiscount!=null&&p.VoucherDiscount.UsageLimit.HasValue&&p.VoucherDiscount.Redemptions.Count(r=>r.Status==VoucherRedemptionStatus.Reserved||r.Status==VoucherRedemptionStatus.Redeemed)>=p.VoucherDiscount.UsageLimit)};
        q=q.OrderByDescending(p=>p.PromotionId);var count=await q.CountAsync();
        var items=await q.Skip(PaginationGuard.Offset(f.Page,f.PageSize)).Take(f.PageSize).Select(p=>new PromotionSearchItemDto
        {PromotionId=p.PromotionId,Name=p.Name,Description=p.Description,PromotionType=p.PromotionType,StartDate=p.StartDate,EndDate=p.EndDate,IsActive=p.IsActive,VoucherCode=p.VoucherDiscount==null?null:p.VoucherDiscount.Code,MemberOnly=p.VoucherDiscount==null?null:p.VoucherDiscount.MemberOnly,UsageLimit=p.VoucherDiscount==null?null:p.VoucherDiscount.UsageLimit,ReservedCount=p.VoucherDiscount==null?0:p.VoucherDiscount.Redemptions.Count(r=>r.Status==VoucherRedemptionStatus.Reserved),RedeemedCount=p.VoucherDiscount==null?0:p.VoucherDiscount.Redemptions.Count(r=>r.Status==VoucherRedemptionStatus.Redeemed),ProductCount=p.ProductDiscounts.Count,TierCount=p.OrderDiscountTiers.Count}).ToListAsync();
        return Page(items,count,f);
    }

    public async Task<PaginatedResultDto<RedemptionSearchItemDto>> RedemptionsAsync(int promotionId,RedemptionSearchFilter f)
    {
        var q=context.VoucherRedemptions.AsNoTracking().Where(r=>r.PromotionId==promotionId);
        if(f.Keyword is { } k)q=q.Where(r=>r.Order!.OrderCode.Contains(k)||(r.Member!=null&&(r.Member.FullName.Contains(k)||r.Member.PhoneNumber.Contains(k))));
        if(f.Status.HasValue)q=q.Where(r=>r.Status==f.Status);if(f.IsMember.HasValue)q=f.IsMember.Value?q.Where(r=>r.MemberId.HasValue):q.Where(r=>!r.MemberId.HasValue);
        ApplyUtcDates(ref q,f.CreatedFrom,f.CreatedTo,r=>r.CreatedAt);ApplyNullableUtcDates(ref q,f.RedeemedFrom,f.RedeemedTo,r=>r.RedeemedAt);ApplyNullableUtcDates(ref q,f.ReleasedFrom,f.ReleasedTo,r=>r.ReleasedAt);
        q=q.OrderByDescending(r=>r.CreatedAt).ThenByDescending(r=>r.VoucherRedemptionId);var count=await q.CountAsync();
        var items=await q.Skip(PaginationGuard.Offset(f.Page,f.PageSize)).Take(f.PageSize).Select(r=>new RedemptionSearchItemDto{VoucherRedemptionId=r.VoucherRedemptionId,PromotionId=r.PromotionId,OrderId=r.OrderId,OrderCode=r.Order!.OrderCode,MemberId=r.MemberId,MemberName=r.Member==null?null:r.Member.FullName,MemberPhone=r.Member==null?null:r.Member.PhoneNumber,Status=r.Status,CreatedAt=r.CreatedAt,RedeemedAt=r.RedeemedAt,ReleasedAt=r.ReleasedAt}).ToListAsync();return Page(items,count,f);
    }

    public async Task<PointHistorySearchResultDto> PointHistoryAsync(int memberId,PointHistorySearchFilter f)
    {
        var memberHistory=context.PointTransactions.AsNoTracking().Where(t=>t.MemberId==memberId);
        var totalEarned=await memberHistory.Where(t=>t.Type==PointTransactionType.Earned).SumAsync(t=>(int?)t.Points)??0;
        var totalRedeemed=await memberHistory.Where(t=>t.Type==PointTransactionType.Redeemed).SumAsync(t=>(int?)t.Points)??0;
        var q=memberHistory;if(f.Keyword is { } k){var id=int.TryParse(k,out var p)?p:-1;q=q.Where(t=>t.PointTransactionId==id||(t.Order!=null&&t.Order.OrderCode.Contains(k))||(t.Description!=null&&t.Description.Contains(k)));}
        if(f.TransactionType.HasValue)q=q.Where(t=>t.Type==f.TransactionType);ApplyUtcDates(ref q,f.FromDate,f.ToDate,t=>t.CreatedAt);if(f.MinPoints.HasValue)q=q.Where(t=>t.Points>=f.MinPoints);if(f.MaxPoints.HasValue)q=q.Where(t=>t.Points<=f.MaxPoints);
        q=q.OrderByDescending(t=>t.CreatedAt).ThenByDescending(t=>t.PointTransactionId);var count=await q.CountAsync();var items=await q.Skip(PaginationGuard.Offset(f.Page,f.PageSize)).Take(f.PageSize).Select(t=>new PointHistorySearchItemDto{PointTransactionId=t.PointTransactionId,MemberId=t.MemberId,OrderId=t.OrderId,OrderCode=t.Order==null?null:t.Order.OrderCode,Type=t.Type,Points=t.Points,Description=t.Description,CreatedAt=t.CreatedAt}).ToListAsync();return new PointHistorySearchResultDto{Items=items,TotalCount=count,Page=f.Page,PageSize=f.PageSize,TotalEarnedPoints=totalEarned,TotalRedeemedPoints=totalRedeemed};
    }

    public async Task<PaginatedResultDto<CatalogSearchItemDto>> CategoriesAsync(CatalogSearchFilter f)
    {
        var q = context.Categories.AsNoTracking().AsQueryable();
        if (f.Keyword is { } keyword)
            q = q.Where(category => category.Name.Contains(keyword) ||
                (category.Description != null && category.Description.Contains(keyword)));
        if (f.IsActive.HasValue) q = q.Where(category => category.IsActive == f.IsActive);
        if (f.HasBooks.HasValue)
            q = f.HasBooks.Value ? q.Where(category => category.Books.Any()) : q.Where(category => !category.Books.Any());
        if (f.BookCountMin.HasValue) q = q.Where(category => category.Books.Count >= f.BookCountMin);
        if (f.BookCountMax.HasValue) q = q.Where(category => category.Books.Count <= f.BookCountMax);

        q = q.OrderBy(category => category.Name).ThenBy(category => category.CategoryId);
        var count = await q.CountAsync();
        var items = await q.Skip(PaginationGuard.Offset(f.Page, f.PageSize)).Take(f.PageSize)
            .Select(category => new CatalogSearchItemDto
            {
                Id = category.CategoryId,
                Name = category.Name,
                Description = category.Description,
                IsActive = category.IsActive,
                BookCount = category.Books.Count,
                ActiveBookCount = category.Books.Count(book => book.IsActive)
            }).ToListAsync();
        return Page(items, count, f);
    }

    public async Task<PaginatedResultDto<CatalogSearchItemDto>> AreasAsync(CatalogSearchFilter f)
    {
        var q = context.Areas.AsNoTracking().AsQueryable();
        if (f.Keyword is { } keyword)
            q = q.Where(area => area.Name.Contains(keyword) ||
                (area.MapCoordinates != null && area.MapCoordinates.Contains(keyword)));
        if (f.IsActive.HasValue) q = q.Where(area => area.IsActive == f.IsActive);
        if (f.HasBooks.HasValue)
            q = f.HasBooks.Value ? q.Where(area => area.Books.Any()) : q.Where(area => !area.Books.Any());
        if (f.BookCountMin.HasValue) q = q.Where(area => area.Books.Count >= f.BookCountMin);
        if (f.BookCountMax.HasValue) q = q.Where(area => area.Books.Count <= f.BookCountMax);

        q = q.OrderBy(area => area.Name).ThenBy(area => area.AreaId);
        var count = await q.CountAsync();
        var items = await q.Skip(PaginationGuard.Offset(f.Page, f.PageSize)).Take(f.PageSize)
            .Select(area => new CatalogSearchItemDto
            {
                Id = area.AreaId,
                Name = area.Name,
                Description = area.MapCoordinates,
                IsActive = area.IsActive,
                BookCount = area.Books.Count,
                ActiveBookCount = area.Books.Count(book => book.IsActive)
            }).ToListAsync();
        return Page(items, count, f);
    }

    public async Task<PaginatedResultDto<SupplierSearchItemDto>> SuppliersAsync(SupplierSearchFilter f)
    {
        var q=context.Suppliers.AsNoTracking().AsQueryable();if(f.Keyword is { } k)q=q.Where(s=>s.Name.Contains(k)||(s.PhoneNumber!=null&&s.PhoneNumber.Contains(k))||(s.ContactName!=null&&s.ContactName.Contains(k))||(s.Email!=null&&s.Email.Contains(k)));if(f.IsActive.HasValue)q=q.Where(s=>s.IsActive==f.IsActive);if(f.HasImportReceipts.HasValue)q=f.HasImportReceipts.Value?q.Where(s=>s.ImportReceipts.Any()):q.Where(s=>!s.ImportReceipts.Any());
        var(from,to)=UtcRange(f.LastImportFrom,f.LastImportTo);if(from.HasValue)q=q.Where(s=>s.ImportReceipts.Any()&&s.ImportReceipts.Max(r=>r.CreatedAt)>=from);if(to.HasValue)q=q.Where(s=>s.ImportReceipts.Any()&&s.ImportReceipts.Max(r=>r.CreatedAt)<to);if(f.ReceiptCountMin.HasValue)q=q.Where(s=>s.ImportReceipts.Count>=f.ReceiptCountMin);if(f.ReceiptCountMax.HasValue)q=q.Where(s=>s.ImportReceipts.Count<=f.ReceiptCountMax);
        q=q.OrderBy(s=>s.Name).ThenBy(s=>s.SupplierId);var count=await q.CountAsync();var items=await q.Skip(PaginationGuard.Offset(f.Page,f.PageSize)).Take(f.PageSize).Select(s=>new SupplierSearchItemDto{SupplierId=s.SupplierId,Name=s.Name,ContactName=s.ContactName,PhoneNumber=s.PhoneNumber,Email=s.Email,Address=s.Address,IsActive=s.IsActive,ReceiptCount=s.ImportReceipts.Count,LastImportAt=s.ImportReceipts.Select(r=>(DateTime?)r.CreatedAt).Max()}).ToListAsync();return Page(items,count,f);
    }

    public async Task<PaginatedResultDto<WorkShiftDto>> WorkShiftsAsync(WorkShiftManagementSearchFilter f)
    {
        var q=context.WorkShifts.AsNoTracking().AsQueryable();if(f.Keyword is { } k){var id=int.TryParse(k,out var p)?p:-1;q=q.Where(s=>s.WorkShiftId==id||s.ShiftName.Contains(k)||s.Assignments.Any(a=>a.Employee.FullName.Contains(k)||a.Employee.EmployeeCode.Contains(k)));}if(f.FromDate.HasValue)q=q.Where(s=>s.WorkDate>=f.FromDate);if(f.ToDate.HasValue)q=q.Where(s=>s.WorkDate<=f.ToDate);if(f.Status.HasValue)q=q.Where(s=>s.Status==f.Status);if(f.EmployeeId.HasValue)q=q.Where(s=>s.Assignments.Any(a=>a.EmployeeId==f.EmployeeId));if(f.KioskId.HasValue)q=q.Where(s=>s.Assignments.Any(a=>a.AssignedKioskId==f.KioskId));if(f.AssignmentActive.HasValue)q=q.Where(s=>s.Assignments.Any(a=>a.IsActive==f.AssignmentActive));
        q=q.OrderByDescending(s=>s.WorkDate).ThenBy(s=>s.StartTime).ThenBy(s=>s.WorkShiftId);var count=await q.CountAsync();var page=await q.Skip(PaginationGuard.Offset(f.Page,f.PageSize)).Take(f.PageSize).Include(s=>s.Assignments).ThenInclude(a=>a.Employee).Include(s=>s.Assignments).ThenInclude(a=>a.AssignedKiosk).ToListAsync();var items=page.Select(s=>new WorkShiftDto{WorkShiftId=s.WorkShiftId,ShiftName=s.ShiftName,WorkDate=s.WorkDate,StartTime=s.StartTime,EndTime=s.EndTime,Status=s.Status,FinalizedAt=s.FinalizedAt,FinalizedByUserId=s.FinalizedByUserId,Assignments=s.Assignments.Select(a=>new ShiftAssignmentDto{AssignmentId=a.AssignmentId,EmployeeId=a.EmployeeId,EmployeeCode=a.Employee.EmployeeCode,EmployeeName=a.Employee.FullName,AssignedKioskId=a.AssignedKioskId,AssignedKioskName=a.AssignedKiosk?.KioskName,WorkedHours=a.WorkedHours,IsActive=a.IsActive,Note=a.Note}).ToList()}).ToList();return Page(items,count,f);
    }

    public async Task<PaginatedResultDto<SalaryPaymentDto>> SalaryAsync(SalaryManagementSearchFilter f,int? actorUserId=null)
    {
        var q=context.SalaryPayments.AsNoTracking().AsQueryable();if(actorUserId.HasValue)q=q.Where(s=>s.Status==SalaryPaymentStatus.Paid&&s.Employee!.UserId==actorUserId);if(f.Keyword is { } k){var id=int.TryParse(k,out var p)?p:-1;q=q.Where(s=>s.SalaryPaymentId==id||s.Employee!.EmployeeCode.Contains(k)||s.Employee.FullName.Contains(k));}if(f.EmployeeId.HasValue&&!actorUserId.HasValue)q=q.Where(s=>s.EmployeeId==f.EmployeeId);if(f.EmploymentType.HasValue)q=q.Where(s=>s.EmploymentTypeSnapshot==f.EmploymentType);if(f.PayMonth.HasValue)q=q.Where(s=>s.PayMonth==f.PayMonth);if(f.PayYear.HasValue)q=q.Where(s=>s.PayYear==f.PayYear);if(f.Status.HasValue&&!actorUserId.HasValue)q=q.Where(s=>s.Status==f.Status);if(f.NetSalaryMin.HasValue)q=q.Where(s=>s.NetSalary>=f.NetSalaryMin);if(f.NetSalaryMax.HasValue)q=q.Where(s=>s.NetSalary<=f.NetSalaryMax);ApplyNullableUtcDates(ref q,f.PaidFrom,f.PaidTo,s=>s.PaidAt);
        q=q.OrderByDescending(s=>s.PayYear).ThenByDescending(s=>s.PayMonth).ThenBy(s=>s.Employee!.EmployeeCode).ThenBy(s=>s.SalaryPaymentId);var count=await q.CountAsync();var items=await q.Skip(PaginationGuard.Offset(f.Page,f.PageSize)).Take(f.PageSize).Select(s=>new SalaryPaymentDto{SalaryPaymentId=s.SalaryPaymentId,EmployeeId=s.EmployeeId,EmployeeCode=s.Employee!.EmployeeCode,EmployeeName=s.Employee.FullName,PayMonth=s.PayMonth,PayYear=s.PayYear,EmploymentTypeSnapshot=s.EmploymentTypeSnapshot,WorkedHoursSnapshot=s.WorkedHoursSnapshot,HourlyRateSnapshot=s.HourlyRateSnapshot,BaseSalarySnapshot=s.BaseSalarySnapshot,AllowanceAmount=s.AllowanceAmount,DeductionAmount=s.DeductionAmount,NetSalary=s.NetSalary,Status=s.Status,PaidByUserId=s.PaidByUserId,PaidAt=s.PaidAt,Note=s.Note}).ToListAsync();return Page(items,count,f);
    }

    private static IQueryable<Book> ApplyStock(IQueryable<Book> q,BookStockStatus? status,int? min,int? max){if(status==BookStockStatus.Available)q=q.Where(b=>b.StockQuantity-b.ReservedQuantity>0);if(status==BookStockStatus.LowStock)q=q.Where(b=>b.StockQuantity-b.ReservedQuantity>=0&&b.StockQuantity-b.ReservedQuantity<=LowStockThreshold);if(status==BookStockStatus.OutOfStock)q=q.Where(b=>b.StockQuantity-b.ReservedQuantity<=0);if(min.HasValue)q=q.Where(b=>b.StockQuantity-b.ReservedQuantity>=min);if(max.HasValue)q=q.Where(b=>b.StockQuantity-b.ReservedQuantity<=max);return q;}
    private static PaginatedResultDto<T> Page<T>(List<T> items,int count,CmsSearchFilter f)=>new(){Items=items,TotalCount=count,Page=f.Page,PageSize=f.PageSize};
    private static (DateTime? From,DateTime? To) UtcRange(DateOnly? from,DateOnly? to)=>(from.HasValue?DateTime.SpecifyKind(from.Value.ToDateTime(TimeOnly.MinValue).AddHours(-7),DateTimeKind.Utc):null,to.HasValue?DateTime.SpecifyKind(to.Value.AddDays(1).ToDateTime(TimeOnly.MinValue).AddHours(-7),DateTimeKind.Utc):null);
    private static void ApplyUtcDates<T>(ref IQueryable<T> q,DateOnly? from,DateOnly? to,System.Linq.Expressions.Expression<Func<T,DateTime>> selector){var range=UtcRange(from,to);if(range.From.HasValue){var p=selector.Parameters[0];q=q.Where(System.Linq.Expressions.Expression.Lambda<Func<T,bool>>(System.Linq.Expressions.Expression.GreaterThanOrEqual(selector.Body,System.Linq.Expressions.Expression.Constant(range.From.Value)),p));}if(range.To.HasValue){var p=selector.Parameters[0];q=q.Where(System.Linq.Expressions.Expression.Lambda<Func<T,bool>>(System.Linq.Expressions.Expression.LessThan(selector.Body,System.Linq.Expressions.Expression.Constant(range.To.Value)),p));}}
    private static void ApplyNullableUtcDates<T>(ref IQueryable<T> q,DateOnly? from,DateOnly? to,System.Linq.Expressions.Expression<Func<T,DateTime?>> selector){var range=UtcRange(from,to);if(range.From.HasValue){var p=selector.Parameters[0];q=q.Where(System.Linq.Expressions.Expression.Lambda<Func<T,bool>>(System.Linq.Expressions.Expression.GreaterThanOrEqual(selector.Body,System.Linq.Expressions.Expression.Convert(System.Linq.Expressions.Expression.Constant(range.From.Value),typeof(DateTime?))),p));}if(range.To.HasValue){var p=selector.Parameters[0];q=q.Where(System.Linq.Expressions.Expression.Lambda<Func<T,bool>>(System.Linq.Expressions.Expression.LessThan(selector.Body,System.Linq.Expressions.Expression.Convert(System.Linq.Expressions.Expression.Constant(range.To.Value),typeof(DateTime?))),p));}}
}
