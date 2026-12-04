using AutoMapper;
using BookKiosk.Application.DTOs.Common;
using BookKiosk.Application.DTOs.Promotions;
using BookKiosk.Application.Interfaces.Repositories;
using BookKiosk.Domain.Entities;
using BookKiosk.Domain.Enums;

namespace BookKiosk.Application.Services;

public interface IPromotionService
{
    Task<ApiResponseDto<PaginatedResultDto<PromotionDto>>> GetPromotionsAsync(int page, int pageSize);
    Task<ApiResponseDto<PromotionDto>> GetPromotionByIdAsync(int id);
    Task<ApiResponseDto<PromotionDto>> CreatePromotionAsync(CreatePromotionDto request);
    Task<ApiResponseDto<PromotionDto>> UpdatePromotionAsync(int id, UpdatePromotionDto request);
    Task<ApiResponseDto<PromotionDto>> UpdatePromotionAsync(int id, PromotionDto request);
    Task<ApiResponseDto<bool>> DeletePromotionAsync(int id);
    Task<ApiResponseDto<bool>> TogglePromotionActiveAsync(int id, bool isActive);
    Task<ApiResponseDto<PaginatedResultDto<VoucherRedemptionDto>>> GetVoucherRedemptionsAsync(int id, int page, int pageSize);
}

public sealed class PromotionService : IPromotionService
{
    private readonly IUnitOfWork unitOfWork;
    private readonly IPromotionRepository repository;
    private readonly IMapper mapper;

    public PromotionService(IUnitOfWork unitOfWork, IPromotionRepository repository, IMapper mapper)
    {
        this.unitOfWork = unitOfWork;
        this.repository = repository;
        this.mapper = mapper;
    }

    public async Task<ApiResponseDto<PaginatedResultDto<PromotionDto>>> GetPromotionsAsync(int page, int pageSize)
    {
        (page, pageSize) = PaginationGuard.Normalize(page, pageSize, 10, 10);
        var (promotions, totalCount) = await repository.GetPagedAsync(page, pageSize);
        var pageItems = promotions.ToList();
        var usage = await repository.GetVoucherUsageByPromotionIdsAsync(
            pageItems.Where(p => p.PromotionType == PromotionType.VoucherDiscount).Select(p => p.PromotionId));
        return ApiResponseDto<PaginatedResultDto<PromotionDto>>.Ok(new()
        {
            Items = pageItems.Select(p => Map(p, usage.TryGetValue(p.PromotionId, out var counts) ? counts : null)).ToList(),
            TotalCount = totalCount, Page = page, PageSize = pageSize
        });
    }

    public async Task<ApiResponseDto<PromotionDto>> GetPromotionByIdAsync(int id)
    {
        var entity = await repository.GetByIdAsync(id);
        return entity == null ? ApiResponseDto<PromotionDto>.Error("NOT_FOUND", "Không tìm thấy khuyến mãi.") : ApiResponseDto<PromotionDto>.Ok(Map(entity));
    }

    public async Task<ApiResponseDto<PromotionDto>> CreatePromotionAsync(CreatePromotionDto request)
    {
        var error = await ValidateAsync(request.Name, request.StartDate, request.EndDate, request.PromotionType,
            request.OrderDiscountTiers, request.ProductDiscounts, request.VoucherDiscount);
        if (error != null) return ApiResponseDto<PromotionDto>.Error("BAD_REQUEST", error);
        var entity = NewPromotion(request.Name, request.Description, request.PromotionType, request.StartDate, request.EndDate, request.IsActive);
        ApplyNewDetails(entity, request.OrderDiscountTiers, request.ProductDiscounts, request.VoucherDiscount);
        await unitOfWork.BeginTransactionAsync();
        try
        {
            await repository.AddAsync(entity);
            await unitOfWork.SaveChangesAsync();
            await unitOfWork.CommitAsync();
            return ApiResponseDto<PromotionDto>.Ok(Map(entity), "Tạo chương trình khuyến mãi thành công.");
        }
        catch { await unitOfWork.RollbackAsync(); throw; }
    }

