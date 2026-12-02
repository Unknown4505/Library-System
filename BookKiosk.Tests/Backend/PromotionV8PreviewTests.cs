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
