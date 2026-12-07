using BookKiosk.Application.DTOs.Order;
using BookKiosk.Application.Interfaces.Repositories;
using BookKiosk.Application.Services;
using BookKiosk.Domain.Entities;
using BookKiosk.Domain.Enums;
using BookKiosk.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Moq;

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
            var receipt = await service.ConfirmCounterPaymentAsync(qrOrderId, 0);
            Assert.Equal(1, receipt.PointsEarned);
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
            Assert.Null(receipt.PointsEarned);
            var retry = await service.ConfirmCounterPaymentAsync(cashOrderId, 0);
            Assert.Null(retry.PointsEarned);
        }

        await using (var verify = db.Context())
        {
            Assert.Equal(0, await verify.Members.Where(m => m.MemberId == memberId).Select(m => m.Points).SingleAsync());
            Assert.Equal(1, await verify.PointTransactions.CountAsync(p => p.OrderId == cashOrderId &&
                p.Type == PointTransactionType.Redeemed && p.Points == 1));
        }
    }

    [SqlQaFact]
    public async Task Cash_receipt_retries_and_reprint_keep_persisted_earned_points_without_repaying()
    {
        var book = await db.AddBookAsync();
        int memberId;
        await using (var setup = db.Context())
        {
            var member = new Member
            {
                PhoneNumber = "09" + Random.Shared.Next(10000000, 99999999),
                FullName = "QA cash receipt member",
                Points = 0
            };
            setup.Members.Add(member);
            await setup.SaveChangesAsync();
            memberId = member.MemberId;
        }

        int orderId;
        DateTime completedAt;
        await using (var context = db.Context())
        {
            using var work = new UnitOfWork(context);
            var orders = new OrderRepository(context);
            var members = new MemberRepository(context);
            var service = new OrderService(work, orders, new PromotionRepository(context), members,
                new PaymentRepository(context));
            var pending = await service.CheckoutCounterAsync(new CounterCheckoutRequestDto
            {
                MemberId = memberId,
                PaymentMethod = "Cash",
                Items = [new CounterCheckoutItemDto { BookId = book.BookId, Quantity = 1 }]
            }, 0);
            orderId = pending.OrderId;

            var initial = await service.ConfirmCounterPaymentAsync(orderId, 0);
            Assert.Equal("Thành viên", initial.MemberDisplayName);
            Assert.Equal(1, initial.PointsEarned);
            completedAt = initial.CompletedAt;

            var retry = await service.ConfirmCounterPaymentAsync(orderId, 0);
            Assert.Equal(initial.PointsEarned, retry.PointsEarned);
            Assert.Equal(completedAt, retry.CompletedAt);

            var reprint = await service.GetOrderDetailAsync(orderId);
            Assert.Equal(memberId, reprint.MemberId);
            Assert.Equal(1, reprint.PointsEarned);
            Assert.Equal(completedAt, reprint.CompletedAt);
        }

        await using (var context = db.Context())
        {
            using var work = new UnitOfWork(context);
            var service = new OrderService(work, new OrderRepository(context), new PromotionRepository(context),
                new MemberRepository(context), new PaymentRepository(context));
            var retry = await service.ConfirmCounterPaymentAsync(orderId, 0);
            Assert.Equal(1, retry.PointsEarned);
            Assert.Equal(completedAt, retry.CompletedAt);
        }

        await using (var verify = db.Context())
        {
            Assert.Equal(1, await verify.Members.Where(m => m.MemberId == memberId).Select(m => m.Points).SingleAsync());
            Assert.Equal(1, await verify.PointTransactions.CountAsync(p => p.OrderId == orderId &&
                p.Type == PointTransactionType.Earned && p.Points == 1));
            Assert.Equal(1, await verify.PaymentTransactions.CountAsync(p => p.OrderId == orderId));
            var paid = await verify.Orders.SingleAsync(o => o.OrderId == orderId);
            Assert.Equal(OrderStatus.Paid, paid.OrderStatus);
            Assert.Equal(completedAt, paid.CompletedAt);
            var stock = await verify.Books.SingleAsync(b => b.BookId == book.BookId);
            Assert.Equal(9, stock.StockQuantity);
            Assert.Equal(0, stock.ReservedQuantity);
        }
    }

    [SqlQaFact]
    public async Task Guest_cash_receipt_stays_without_member_points_on_retry()
    {
        var book = await db.AddBookAsync();
        int orderId;
        await using (var context = db.Context())
        {
            using var work = new UnitOfWork(context);
            var service = new OrderService(work, new OrderRepository(context), new PromotionRepository(context),
                new MemberRepository(context), new PaymentRepository(context));
            var pending = await service.CheckoutCounterAsync(new CounterCheckoutRequestDto
            {
                PaymentMethod = "Cash",
                Items = [new CounterCheckoutItemDto { BookId = book.BookId, Quantity = 1 }]
            }, 0);
            orderId = pending.OrderId;
            var initial = await service.ConfirmCounterPaymentAsync(orderId, 0);
            var retry = await service.ConfirmCounterPaymentAsync(orderId, 0);
            var reprint = await service.GetOrderDetailAsync(orderId);
            Assert.Equal("Khách vãng lai", initial.MemberDisplayName);
            Assert.Equal(initial.MemberDisplayName, retry.MemberDisplayName);
            Assert.Null(initial.PointsEarned);
            Assert.Null(retry.PointsEarned);
            Assert.Null(reprint.MemberId);
            Assert.Null(reprint.PointsEarned);
            Assert.Equal(initial.CompletedAt, retry.CompletedAt);
            Assert.Equal(initial.CompletedAt, reprint.CompletedAt);
        }

        await using var verify = db.Context();
        Assert.Equal(0, await verify.PointTransactions.CountAsync(p => p.OrderId == orderId));
        Assert.Equal(1, await verify.PaymentTransactions.CountAsync(p => p.OrderId == orderId));
        var stock = await verify.Books.SingleAsync(b => b.BookId == book.BookId);
        Assert.Equal(9, stock.StockQuantity);
        Assert.Equal(0, stock.ReservedQuantity);
    }

    [Fact]
    public async Task Concurrent_paid_winner_receipt_uses_persisted_order_after_rollback()
    {
        const int orderId = 42;
        var completedAt = DateTime.UtcNow.AddMinutes(-1);
        var pending = new Order
        {
            OrderId = orderId, OrderCode = "ORD-RACE", SaleChannel = SaleChannel.Counter,
            PaymentMethod = PaymentMethod.Cash, OrderStatus = OrderStatus.Pending,
            TotalAmount = 20000, MemberId = 7,
            OrderDetails = [new OrderDetail { BookId = 1, BookTitleAtTime = "Pending snapshot", Quantity = 1 }]
        };
        var paid = new Order
        {
            OrderId = orderId, OrderCode = pending.OrderCode, SaleChannel = SaleChannel.Counter,
            PaymentMethod = PaymentMethod.Cash, OrderStatus = OrderStatus.Paid,
            TotalAmount = 20000, MemberId = 7, CompletedAt = completedAt,
            OrderDetails = [new OrderDetail { BookId = 1, BookTitleAtTime = "Paid snapshot", Quantity = 1 }]
        };

        var rolledBack = false;
        var work = new Mock<IUnitOfWork>(MockBehavior.Strict);
        work.Setup(w => w.BeginTransactionAsync()).Returns(Task.CompletedTask);
        work.Setup(w => w.RollbackAsync()).Callback(() => rolledBack = true).Returns(Task.CompletedTask);
        var orders = new Mock<IOrderRepository>(MockBehavior.Strict);
        orders.Setup(o => o.GetOrderDetailWithRelationsAsync(orderId))
            .ReturnsAsync(() => rolledBack ? paid : pending);
        orders.Setup(o => o.TryPayOrderAsync(orderId, 20000, It.IsAny<DateTime>())).ReturnsAsync(false);
        var members = new Mock<IMemberRepository>(MockBehavior.Strict);
        members.Setup(m => m.GetEarnedPointsForOrderAsync(orderId)).ReturnsAsync(2);
        var payments = new Mock<IPaymentRepository>(MockBehavior.Strict);
        var service = new OrderService(work.Object, orders.Object, Mock.Of<IPromotionRepository>(),
            members.Object, payments.Object);

        var receipt = await service.ConfirmCounterPaymentAsync(orderId, 0);

        Assert.True(rolledBack);
        Assert.Equal(2, receipt.PointsEarned);
        Assert.Equal(completedAt, receipt.CompletedAt);
        Assert.Equal("Paid snapshot", Assert.Single(receipt.Items).Title);
        work.Verify(w => w.BeginTransactionAsync(), Times.Once);
        work.Verify(w => w.RollbackAsync(), Times.Once);
        orders.Verify(o => o.GetOrderDetailWithRelationsAsync(orderId), Times.Exactly(2));
        work.VerifyNoOtherCalls();
        payments.VerifyNoOtherCalls();
    }
}
