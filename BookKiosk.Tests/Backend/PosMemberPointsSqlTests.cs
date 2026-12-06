using BookKiosk.Application.DTOs.Order;
using BookKiosk.Application.Services;
using BookKiosk.Domain.Entities;
using BookKiosk.Domain.Enums;
using BookKiosk.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace BookKiosk.Tests.Backend;

public sealed class PosMemberPointsSqlTests(DisposableSqlQa db) : IClassFixture<DisposableSqlQa>
{
    [SqlQaFact]
    public async Task Zero_point_member_stays_attached_earns_points_and_can_redeem_them()
    {
        var book = await db.AddBookAsync();
        int memberId;
        await using (var setup = db.Context())
        {
            var member = new Member
            {
                PhoneNumber = "09" + Random.Shared.Next(10000000, 99999999),
                FullName = "QA zero point member",
                Points = 0
            };
            setup.Members.Add(member);
            await setup.SaveChangesAsync();
            memberId = member.MemberId;
        }

        int qrOrderId;
        await using (var context = db.Context())
        {
            using var work = new UnitOfWork(context);
            var orders = new OrderRepository(context);
            var members = new MemberRepository(context);
            var promotions = new PromotionRepository(context);
            var payments = new PaymentRepository(context);
            var service = new OrderService(work, orders, promotions, members, payments);
            var pending = await service.CheckoutCounterAsync(new CounterCheckoutRequestDto
            {
                MemberId = memberId,
                PaymentMethod = "QR",
                Items = [new CounterCheckoutItemDto { BookId = book.BookId, Quantity = 1 }]
            }, 0);
            qrOrderId = pending.OrderId;
            Assert.Equal(0, pending.PointsUsed);
            var paid = await new PaymentService(work, payments, orders, members, promotions)
                .SimulateDevSuccessAsync(pending.OrderCode);
            Assert.True(paid.Success);
            var detail = await service.GetOrderDetailAsync(qrOrderId);
            Assert.Equal(memberId, detail.MemberId);
            Assert.Equal(1, detail.PointsEarned);
        }

        await using (var verify = db.Context())
        {
            Assert.Equal(1, await verify.Members.Where(m => m.MemberId == memberId).Select(m => m.Points).SingleAsync());
            Assert.Equal(1, await verify.PointTransactions.CountAsync(p => p.OrderId == qrOrderId &&
                p.Type == PointTransactionType.Earned && p.Points == 1));
        }

        int cashOrderId;
        await using (var context = db.Context())
        {
            using var work = new UnitOfWork(context);
            var orders = new OrderRepository(context);
            var members = new MemberRepository(context);
            var promotions = new PromotionRepository(context);
            var payments = new PaymentRepository(context);
            var service = new OrderService(work, orders, promotions, members, payments);
            var pending = await service.CheckoutCounterAsync(new CounterCheckoutRequestDto
            {
                MemberId = memberId,
                PointsToUse = 1,
                PaymentMethod = "Cash",
                Items = [new CounterCheckoutItemDto { BookId = book.BookId, Quantity = 1 }]
            }, 0);
            cashOrderId = pending.OrderId;
            Assert.Equal(1, pending.PointsUsed);
            Assert.Equal(1000m, pending.PointsUsedAmount);
            var receipt = await service.ConfirmCounterPaymentAsync(cashOrderId, 0);
            Assert.Equal("Thành viên", receipt.MemberDisplayName);
            Assert.Equal(1, receipt.PointsUsed);
            Assert.Equal(1000m, receipt.PointsUsedAmount);
        }

        await using (var verify = db.Context())
        {
            Assert.Equal(0, await verify.Members.Where(m => m.MemberId == memberId).Select(m => m.Points).SingleAsync());
            Assert.Equal(1, await verify.PointTransactions.CountAsync(p => p.OrderId == cashOrderId &&
                p.Type == PointTransactionType.Redeemed && p.Points == 1));
        }
    }
}
