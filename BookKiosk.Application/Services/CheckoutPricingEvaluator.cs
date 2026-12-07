using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using BookKiosk.Application.DTOs.Order;
using BookKiosk.Application.Interfaces.Repositories;
using BookKiosk.Domain.Entities;
using BookKiosk.Domain.Enums;

namespace BookKiosk.Application.Services;

public interface ICheckoutPricingEvaluator
{
    Task<CheckoutPricingEvaluation> EvaluateAsync(
        IReadOnlyCollection<CheckoutItemDto> requestedItems,
        int? memberId,
        string? voucherCode,
        int pointsToUse,
        bool lockVoucherQuota = false);
}

public sealed class PricingChangedException : InvalidOperationException
{
    public CheckoutPreviewResponseDto CurrentQuote { get; }
    public PricingChangedException(CheckoutPreviewResponseDto currentQuote)
        : base("Giá hoặc điều kiện khuyến mãi đã thay đổi. Vui lòng xác nhận lại báo giá mới.") => CurrentQuote = currentQuote;
}

public sealed class CheckoutPricingEvaluation
{
    public required CheckoutPreviewResponseDto Quote { get; init; }
    public required Dictionary<int, Book> Books { get; init; }
    public required IReadOnlyList<CheckoutItemDto> Items { get; init; }
    public required Dictionary<int, decimal> ProductDiscountsPerUnit { get; init; }
    public PromotionVoucherDiscount? AppliedVoucher { get; init; }
}

/// <summary>Canonical, mutation-free Promotion V9 pricing used by every checkout channel.</summary>
public sealed class CheckoutPricingEvaluator : ICheckoutPricingEvaluator
{
    private readonly IOrderRepository _orders;
    private readonly IPromotionRepository _promotions;
    private readonly IMemberRepository _members;

    public CheckoutPricingEvaluator(IOrderRepository orders, IPromotionRepository promotions, IMemberRepository members)
    {
        _orders = orders;
        _promotions = promotions;
        _members = members;
    }