    public async Task<ApiResponseDto<PromotionDto>> UpdatePromotionAsync(int id, UpdatePromotionDto request)
    {
        var entity = await repository.GetByIdAsync(id);
        if (entity == null) return ApiResponseDto<PromotionDto>.Error("NOT_FOUND", "Không tìm thấy khuyến mãi.");
        var error = await ValidateAsync(request.Name, request.StartDate, request.EndDate, request.PromotionType,
            request.OrderDiscountTiers, request.ProductDiscounts, request.VoucherDiscount, id);
        if (error != null) return ApiResponseDto<PromotionDto>.Error("BAD_REQUEST", error);
        var hasHistory = await repository.HasPromotionHistoryAsync(id);
        if (hasHistory && entity.PromotionType != request.PromotionType)
            return ApiResponseDto<PromotionDto>.Error("CONFLICT", "Không thể đổi loại khuyến mãi đã được đơn hàng hoặc voucher tham chiếu.");
        if (entity.PromotionType == PromotionType.VoucherDiscount && request.PromotionType == PromotionType.VoucherDiscount)
        {
            var current = entity.VoucherDiscount!;
            if (hasHistory && current.Code != NormalizeVoucherCode(request.VoucherDiscount!.Code))
                return ApiResponseDto<PromotionDto>.Error("CONFLICT", "Mã voucher đã phát sinh lịch sử sử dụng nên không thể thay đổi.");
            var usage = await repository.GetVoucherUsageAsync(id);
            if (request.VoucherDiscount!.UsageLimit.HasValue && request.VoucherDiscount.UsageLimit < usage.Reserved + usage.Redeemed)
                return ApiResponseDto<PromotionDto>.Error("CONFLICT", "Tổng lượt không được thấp hơn số lượt đã giữ và đã sử dụng.");
        }
        await unitOfWork.BeginTransactionAsync();
        try
        {
            entity.Name = request.Name.Trim(); entity.Description = request.Description?.Trim();
            entity.StartDate = request.StartDate.ToUniversalTime(); entity.EndDate = request.EndDate.ToUniversalTime(); entity.IsActive = request.IsActive;
            if (entity.PromotionType == PromotionType.VoucherDiscount && request.PromotionType == PromotionType.VoucherDiscount)
                ApplyVoucher(entity.VoucherDiscount!, request.VoucherDiscount!);
            else
            {
                await repository.ClearPromotionDetailsAsync(id);
                entity.OrderDiscount = null; entity.OrderDiscountTiers.Clear(); entity.ProductDiscounts.Clear(); entity.VoucherDiscount = null;
                entity.PromotionType = request.PromotionType;
                ApplyNewDetails(entity, request.OrderDiscountTiers, request.ProductDiscounts, request.VoucherDiscount);
            }
            await unitOfWork.SaveChangesAsync(); await unitOfWork.CommitAsync();
            return ApiResponseDto<PromotionDto>.Ok(Map(await repository.GetByIdAsync(id) ?? entity), "Cập nhật chương trình khuyến mãi thành công.");
        }
        catch { await unitOfWork.RollbackAsync(); throw; }
    }

    public Task<ApiResponseDto<PromotionDto>> UpdatePromotionAsync(int id, PromotionDto request) => UpdatePromotionAsync(id, new UpdatePromotionDto
    {
        Name = request.Name, Description = request.Description, PromotionType = request.PromotionType,
        StartDate = request.StartDate, EndDate = request.EndDate, IsActive = request.IsActive,
        OrderDiscount = request.OrderDiscount, OrderDiscountTiers = request.OrderDiscountTiers,
        ProductDiscounts = request.ProductDiscounts, VoucherDiscount = request.VoucherDiscount
    });

    public async Task<ApiResponseDto<bool>> TogglePromotionActiveAsync(int id, bool isActive)
    {
        var entity = await repository.GetByIdAsync(id);
        if (entity == null) return ApiResponseDto<bool>.Error("NOT_FOUND", "Không tìm thấy khuyến mãi.");
        if (isActive && entity.EndDate < DateTime.UtcNow) return ApiResponseDto<bool>.Error("CONFLICT", "Không thể kích hoạt khuyến mãi đã hết hạn.");
        entity.IsActive = isActive; await unitOfWork.SaveChangesAsync();
        return ApiResponseDto<bool>.Ok(true, isActive ? "Kích hoạt chương trình khuyến mãi thành công." : "Tạm ngưng chương trình khuyến mãi thành công.");
    }

    public async Task<ApiResponseDto<bool>> DeletePromotionAsync(int id)
    {
        var entity = await repository.GetByIdAsync(id);
        if (entity == null) return ApiResponseDto<bool>.Error("NOT_FOUND", "Không tìm thấy khuyến mãi.");
        entity.IsActive = false; await unitOfWork.SaveChangesAsync(); return ApiResponseDto<bool>.Ok(true);
    }

