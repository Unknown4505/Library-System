using BookKiosk.Application.DTOs.Order;
using BookKiosk.Application.Interfaces.Repositories;
using BookKiosk.Application.Services;
using BookKiosk.Domain.Entities;
using BookKiosk.Domain.Enums;
using Moq;

namespace BookKiosk.Tests.Backend;

public class PromotionV8PreviewTests
{
    [Fact]
    public async Task Voucher_preview_uses_read_only_lookup_and_does_not_start_checkout_transaction()
    {
        var promotion = new Promotion { PromotionId = 7, Name = "Voucher", PromotionType = PromotionType.VoucherDiscount,
            IsActive = true, StartDate = DateTime.UtcNow.AddDays(-1), EndDate = DateTime.UtcNow.AddDays(1) };
        var voucher = new PromotionVoucherDiscount { PromotionId = 7, Code = "WELCOME30", MinOrderValue = 100000,
            DiscountAmount = 30000, Promotion = promotion };
        var orders = Books(150000);
        var promotions = new Mock<IPromotionRepository>();
        promotions.Setup(x => x.GetVoucherByCodeAsync("WELCOME30", false)).ReturnsAsync(voucher);
        promotions.Setup(x => x.GetVoucherUsageAsync(7, null)).ReturnsAsync((0, 0));
        var work = new Mock<IUnitOfWork>(MockBehavior.Strict);
        var service = Service(work, orders, promotions);

        var result = await service.PreviewCounterAsync(new CheckoutPreviewRequestDto
        {
            VoucherCode = " welcome30 ", Items = [new CheckoutItemDto { BookId = 1, Quantity = 1 }]
        });

        Assert.Equal(PromotionType.VoucherDiscount, result.PromotionType);
        Assert.Equal(30000, result.DiscountAmount);
        Assert.Equal(120000, result.TotalAmount);
        Assert.True(result.VoucherValid);
        work.VerifyNoOtherCalls();
        orders.Verify(x => x.TryIncreaseReservedQuantityAsync(It.IsAny<int>(), It.IsAny<int>()), Times.Never);
        orders.Verify(x => x.AddOrderAsync(It.IsAny<Order>()), Times.Never);
    }