    public async Task<CheckoutPricingEvaluation> EvaluateAsync(
        IReadOnlyCollection<CheckoutItemDto> requestedItems, int? memberId, string? voucherCode,
        int pointsToUse, bool lockVoucherQuota = false)
    {
        if (requestedItems.Count == 0) throw new ArgumentException("Danh sách sản phẩm không được để trống.");
        if (requestedItems.Any(x => x.Quantity <= 0) || requestedItems.GroupBy(x => x.BookId).Any(x => x.Count() > 1))
            throw new ArgumentException("Danh sách sản phẩm hoặc số lượng không hợp lệ.");
        if (pointsToUse < 0) throw new ArgumentException("Số điểm sử dụng không được âm.");
        if (pointsToUse > 0 && !memberId.HasValue)
            throw new ArgumentException("Cần cung cấp thông tin thành viên để sử dụng điểm.");

        var items = requestedItems.OrderBy(x => x.BookId)
            .Select(x => new CheckoutItemDto { BookId = x.BookId, Quantity = x.Quantity }).ToList();
        var books = await _orders.GetBooksByIdsAsync(items.Select(x => x.BookId));
        decimal subTotal = 0m;
        foreach (var item in items)
        {
            if (!books.TryGetValue(item.BookId, out var book))
                throw new KeyNotFoundException($"Không tìm thấy sách ID: {item.BookId}");
            if (!book.IsActive) throw new InvalidOperationException($"Sách '{book.Title}' đã ngừng kinh doanh.");
            if (book.StockQuantity - book.ReservedQuantity < item.Quantity)
                throw new InvalidOperationException($"Sách '{book.Title}' không đủ tồn kho khả dụng.");
            subTotal += book.SellingPrice * item.Quantity;
        }

        var active = (await _promotions.GetAllActiveAsync() ?? Enumerable.Empty<Promotion>()).ToList();
        var cart = items.Select(x => (x.BookId, x.Quantity)).ToList();
        var bestProduct = active.Where(x => x.PromotionType == PromotionType.ProductDiscount)
            .Select(x => (Promotion: x, Benefit: CalculateBenefit(x, subTotal, books, cart)))
            .Where(x => x.Benefit.Amount > 0)
            .OrderByDescending(x => x.Benefit.Amount).ThenBy(x => x.Promotion.PromotionId).FirstOrDefault();
        var bestOrder = active.Where(x => x.PromotionType == PromotionType.OrderDiscount)
            .Select(x => (Promotion: x, Benefit: CalculateBenefit(x, subTotal, books, cart)))
            .Where(x => x.Benefit.Amount > 0)
            .OrderByDescending(x => x.Benefit.Amount).ThenBy(x => x.Promotion.PromotionId).FirstOrDefault();

        decimal productAmount = bestProduct.Promotion == null ? 0m : bestProduct.Benefit.Amount;
        decimal orderAmount = bestOrder.Promotion == null ? 0m : bestOrder.Benefit.Amount;
        decimal automaticAmount = productAmount + orderAmount;
        decimal automaticRate = subTotal == 0 ? 0m : automaticAmount / subTotal;
        bool voucherAllowed = subTotal > 0 && automaticAmount * 10m <= subTotal;
        string? voucherBlockReason = voucherAllowed ? null : "AUTOMATIC_DISCOUNT_ABOVE_10_PERCENT";
        var voucherValidation = new VoucherValidationDto
        {
            Requested = !string.IsNullOrWhiteSpace(voucherCode),
            IsValid = string.IsNullOrWhiteSpace(voucherCode)
        };

        PromotionVoucherDiscount? appliedVoucher = null;
        decimal voucherAmount = 0m;
        if (!string.IsNullOrWhiteSpace(voucherCode))
        {
            string normalized = PromotionService.NormalizeVoucherCode(voucherCode);
            voucherValidation.Code = normalized;
            if (!voucherAllowed)
            {
                voucherValidation.ReasonCode = voucherBlockReason;
                voucherValidation.Message = "Chỉ được sử dụng voucher khi tổng giảm tự động không vượt quá 10%.";
            }
            else
            {
                try
                {
                    appliedVoucher = await ValidateVoucherAsync(normalized, memberId, subTotal, lockVoucherQuota);
                    voucherAmount = appliedVoucher.DiscountAmount;
                    if (voucherAmount <= 0) throw new ArgumentException("Voucher không tạo ra giá trị giảm hợp lệ.");
                    voucherValidation.IsValid = true;
                }
                catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
                {
                    voucherValidation.ReasonCode = "VOUCHER_INVALID";
                    voucherValidation.Message = ex.Message;
                    appliedVoucher = null;
                }
            }
        }

        var applied = new List<AppliedPromotionDto>();
        if (bestProduct.Promotion != null) applied.Add(ToDto(bestProduct.Promotion, bestProduct.Benefit));
        if (bestOrder.Promotion != null) applied.Add(ToDto(bestOrder.Promotion, bestOrder.Benefit));
        if (appliedVoucher?.Promotion != null)
            applied.Add(new AppliedPromotionDto
            {
                PromotionId = appliedVoucher.PromotionId,
                PromotionName = appliedVoucher.Promotion.Name,
                PromotionType = PromotionType.VoucherDiscount,
                DiscountAmount = voucherAmount,
                AppliedMinOrderValue = appliedVoucher.MinOrderValue,
                VoucherCode = appliedVoucher.Code
            });

        decimal discountAmount = automaticAmount + voucherAmount;
        decimal remaining = subTotal - discountAmount;
        Member? member = null;
        if (memberId.HasValue)
            member = await _members.GetByIdAsync(memberId.Value)
                ?? throw new KeyNotFoundException("Không tìm thấy thông tin thành viên.");
        int availablePoints = member?.Points ?? 0;
        int payablePointLimit = Math.Max(0, (int)Math.Ceiling(remaining / 1000m) - 1);
        int maxPoints = Math.Max(0, Math.Min(100, Math.Min(availablePoints, payablePointLimit)));
        var messages = new List<string>();
        if (voucherValidation.Requested && !voucherValidation.IsValid && voucherValidation.Message != null)
            messages.Add(voucherValidation.Message);
        if (pointsToUse > maxPoints)
            messages.Add($"Chỉ được sử dụng tối đa {maxPoints} điểm cho đơn hàng này.");
        decimal pointsAmount = pointsToUse * 1000m;
        decimal total = remaining - pointsAmount;
        if (total <= 0) messages.Add("Tổng tiền thanh toán sau giảm giá phải lớn hơn 0.");

        var lines = items.Select(item =>
        {
            var book = books[item.BookId];
            decimal perUnit = bestProduct.Promotion != null && bestProduct.Benefit.PerBook.TryGetValue(item.BookId, out var value) ? value : 0m;
            return new CheckoutLinePricingDto
            {
                BookId = item.BookId, BookTitle = book.Title, Quantity = item.Quantity,
                UnitPrice = book.SellingPrice, ProductDiscountPerUnit = perUnit,
                ProductDiscountAmount = perUnit * item.Quantity,
                LineTotal = book.SellingPrice * item.Quantity
            };
        }).ToList();

        var quote = new CheckoutPreviewResponseDto
        {
            SubTotal = subTotal,
            AppliedPromotions = applied,
            Lines = lines,
            ProductDiscountAmount = productAmount,
            OrderDiscountAmount = orderAmount,
            AutomaticDiscountAmount = automaticAmount,
            AutomaticDiscountRate = automaticRate,
            VoucherAllowed = voucherAllowed,
            VoucherBlockReason = voucherBlockReason,
            VoucherValidation = voucherValidation,
            VoucherValid = voucherValidation.Requested ? voucherValidation.IsValid : null,
            VoucherDiscountAmount = voucherAmount,
            DiscountAmount = discountAmount,
            RemainingBeforePoints = remaining,
            AvailablePoints = memberId.HasValue ? availablePoints : null,
            MaxPointsAllowed = maxPoints,
            PointsUsed = pointsToUse,
            PointsUsedAmount = pointsAmount,
            TotalAmount = total,
            CheckoutEligible = messages.Count == 0,
            ValidationMessages = messages,
            PromotionId = applied.Count == 1 ? applied[0].PromotionId : null,
            PromotionName = applied.Count == 1 ? applied[0].PromotionName : null,
            PromotionType = applied.Count == 1 ? applied[0].PromotionType : null,
            AppliedTierLevel = bestOrder.Promotion == null ? null : bestOrder.Benefit.TierLevel,
            AppliedMinOrderValue = bestOrder.Promotion == null ? null : bestOrder.Benefit.MinOrderValue,
            NextTierMinOrderValue = GetNextTier(bestOrder.Promotion, subTotal)?.MinOrderValue
        };
        quote.RemainingAmountToNextTier = quote.NextTierMinOrderValue - subTotal;
        quote.QuoteToken = CreateToken(quote, items, memberId, voucherValidation.Code);

        return new CheckoutPricingEvaluation
        {
            Quote = quote,
            Books = books,
            Items = items,
            ProductDiscountsPerUnit = bestProduct.Promotion == null ? new() : bestProduct.Benefit.PerBook,
            AppliedVoucher = appliedVoucher
        };
    }

