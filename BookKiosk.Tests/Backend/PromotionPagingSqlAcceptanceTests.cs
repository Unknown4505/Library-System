using System.Collections.Concurrent;
using System.Data.Common;
using System.Diagnostics;
using BookKiosk.Domain.Entities;
using BookKiosk.Domain.Enums;
using BookKiosk.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace BookKiosk.Tests.Backend;

public sealed class PromotionPagingSqlAcceptanceTests(
    DisposableSqlQa db,
    Xunit.Abstractions.ITestOutputHelper output) : IClassFixture<DisposableSqlQa>
{
    [SqlQaFact]
    public async Task Promotion_page_aggregates_voucher_usage_without_materializing_the_redemption_ledger()
    {
        foreach (var ledgerSize in new[] { 1_000, 10_000 })
        {
            var promotionId = await SeedVoucherLedger(ledgerSize);
            var capture = new CommandCapture();
            await using var context = db.Context(capture);
            var repository = new PromotionRepository(context);
            var watch = Stopwatch.StartNew();
            var page = await repository.GetPagedAsync(1, 10);
            var usage = await repository.GetVoucherUsageByPromotionIdsAsync([promotionId]);
            watch.Stop();

            Assert.Contains(page.Items, item => item.PromotionId == promotionId);
            Assert.Equal(ledgerSize / 2, usage[promotionId].Reserved);
            Assert.Equal(ledgerSize - ledgerSize / 2, usage[promotionId].Redeemed);
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10),
                $"Promotion page and aggregate took {watch.Elapsed} for {ledgerSize} ledger rows.");

            var pageSql = capture.Commands.Single(command =>
                command.Contains("FROM [Promotions] AS [p]", StringComparison.Ordinal) &&
                command.Contains("ORDER BY [p].[PromotionId] DESC", StringComparison.Ordinal));
            Assert.DoesNotContain("VoucherRedemptions", pageSql, StringComparison.Ordinal);
            Assert.Contains(capture.Commands, command =>
                command.Contains("FROM [VoucherRedemptions]", StringComparison.Ordinal) &&
                command.Contains("GROUP BY", StringComparison.Ordinal));
            output.WriteLine($"voucher-ledger={ledgerSize}; elapsedMs={watch.ElapsedMilliseconds}; pageRows={page.Items.Count()}");
        }
    }

    private async Task<int> SeedVoucherLedger(int count)
    {
        await using var context = db.Context();
        var suffix = Guid.NewGuid().ToString("N")[..10];
        var promotion = new Promotion
        {
            Name = "Perf " + suffix,
            PromotionType = PromotionType.VoucherDiscount,
            StartDate = DateTime.UtcNow.AddDays(-1),
            EndDate = DateTime.UtcNow.AddDays(1),
            IsActive = true,
            VoucherDiscount = new PromotionVoucherDiscount
            {
                Code = ("PERF" + suffix).ToUpperInvariant(),
                MinOrderValue = 2,
                DiscountAmount = 1,
                UsageLimit = count + 1
            }
        };
        context.Promotions.Add(promotion);
        await context.SaveChangesAsync();

        var prefix = "PERF-" + suffix + "-";
        await context.Database.ExecuteSqlInterpolatedAsync($$"""
            WITH Numbers AS
            (
                SELECT 1 AS N
                UNION ALL
                SELECT N + 1 FROM Numbers WHERE N < {{count}}
            )
            INSERT INTO [Orders]
                ([OrderCode],[SaleChannel],[OrderStatus],[PaymentMethod],[SubTotal],[DiscountAmount],
                 [PointsUsed],[TotalAmount],[CreatedAt])
            SELECT CONCAT({{prefix}}, N), 2, 2, 1, 1, 0, 0, 1, SYSUTCDATETIME()
            FROM Numbers OPTION (MAXRECURSION 0);

            INSERT INTO [VoucherRedemptions]
                ([PromotionId],[OrderId],[Status],[CreatedAt],[RedeemedAt])
            SELECT {{promotion.PromotionId}}, [OrderId],
                   CASE WHEN ROW_NUMBER() OVER (ORDER BY [OrderId]) <= {{count / 2}} THEN 1 ELSE 2 END,
                   SYSUTCDATETIME(),
                   CASE WHEN ROW_NUMBER() OVER (ORDER BY [OrderId]) <= {{count / 2}} THEN NULL ELSE SYSUTCDATETIME() END
            FROM [Orders]
            WHERE [OrderCode] LIKE {{prefix + "%"}};
            """);
        return promotion.PromotionId;
    }

    private sealed class CommandCapture : DbCommandInterceptor
    {
        public ConcurrentBag<string> Commands { get; } = [];

        public override InterceptionResult<DbDataReader> ReaderExecuting(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result)
        {
            Commands.Add(command.CommandText);
            return result;
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            Commands.Add(command.CommandText);
            return ValueTask.FromResult(result);
        }
    }
}