    [Fact]
    public async Task Kiosk_preview_applies_highest_eligible_tier_and_returns_next_tier_gap()
    {
        var promotion = new Promotion { PromotionId = 8, Name = "Ba mức", PromotionType = PromotionType.OrderDiscount,
            IsActive = true, StartDate = DateTime.UtcNow.AddDays(-1), EndDate = DateTime.UtcNow.AddDays(1),
            OrderDiscountTiers =
            [
                new() { TierLevel = 1, MinOrderValue = 100000, DiscountAmount = 10000 },
                new() { TierLevel = 2, MinOrderValue = 300000, DiscountAmount = 30000 },
                new() { TierLevel = 3, MinOrderValue = 500000, DiscountAmount = 60000 }
            ] };
        var orders = Books(350000);
        var promotions = new Mock<IPromotionRepository>();
        promotions.Setup(x => x.GetAllActiveAsync()).ReturnsAsync([promotion]);
        var work = new Mock<IUnitOfWork>(MockBehavior.Strict);
        var service = Service(work, orders, promotions);

        var result = await service.PreviewKioskAsync(new CheckoutPreviewRequestDto
        {
            Items = [new CheckoutItemDto { BookId = 1, Quantity = 1 }]
        });

        Assert.Equal(2, result.AppliedTierLevel);
        Assert.Equal(30000, result.DiscountAmount);
        Assert.Equal(500000, result.NextTierMinOrderValue);
        Assert.Equal(150000, result.RemainingAmountToNextTier);
        work.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task V9_stacks_best_product_order_and_voucher_at_exact_ten_percent()
    {
        var now = DateTime.UtcNow;
        var product = new Promotion { PromotionId = 2, Name = "Sách", PromotionType = PromotionType.ProductDiscount,
            IsActive = true, StartDate = now.AddDays(-1), EndDate = now.AddDays(1),
            ProductDiscounts = [new() { BookId = 1, DiscountAmount = 40000 }] };
        var order = new Promotion { PromotionId = 3, Name = "Đơn", PromotionType = PromotionType.OrderDiscount,
            IsActive = true, StartDate = now.AddDays(-1), EndDate = now.AddDays(1),
            OrderDiscountTiers = [new() { TierLevel = 2, MinOrderValue = 500000, DiscountAmount = 60000 }] };
        var voucherPromotion = new Promotion { PromotionId = 4, Name = "Voucher", PromotionType = PromotionType.VoucherDiscount,
            IsActive = true, StartDate = now.AddDays(-1), EndDate = now.AddDays(1) };
        var voucher = new PromotionVoucherDiscount { PromotionId = 4, Code = "SAVE50", MinOrderValue = 0,
            DiscountAmount = 50000, Promotion = voucherPromotion };
        var orders = Books(1000000);
        var promotions = new Mock<IPromotionRepository>();
        promotions.Setup(x => x.GetAllActiveAsync()).ReturnsAsync([product, order, voucherPromotion]);
        promotions.Setup(x => x.GetVoucherByCodeAsync("SAVE50", false)).ReturnsAsync(voucher);
        promotions.Setup(x => x.GetVoucherUsageAsync(4, null)).ReturnsAsync((0, 0));
        var evaluator = new CheckoutPricingEvaluator(orders.Object, promotions.Object, Mock.Of<IMemberRepository>());

        var result = await evaluator.EvaluateAsync([new CheckoutItemDto { BookId = 1, Quantity = 1 }], null, "save50", 0);

        Assert.True(result.Quote.VoucherAllowed);
        Assert.True(result.Quote.VoucherValidation.IsValid);
        Assert.Equal(3, result.Quote.AppliedPromotions.Count);
        Assert.Equal(150000, result.Quote.DiscountAmount);
        Assert.Equal(850000, result.Quote.TotalAmount);
    }

    [Fact]
    public async Task V9_blocks_voucher_above_ten_percent_but_retains_automatic_promotions()
    {
        var now = DateTime.UtcNow;
        var product = new Promotion { PromotionId = 2, Name = "Sách", PromotionType = PromotionType.ProductDiscount,
            IsActive = true, StartDate = now.AddDays(-1), EndDate = now.AddDays(1),
            ProductDiscounts = [new() { BookId = 1, DiscountAmount = 40001 }] };
        var order = new Promotion { PromotionId = 3, Name = "Đơn", PromotionType = PromotionType.OrderDiscount,
            IsActive = true, StartDate = now.AddDays(-1), EndDate = now.AddDays(1),
            OrderDiscountTiers = [new() { TierLevel = 2, MinOrderValue = 500000, DiscountAmount = 60000 }] };
        var promotions = new Mock<IPromotionRepository>();
        promotions.Setup(x => x.GetAllActiveAsync()).ReturnsAsync([product, order]);
        var evaluator = new CheckoutPricingEvaluator(Books(1000000).Object, promotions.Object, Mock.Of<IMemberRepository>());

        var result = await evaluator.EvaluateAsync([new CheckoutItemDto { BookId = 1, Quantity = 1 }], null, "SAVE50", 0);

        Assert.False(result.Quote.VoucherAllowed);
        Assert.False(result.Quote.VoucherValidation.IsValid);
        Assert.Equal(2, result.Quote.AppliedPromotions.Count);
        Assert.Equal(100001, result.Quote.DiscountAmount);
        Assert.False(result.Quote.CheckoutEligible);
    }

    [Fact]
    public async Task V9_point_limit_keeps_payable_positive_and_never_reduces_requested_points()
    {
        var promotions = new Mock<IPromotionRepository>();
        promotions.Setup(x => x.GetAllActiveAsync()).ReturnsAsync([]);
        var members = new Mock<IMemberRepository>();
        members.Setup(x => x.GetByIdAsync(9)).ReturnsAsync(new Member { MemberId = 9, Points = 100 });
        var evaluator = new CheckoutPricingEvaluator(Books(100000).Object, promotions.Object, members.Object);

        var valid = await evaluator.EvaluateAsync([new CheckoutItemDto { BookId = 1, Quantity = 1 }], 9, null, 99);
        var invalid = await evaluator.EvaluateAsync([new CheckoutItemDto { BookId = 1, Quantity = 1 }], 9, null, 100);

        Assert.Equal(99, valid.Quote.MaxPointsAllowed);
        Assert.True(valid.Quote.CheckoutEligible);
        Assert.Equal(1000, valid.Quote.TotalAmount);
        Assert.Equal(100, invalid.Quote.PointsUsed);
        Assert.False(invalid.Quote.CheckoutEligible);
        Assert.Equal(0, invalid.Quote.TotalAmount);
    }

    [Fact]
    public async Task V9_kiosk_and_counter_preview_return_the_same_quote()
    {
        var promotion = new Promotion { PromotionId = 8, Name = "Đơn", PromotionType = PromotionType.OrderDiscount,
            IsActive = true, StartDate = DateTime.UtcNow.AddDays(-1), EndDate = DateTime.UtcNow.AddDays(1),
            OrderDiscountTiers = [new() { TierLevel = 1, MinOrderValue = 100000, DiscountAmount = 10000 }] };
        var orders = Books(150000);
        var promotions = new Mock<IPromotionRepository>();
        promotions.Setup(x => x.GetAllActiveAsync()).ReturnsAsync([promotion]);
        var service = Service(new Mock<IUnitOfWork>(MockBehavior.Strict), orders, promotions);
        var request = new CheckoutPreviewRequestDto { Items = [new CheckoutItemDto { BookId = 1, Quantity = 1 }] };

        var kiosk = await service.PreviewKioskAsync(request);
        var counter = await service.PreviewCounterAsync(request);

        Assert.Equal(kiosk.QuoteToken, counter.QuoteToken);
        Assert.Equal(kiosk.TotalAmount, counter.TotalAmount);
        Assert.Equal(kiosk.AppliedPromotions.Select(x => x.PromotionId), counter.AppliedPromotions.Select(x => x.PromotionId));
    }

    private static Mock<IOrderRepository> Books(decimal price)
    {
        var mock = new Mock<IOrderRepository>();
        mock.Setup(x => x.GetBooksByIdsAsync(It.IsAny<IEnumerable<int>>())).ReturnsAsync(new Dictionary<int, Book>
        {
            [1] = new() { BookId = 1, Title = "Test", SellingPrice = price, StockQuantity = 10, IsActive = true }
        });
        return mock;
    }

    private static OrderService Service(Mock<IUnitOfWork> work, Mock<IOrderRepository> orders, Mock<IPromotionRepository> promotions) =>
        new(work.Object, orders.Object, promotions.Object, Mock.Of<IMemberRepository>(), Mock.Of<IPaymentRepository>());
}