    private async Task<PromotionVoucherDiscount> ValidateVoucherAsync(string code, int? memberId, decimal subTotal, bool forUpdate)
    {
        if (!Regex.IsMatch(code, "^[A-Z0-9_-]{4,32}$")) throw new ArgumentException("Mã voucher không hợp lệ.");
        var voucher = await _promotions.GetVoucherByCodeAsync(code, forUpdate);
        var promotion = voucher?.Promotion;
        var now = DateTime.UtcNow;
        if (voucher == null || promotion == null || !promotion.IsActive || promotion.PromotionType != PromotionType.VoucherDiscount || promotion.StartDate > now || promotion.EndDate < now)
            throw new ArgumentException("Voucher không tồn tại, chưa có hiệu lực hoặc đã hết hạn.");
        if (voucher.MemberOnly && !memberId.HasValue) throw new ArgumentException("Voucher này chỉ dành cho thành viên.");
        if (subTotal < voucher.MinOrderValue) throw new ArgumentException("Đơn hàng chưa đạt giá trị tối thiểu của voucher.");
        var usage = await _promotions.GetVoucherUsageAsync(promotion.PromotionId);
        if (voucher.UsageLimit.HasValue && usage.Reserved + usage.Redeemed >= voucher.UsageLimit.Value)
            throw new InvalidOperationException("Voucher đã hết lượt sử dụng.");
        if (voucher.PerMemberLimit.HasValue)
        {
            if (!memberId.HasValue) throw new ArgumentException("Voucher yêu cầu thành viên.");
            var memberUsage = await _promotions.GetVoucherUsageAsync(promotion.PromotionId, memberId.Value);
            if (memberUsage.Reserved + memberUsage.Redeemed >= voucher.PerMemberLimit.Value)
                throw new InvalidOperationException("Thành viên đã đạt giới hạn sử dụng voucher.");
        }
        return voucher;
    }

