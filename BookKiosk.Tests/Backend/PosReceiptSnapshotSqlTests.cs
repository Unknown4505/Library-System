using BookKiosk.Application.DTOs.Order;
using BookKiosk.Application.Services;
using BookKiosk.CMS.Services;
using BookKiosk.Domain.Entities;
using BookKiosk.Domain.Enums;
using BookKiosk.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace BookKiosk.Tests.Backend;

public sealed class PosReceiptSnapshotSqlTests(DisposableSqlQa db) : IClassFixture<DisposableSqlQa>
{
    [SqlQaFact]
    public async Task Paid_receipt_snapshot_matches_sql_on_initial_retry_http_detail_and_cms_reprint()
    {
        var book = await db.AddBookAsync();
        int memberId;
        int tierId;
        int productId;
        int voucherId;
        var voucherCode = "SNAP" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        await using (var setup = db.Context())
        {
            var member = new Member { PhoneNumber = "09" + Random.Shared.Next(10000000, 99999999),
                FullName = "QA snapshot member", Points = 1 };
            var start = DateTime.UtcNow.AddDays(-1);
            var end = DateTime.UtcNow.AddDays(1);
            var tier = new Promotion { Name = "QA order tier", PromotionType = PromotionType.OrderDiscount,
                StartDate = start, EndDate = end, IsActive = true,
                OrderDiscountTiers = [new PromotionOrderDiscountTier { TierLevel = 2, MinOrderValue = 20000, DiscountAmount = 2000 }] };
            var product = new Promotion { Name = "QA product discount", PromotionType = PromotionType.ProductDiscount,
                StartDate = start, EndDate = end, IsActive = true,
                ProductDiscounts = [new PromotionProductDiscount { BookId = book.BookId, DiscountAmount = 1000 }] };
            var voucher = new Promotion { Name = "QA voucher discount", PromotionType = PromotionType.VoucherDiscount,
                StartDate = start, EndDate = end, IsActive = true,
                VoucherDiscount = new PromotionVoucherDiscount { Code = voucherCode,
                    MinOrderValue = 10000, DiscountAmount = 2000 } };
            setup.Members.Add(member);
            setup.Promotions.AddRange(tier, product, voucher);
            await setup.SaveChangesAsync();
            memberId = member.MemberId;
            tierId = tier.PromotionId;
            productId = product.PromotionId;
            voucherId = voucher.PromotionId;
        }

        using var host = new BooksApiTestHost(db.ConnectionString);
        using var client = host.Client("Admin");
        var cms = new CmsOrderApi(client, new ConfigurationBuilder().AddInMemoryCollection().Build(),
            NullLogger<CmsOrderApi>.Instance);
        var cases = new[]
        {
            new SnapshotCase(null, null, null, 0, null, null, null, 0m),
            new SnapshotCase(tierId, null, null, 0, PromotionType.OrderDiscount, 2, 20000m, 0m),
            new SnapshotCase(productId, null, null, 0, PromotionType.ProductDiscount, null, null, 1000m),
            new SnapshotCase(null, voucherCode, memberId, 1, PromotionType.VoucherDiscount, null, 10000m, 0m)
        };

        for (var index = 0; index < cases.Length; index++)
        {
            var scenario = cases[index];
            int orderId;
            CounterCheckoutResponseDto checkout;
            PosReceiptDto initial;
            PosReceiptDto retry;
            OrderDetailDto detail;
            await using (var context = db.Context())
            {
                using var work = new UnitOfWork(context);
                var service = new OrderService(work, new OrderRepository(context), new PromotionRepository(context),
                    new MemberRepository(context), new PaymentRepository(context));
                checkout = await service.CheckoutCounterAsync(new CounterCheckoutRequestDto
                {
                    PromotionId = scenario.PromotionId,
                    VoucherCode = scenario.VoucherCode,
                    MemberId = scenario.MemberId,
                    PointsToUse = scenario.PointsToUse,
                    PaymentMethod = "Cash",
                    Items = [new CounterCheckoutItemDto { BookId = book.BookId, Quantity = 2 }]
                }, 0);
                orderId = checkout.OrderId;
                initial = await service.ConfirmCounterPaymentAsync(orderId, 0);
                retry = await service.ConfirmCounterPaymentAsync(orderId, 0);
                detail = await service.GetOrderDetailAsync(orderId);
            }

            var httpDetail = await cms.GetOrderByIdAsync(orderId);
            Assert.True(httpDetail.Success, httpDetail.Message);
            var reprint = await cms.GetOrderReceiptAsync(orderId);
            Assert.True(reprint.Success, reprint.Message);

            await using var verify = db.Context();
            var persisted = await verify.Orders.AsNoTracking().Include(o => o.OrderDetails)
                .SingleAsync(o => o.OrderId == orderId);
            var savedLine = Assert.Single(persisted.OrderDetails);
            var lineDiscount = savedLine.DiscountPerUnitAtTime * savedLine.Quantity;

            Assert.Equal(scenario.PromotionId ?? (scenario.VoucherCode is null ? null : voucherId), persisted.PromotionId);
            Assert.Equal(scenario.PromotionType, persisted.PromotionTypeAtTime);
            Assert.Equal(scenario.TierLevel, persisted.PromotionTierLevelAtTime);
            Assert.Equal(scenario.MinOrderValue, persisted.PromotionMinOrderValueAtTime);
            Assert.Equal(scenario.VoucherCode, persisted.VoucherCodeAtTime);
            Assert.Equal(scenario.DiscountPerUnit, savedLine.DiscountPerUnitAtTime);
            Assert.Equal(2, savedLine.Quantity);
            Assert.Equal(20000m, savedLine.LineTotal);

            Assert.Equal(persisted.PromotionId, checkout.PromotionId);
            Assert.Equal(persisted.PromotionId, initial.PromotionId);
            Assert.Equal(persisted.PromotionId, retry.PromotionId);
            Assert.Equal(persisted.PromotionId, detail.PromotionId);
            Assert.Equal(persisted.PromotionId, httpDetail.Data!.PromotionId);
            Assert.Equal(persisted.PromotionId, reprint.Data!.PromotionId);
            Assert.Equal(persisted.PromotionNameAtTime, initial.PromotionName);
            Assert.Equal(initial.PromotionName, retry.PromotionName);
            Assert.Equal(initial.PromotionName, detail.PromotionName);
            Assert.Equal(initial.PromotionName, reprint.Data.PromotionName);
            Assert.Equal(persisted.PromotionTypeAtTime, initial.PromotionType);
            Assert.Equal(initial.PromotionType, retry.PromotionType);
            Assert.Equal(initial.PromotionType, detail.PromotionType);
            Assert.Equal(initial.AppliedTierLevel, detail.AppliedTierLevel);
            Assert.Equal(initial.AppliedTierLevel, reprint.Data.AppliedTierLevel);
            Assert.Equal(persisted.PromotionTierLevelAtTime, initial.AppliedTierLevel);
            Assert.Equal(persisted.PromotionMinOrderValueAtTime, initial.AppliedMinOrderValue);
            Assert.Equal(initial.AppliedMinOrderValue, detail.AppliedMinOrderValue);
            Assert.Equal(initial.AppliedMinOrderValue, reprint.Data.AppliedMinOrderValue);
            Assert.Equal(persisted.VoucherCodeAtTime, initial.VoucherCodeAtTime);
            Assert.Equal(initial.VoucherCodeAtTime, detail.VoucherCodeAtTime);
            Assert.Equal(initial.VoucherCodeAtTime, reprint.Data.VoucherCodeAtTime);

            var initialLine = Assert.Single(initial.Items);
            var detailLine = Assert.Single(detail.Items);
            var httpLine = Assert.Single(httpDetail.Data.Items);
            var reprintLine = Assert.Single(reprint.Data.Items);
            Assert.Equal(savedLine.DiscountPerUnitAtTime, initialLine.DiscountPerUnit);
            Assert.Equal(initialLine.DiscountPerUnit, detailLine.DiscountPerUnit);
            Assert.Equal(initialLine.DiscountPerUnit, httpLine.DiscountPerUnit);
            Assert.Equal(initialLine.DiscountPerUnit, reprintLine.DiscountPerUnit);
            Assert.Equal(lineDiscount, initialLine.LineDiscountAmount);
            Assert.Equal(lineDiscount, detailLine.LineDiscountAmount);
            Assert.Equal(lineDiscount, httpLine.LineDiscountAmount);
            Assert.Equal(lineDiscount, reprintLine.LineDiscountAmount);
            Assert.Equal(savedLine.LineTotal - lineDiscount, initialLine.NetLineTotal);
            Assert.Equal(initialLine.NetLineTotal, detailLine.NetLineTotal);
            Assert.Equal(initialLine.NetLineTotal, httpLine.NetLineTotal);
            Assert.Equal(initialLine.NetLineTotal, reprintLine.NetLineTotal);

            Assert.Equal(persisted.PointsUsed, initial.PointsUsed);
            Assert.Equal(initial.PointsUsed, detail.PointsUsed);
            Assert.Equal(initial.PointsUsed, reprint.Data.PointsUsed);
            Assert.Equal(initial.PointsUsedAmount, detail.PointsUsedAmount);
            Assert.Equal(initial.PointsUsedAmount, reprint.Data.PointsUsedAmount);
            Assert.Equal(initial.PointsEarned, retry.PointsEarned);
            Assert.Equal(initial.PointsEarned, detail.PointsEarned);
            Assert.Equal(initial.PointsEarned, reprint.Data.PointsEarned);
            Assert.Equal(persisted.CompletedAt, initial.CompletedAt);
            Assert.Equal(initial.CompletedAt, retry.CompletedAt);
            Assert.Equal(initial.CompletedAt, detail.CompletedAt);
            Assert.Equal(initial.CompletedAt, reprint.Data.CompletedAt);
            Assert.Equal(1, await verify.PaymentTransactions.CountAsync(p => p.OrderId == orderId));
            Assert.Equal(scenario.MemberId.HasValue ? 1 : 0,
                await verify.PointTransactions.CountAsync(p => p.OrderId == orderId && p.Type == PointTransactionType.Earned));
            Assert.Equal(scenario.PointsToUse,
                await verify.PointTransactions.CountAsync(p => p.OrderId == orderId && p.Type == PointTransactionType.Redeemed));
            Assert.Equal(scenario.VoucherCode is null ? 0 : 1,
                await verify.VoucherRedemptions.CountAsync(v => v.OrderId == orderId && v.Status == VoucherRedemptionStatus.Redeemed));
            Assert.Equal(10 - (index + 1) * 2,
                await verify.Books.Where(b => b.BookId == book.BookId).Select(b => b.StockQuantity).SingleAsync());
            Assert.Equal(0,
                await verify.Books.Where(b => b.BookId == book.BookId).Select(b => b.ReservedQuantity).SingleAsync());
        }

        await using var final = db.Context();
        Assert.Equal(1, await final.Members.Where(m => m.MemberId == memberId).Select(m => m.Points).SingleAsync());
    }

    private sealed record SnapshotCase(int? PromotionId, string? VoucherCode, int? MemberId, int PointsToUse,
        PromotionType? PromotionType, int? TierLevel, decimal? MinOrderValue, decimal DiscountPerUnit);
}