    public async Task<ApiResponseDto<PaginatedResultDto<VoucherRedemptionDto>>> GetVoucherRedemptionsAsync(int id, int page, int pageSize)
    {
        page = Math.Max(1, page); pageSize = Math.Clamp(pageSize, 1, 100);
        var promotion = await repository.GetByIdAsync(id);
        if (promotion?.PromotionType != PromotionType.VoucherDiscount)
            return ApiResponseDto<PaginatedResultDto<VoucherRedemptionDto>>.Error("NOT_FOUND", "Không tìm thấy chương trình voucher.");
        var (items, total) = await repository.GetVoucherRedemptionsAsync(id, page, pageSize);
        return ApiResponseDto<PaginatedResultDto<VoucherRedemptionDto>>.Ok(new()
        {
            Page = page, PageSize = pageSize, TotalCount = total,
            Items = items.Select(x => new VoucherRedemptionDto
            {
                VoucherRedemptionId = x.VoucherRedemptionId, PromotionId = x.PromotionId,
                OrderId = x.OrderId, OrderCode = x.Order?.OrderCode ?? $"Order #{x.OrderId}",
                MemberId = x.MemberId, MemberName = x.Member?.FullName, Status = (int)x.Status,
                CreatedAt = DateTime.SpecifyKind(x.CreatedAt, DateTimeKind.Utc),
                RedeemedAt = x.RedeemedAt.HasValue ? DateTime.SpecifyKind(x.RedeemedAt.Value, DateTimeKind.Utc) : null,
                ReleasedAt = x.ReleasedAt.HasValue ? DateTime.SpecifyKind(x.ReleasedAt.Value, DateTimeKind.Utc) : null
            }).ToList()
        });
    }

    private PromotionDto Map(Promotion entity, (int Reserved, int Redeemed)? usage = null)
    {
        var dto = mapper.Map<PromotionDto>(entity);
        dto.StartDate = DateTime.SpecifyKind(entity.StartDate, DateTimeKind.Utc);
        dto.EndDate = DateTime.SpecifyKind(entity.EndDate, DateTimeKind.Utc);
        dto.OrderDiscountTiers = entity.OrderDiscountTiers.OrderBy(x => x.TierLevel).Select(x => new PromotionOrderDiscountTierDto
            { TierLevel = x.TierLevel, MinOrderValue = x.MinOrderValue, DiscountAmount = x.DiscountAmount }).ToList();
        if (dto.OrderDiscountTiers.Count == 0 && entity.OrderDiscount != null)
            dto.OrderDiscountTiers.Add(new() { TierLevel = 1, MinOrderValue = entity.OrderDiscount.MinOrderValue, DiscountAmount = entity.OrderDiscount.DiscountAmount });
        if (entity.VoucherDiscount != null)
        {
            dto.VoucherDiscount = new PromotionVoucherDiscountDto
            {
                Code = entity.VoucherDiscount.Code, MinOrderValue = entity.VoucherDiscount.MinOrderValue,
                DiscountAmount = entity.VoucherDiscount.DiscountAmount, UsageLimit = entity.VoucherDiscount.UsageLimit,
                PerMemberLimit = entity.VoucherDiscount.PerMemberLimit, MemberOnly = entity.VoucherDiscount.MemberOnly,
                ReservedCount = usage?.Reserved ?? entity.VoucherDiscount.Redemptions.Count(x => x.Status == VoucherRedemptionStatus.Reserved),
                RedeemedCount = usage?.Redeemed ?? entity.VoucherDiscount.Redemptions.Count(x => x.Status == VoucherRedemptionStatus.Redeemed)
            };
        }
        return dto;
    }

    private static Promotion NewPromotion(string name, string? description, PromotionType type, DateTime start, DateTime end, bool active) =>
        new() { Name = name.Trim(), Description = description?.Trim(), PromotionType = type, StartDate = start.ToUniversalTime(), EndDate = end.ToUniversalTime(), IsActive = active };

    private static void ApplyNewDetails(Promotion entity, IEnumerable<PromotionOrderDiscountTierDto> tiers,
        IEnumerable<PromotionProductDiscountDto> products, PromotionVoucherDiscountDto? voucher)
    {
        if (entity.PromotionType == PromotionType.OrderDiscount)
        {
            foreach (var tier in tiers.OrderBy(x => x.TierLevel)) entity.OrderDiscountTiers.Add(new PromotionOrderDiscountTier
                { TierLevel = tier.TierLevel, MinOrderValue = tier.MinOrderValue, DiscountAmount = tier.DiscountAmount });
            var first = tiers.Single(x => x.TierLevel == 1);
            entity.OrderDiscount = new PromotionOrderDiscount { MinOrderValue = first.MinOrderValue, DiscountAmount = first.DiscountAmount };
        }
        else if (entity.PromotionType == PromotionType.ProductDiscount)
            foreach (var product in products) entity.ProductDiscounts.Add(new PromotionProductDiscount { BookId = product.BookId, DiscountAmount = product.DiscountAmount });
        else { entity.VoucherDiscount = new PromotionVoucherDiscount(); ApplyVoucher(entity.VoucherDiscount, voucher!); }
    }

    private static void ApplyVoucher(PromotionVoucherDiscount target, PromotionVoucherDiscountDto source)
    {
        target.Code = NormalizeVoucherCode(source.Code); target.MinOrderValue = source.MinOrderValue; target.DiscountAmount = source.DiscountAmount;
        target.UsageLimit = source.UsageLimit; target.PerMemberLimit = source.PerMemberLimit; target.MemberOnly = source.MemberOnly;
    }