    private sealed record Benefit(decimal Amount, Dictionary<int, decimal> PerBook, int? TierLevel = null, decimal? MinOrderValue = null);

    private static Benefit CalculateBenefit(Promotion promotion, decimal subTotal, Dictionary<int, Book> books, IEnumerable<(int BookId, int Quantity)> items)
    {
        var perBook = new Dictionary<int, decimal>();
        var now = DateTime.UtcNow;
        if (!promotion.IsActive || promotion.StartDate > now || promotion.EndDate < now) return new(0m, perBook);
        if (promotion.PromotionType == PromotionType.ProductDiscount)
        {
            decimal amount = 0m;
            var configured = promotion.ProductDiscounts.ToDictionary(x => x.BookId, x => x.DiscountAmount);
            foreach (var (bookId, quantity) in items)
                if (books.TryGetValue(bookId, out var book) && configured.TryGetValue(bookId, out var discount))
                {
                    var valid = Math.Min(discount, book.SellingPrice);
                    if (valid > 0) { perBook[bookId] = valid; amount += valid * quantity; }
                }
            return new(amount, perBook);
        }
        if (promotion.PromotionType == PromotionType.OrderDiscount)
        {
            var tier = promotion.OrderDiscountTiers.Where(x => subTotal >= x.MinOrderValue)
                .OrderByDescending(x => x.TierLevel).FirstOrDefault();
            if (tier != null) return new(Math.Min(tier.DiscountAmount, subTotal), perBook, tier.TierLevel, tier.MinOrderValue);
            if (promotion.OrderDiscount != null && subTotal >= promotion.OrderDiscount.MinOrderValue)
                return new(Math.Min(promotion.OrderDiscount.DiscountAmount, subTotal), perBook, null, promotion.OrderDiscount.MinOrderValue);
        }
        return new(0m, perBook);
    }

    private static AppliedPromotionDto ToDto(Promotion promotion, Benefit benefit) => new()
    {
        PromotionId = promotion.PromotionId, PromotionName = promotion.Name, PromotionType = promotion.PromotionType,
        DiscountAmount = benefit.Amount, AppliedTierLevel = benefit.TierLevel, AppliedMinOrderValue = benefit.MinOrderValue
    };

    private static PromotionOrderDiscountTier? GetNextTier(Promotion? promotion, decimal subTotal) =>
        promotion?.OrderDiscountTiers.Where(x => x.MinOrderValue > subTotal).OrderBy(x => x.MinOrderValue).FirstOrDefault();

    private static string CreateToken(CheckoutPreviewResponseDto q, IEnumerable<CheckoutItemDto> items, int? memberId, string? voucher)
    {
        string Canon(decimal value) => value.ToString("0.####", CultureInfo.InvariantCulture);
        var payload = string.Join("|", new[]
        {
            string.Join(",", items.Select(x => $"{x.BookId}:{x.Quantity}")), memberId?.ToString() ?? "-", voucher ?? "-",
            Canon(q.SubTotal), Canon(q.ProductDiscountAmount), Canon(q.OrderDiscountAmount), Canon(q.VoucherDiscountAmount),
            q.PointsUsed.ToString(CultureInfo.InvariantCulture), Canon(q.TotalAmount),
            string.Join(",", q.AppliedPromotions.OrderBy(x => x.PromotionType).Select(x => $"{x.PromotionId}:{Canon(x.DiscountAmount)}"))
        });
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload)));
    }
}