    public static string NormalizeVoucherCode(string? code) => (code ?? string.Empty).Trim().ToUpperInvariant();

    private async Task<string?> ValidateAsync(string name, DateTime start, DateTime end, PromotionType type,
        List<PromotionOrderDiscountTierDto>? tiers, List<PromotionProductDiscountDto>? products,
        PromotionVoucherDiscountDto? voucher, int? existingId = null)
    {
        if (string.IsNullOrWhiteSpace(name)) return "Tên chương trình khuyến mãi không được để trống.";
        if (start.Kind == DateTimeKind.Unspecified || end.Kind == DateTimeKind.Unspecified) return "Thời gian phải chứa múi giờ UTC hoặc offset.";
        if (start.ToUniversalTime() > end.ToUniversalTime()) return "Ngày bắt đầu không được lớn hơn ngày kết thúc.";
        tiers ??= new(); products ??= new();
        if (type == PromotionType.OrderDiscount)
        {
            if (products.Count != 0 || voucher != null) return "Mỗi khuyến mãi chỉ được cấu hình chi tiết đúng loại.";
            if (tiers.Count != 3 || !tiers.Select(x => x.TierLevel).OrderBy(x => x).SequenceEqual(new[] { 1, 2, 3 })) return "Khuyến mãi hóa đơn mới phải có đủ ba mức 1, 2, 3.";
            var ordered = tiers.OrderBy(x => x.TierLevel).ToList();
            if (ordered.Any(x => x.MinOrderValue <= 0 || x.DiscountAmount <= 0 || decimal.Truncate(x.MinOrderValue) != x.MinOrderValue || decimal.Truncate(x.DiscountAmount) != x.DiscountAmount || x.DiscountAmount >= x.MinOrderValue))
                return "Ngưỡng và tiền giảm phải là số nguyên VND dương; tiền giảm phải nhỏ hơn ngưỡng.";
            if (!(ordered[0].MinOrderValue < ordered[1].MinOrderValue && ordered[1].MinOrderValue < ordered[2].MinOrderValue) || !(ordered[0].DiscountAmount < ordered[1].DiscountAmount && ordered[1].DiscountAmount < ordered[2].DiscountAmount)) return "Ngưỡng và tiền giảm phải tăng dần theo mức.";
        }
        else if (type == PromotionType.ProductDiscount)
        {
            if (tiers.Count != 0 || voucher != null || products.Count == 0) return "Cấu hình giảm theo sản phẩm không hợp lệ.";
            if (products.Any(x => x.BookId <= 0 || x.DiscountAmount <= 0 || decimal.Truncate(x.DiscountAmount) != x.DiscountAmount)) return "Sách và tiền giảm phải hợp lệ.";
            var duplicate = products.GroupBy(x => x.BookId).FirstOrDefault(x => x.Count() > 1); if (duplicate != null) return $"Trùng cấu hình sách ID {duplicate.Key}.";
            var ids = products.Select(x => x.BookId).Distinct().ToList(); var existing = await repository.GetExistingBookIdsAsync(ids);
            var missing = ids.Except(existing).ToList(); if (missing.Count != 0) return $"Sách ID {string.Join(", ", missing)} không tồn tại.";
        }
        else if (type == PromotionType.VoucherDiscount)
        {
            if (tiers.Count != 0 || products.Count != 0 || voucher == null) return "Cấu hình voucher không hợp lệ.";
            var code = NormalizeVoucherCode(voucher.Code);
            if (!System.Text.RegularExpressions.Regex.IsMatch(code, "^[A-Z0-9_-]{4,32}$")) return "Mã voucher dài 4–32 ký tự và chỉ gồm A-Z, 0-9, - hoặc _.";
            if (await repository.VoucherCodeExistsAsync(code, existingId)) return "Mã voucher đã tồn tại.";
            if (voucher.MinOrderValue <= 0 || voucher.DiscountAmount <= 0 || decimal.Truncate(voucher.MinOrderValue) != voucher.MinOrderValue || decimal.Truncate(voucher.DiscountAmount) != voucher.DiscountAmount || voucher.DiscountAmount >= voucher.MinOrderValue) return "Ngưỡng voucher phải lớn hơn tiền giảm và là số nguyên VND dương.";
            if (voucher.UsageLimit is < 1 || voucher.PerMemberLimit is < 1) return "Giới hạn lượt dùng phải >= 1.";
            if (voucher.PerMemberLimit.HasValue && !voucher.MemberOnly) return "Giới hạn theo thành viên yêu cầu MemberOnly=true.";
        }
        else return "Loại khuyến mãi không hợp lệ.";
        return null;
    }
}
