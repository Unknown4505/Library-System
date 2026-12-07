using BookKiosk.Application.DTOs.Reports;
using BookKiosk.Domain.Entities;
using BookKiosk.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace BookKiosk.Infrastructure.Repositories;

public partial class ReportRepository
{
    public async Task<AnalyticsReportDto> GetAnalyticsAsync(string section, ResolvedReportPeriod period, ReportPeriodFilter filter, int? routeBookId = null, bool includeDetails = true)
    {
        var report = new AnalyticsReportDto
        {
            Details = new ReportDetailsDto { Page = filter.Page, PageSize = 10 }
        };
        var bookId = routeBookId ?? filter.BookId;

        switch (section)
        {
            case "overview":
                await AddSalesAsync(report, period, filter, includeDetails: false);
                await AddCurrentInventoryMetricsAsync(report);
                break;
            case "sales":
                await AddSalesAsync(report, period, filter, includeDetails);
                break;
            case "products":
                await AddProductsAsync(report, period, filter, bookId, includeDetails);
                break;
            case "inventory":
                await AddInventoryAsync(report, period, filter, includeDetails);
                break;
            case "members":
                await AddMembersAsync(report, period, filter, includeDetails);
                break;
            case "promotions":
                await AddPromotionsAsync(report, period, filter, includeDetails);
                break;
            case "hr":
                await AddHrAsync(report, period, filter, includeDetails);
                break;
        }
        return report;
    }

    private IQueryable<Order> PaidOrders(ResolvedReportPeriod period, ReportPeriodFilter filter, bool previous = false)
    {
        var from = previous ? period.PreviousFromUtc : period.FromUtc;
        var to = previous ? period.PreviousToUtcExclusive : period.ToUtcExclusive;
        var query = _context.Orders.AsNoTracking()
            .Where(o => o.OrderStatus == OrderStatus.Paid && o.CompletedAt.HasValue && o.CompletedAt >= from && o.CompletedAt < to);
        if (filter.SaleChannel.HasValue) query = query.Where(o => (int)o.SaleChannel == filter.SaleChannel.Value);
        if (filter.PaymentMethod.HasValue) query = query.Where(o => (int)o.PaymentMethod == filter.PaymentMethod.Value);
        if (filter.EmployeeId.HasValue) query = query.Where(o => o.EmployeeShiftAssignment != null && o.EmployeeShiftAssignment.EmployeeId == filter.EmployeeId.Value);
        if (filter.BookId.HasValue) query = query.Where(o => o.OrderDetails.Any(d => d.BookId == filter.BookId.Value));
        if (filter.CategoryId.HasValue) query = query.Where(o => o.OrderDetails.Any(d => d.Book != null && d.Book.CategoryId == filter.CategoryId.Value));
        return query;
    }

    private async Task AddSalesAsync(AnalyticsReportDto report, ResolvedReportPeriod period, ReportPeriodFilter filter, bool includeDetails)
    {
        var orders = PaidOrders(period, filter);
        var details = _context.OrderDetails.AsNoTracking().Where(d => d.Order != null && orders.Select(o => o.OrderId).Contains(d.OrderId));
        var net = await orders.SumAsync(o => (decimal?)o.TotalAmount) ?? 0;
        var gross = await orders.SumAsync(o => (decimal?)o.SubTotal) ?? 0;
        var promotionDiscount = await orders.SumAsync(o => (decimal?)o.DiscountAmount) ?? 0;
        var pointsValue = await orders.SumAsync(o => o.PointsUsedAmountAtTime ?? 0);
        var orderCount = await orders.CountAsync();
        var booksSold = await details.SumAsync(d => (int?)d.Quantity) ?? 0;
        var previousNet = await PaidOrders(period, filter, previous: true).SumAsync(o => (decimal?)o.TotalAmount) ?? 0;

        AddMetric(report, "revenue.net", net, "vnd");
        AddMetric(report, "sales.gross", gross, "vnd");
        AddMetric(report, "discount.promotion", promotionDiscount, "vnd");
        AddMetric(report, "points.used_value", pointsValue, "vnd");
        AddMetric(report, "orders.paid", orderCount, "count");
        AddMetric(report, "books.sold", booksSold, "book");
        AddMetric(report, "orders.average_value", orderCount == 0 ? 0 : net / orderCount, "vnd");
        var growth = previousNet == 0 ? (decimal?)null : (net - previousNet) * 100 / previousNet;
        AddMetric(report, "growth.revenue.percent", growth, "percent");
        report.Breakdowns.Add(Breakdown("sales.period", "Đối chiếu kỳ báo cáo",
            ("discount.promotion", promotionDiscount), ("points.used_value", pointsValue),
            ("orders.average_value", orderCount == 0 ? 0 : net / orderCount)));
        if (growth.HasValue)
            report.Breakdowns.Add(Breakdown("sales.growth", "Tăng trưởng so với kỳ trước", ("growth.revenue.percent", growth.Value)));

        await AddSalesSeriesAsync(report, orders, details, period);

        var channels = await orders.GroupBy(o => o.SaleChannel).Select(g => new { Key = g.Key, Revenue = g.Sum(x => x.TotalAmount), Orders = g.Count() }).ToListAsync();
        report.Breakdowns.AddRange(channels.Select(x => Breakdown($"channel.{x.Key.ToString().ToLowerInvariant()}", x.Key == SaleChannel.Counter ? "Quầy POS" : "Kiosk", ("revenue.net", x.Revenue), ("orders.paid", x.Orders))));
        var payments = await orders.GroupBy(o => o.PaymentMethod).Select(g => new { Key = g.Key, Revenue = g.Sum(x => x.TotalAmount), Orders = g.Count() }).ToListAsync();
        report.Breakdowns.AddRange(payments.Select(x => Breakdown($"payment.{x.Key.ToString().ToLowerInvariant()}", x.Key == PaymentMethod.Cash ? "Tiền mặt" : "QR", ("revenue.net", x.Revenue), ("orders.paid", x.Orders))));

        var topBooks = await details.GroupBy(d => new { d.BookId, Title = d.BookTitleAtTime ?? (d.Book != null ? d.Book.Title : "Sách không xác định") })
            .Select(g => new { g.Key.BookId, g.Key.Title, Quantity = g.Sum(x => x.Quantity), Gross = g.Sum(x => x.LineTotal) })
            .OrderByDescending(x => filter.Metric == "sales.gross" ? x.Gross : x.Quantity).ThenBy(x => x.BookId).Take(5).ToListAsync();
        report.Rankings.AddRange(topBooks.Select(x => Ranking(x.BookId.ToString(), x.Title, null, ("books.sold", x.Quantity), ("sales.gross", x.Gross))));

        if (!includeDetails) return;
        report.Details.TotalCount = orderCount;
        var rows = await orders.OrderByDescending(o => o.CompletedAt).ThenBy(o => o.OrderId)
            .Skip((filter.Page - 1) * 10).Take(10)
            .Select(o => new { o.OrderId, o.OrderCode, o.CompletedAt, o.TotalAmount, o.SubTotal, o.DiscountAmount, o.PointsUsedAmountAtTime, o.SaleChannel, o.PaymentMethod })
            .ToListAsync();
        report.Details.Items = rows.Select(o => Detail(o.OrderId.ToString(),
            ("orderCode", o.OrderCode), ("completedAtUtc", o.CompletedAt?.ToString("O")), ("netRevenue", o.TotalAmount.ToString()),
            ("grossSales", o.SubTotal.ToString()), ("discount", o.DiscountAmount.ToString()), ("pointsValue", (o.PointsUsedAmountAtTime ?? 0).ToString()),
            ("channel", o.SaleChannel.ToString()), ("payment", o.PaymentMethod.ToString()))).ToList();
    }

    private async Task AddSalesSeriesAsync(AnalyticsReportDto report, IQueryable<Order> orders, IQueryable<OrderDetail> details, ResolvedReportPeriod period)
    {
        var orderBuckets = await GroupOrdersAsync(orders, period);
        var detailBuckets = await GroupDetailsAsync(details, period);
        foreach (var bucket in Buckets(period))
        {
            orderBuckets.TryGetValue(bucket.Key, out var sales);
            detailBuckets.TryGetValue(bucket.Key, out var quantity);
            report.Series.Add(new ReportSeriesPointDto
            {
                BucketKey = bucket.Key,
                Label = bucket.Label,
                Metrics = new Dictionary<string, decimal>
                {
                    ["revenue.net"] = sales.Revenue,
                    ["sales.gross"] = sales.Gross,
                    ["orders.paid"] = sales.Orders,
                    ["books.sold"] = quantity
                }
            });
        }
    }

    private async Task<Dictionary<string, (decimal Revenue, decimal Gross, int Orders)>> GroupOrdersAsync(IQueryable<Order> orders, ResolvedReportPeriod period)
    {
        if (period.GroupBy == "day")
        {
            var data = await orders.GroupBy(o => o.CompletedAt!.Value.AddHours(7).Day).Select(g => new { Key = g.Key, Revenue = g.Sum(x => x.TotalAmount), Gross = g.Sum(x => x.SubTotal), Orders = g.Count() }).ToListAsync();
            return data.ToDictionary(x => x.Key.ToString("00"), x => (x.Revenue, x.Gross, x.Orders));
        }
        if (period.GroupBy == "quarter")
        {
            var data = await orders.GroupBy(o => (o.CompletedAt!.Value.AddHours(7).Month - 1) / 3 + 1).Select(g => new { Key = g.Key, Revenue = g.Sum(x => x.TotalAmount), Gross = g.Sum(x => x.SubTotal), Orders = g.Count() }).ToListAsync();
            return data.ToDictionary(x => $"Q{x.Key}", x => (x.Revenue, x.Gross, x.Orders));
        }
        var monthly = await orders.GroupBy(o => o.CompletedAt!.Value.AddHours(7).Month).Select(g => new { Key = g.Key, Revenue = g.Sum(x => x.TotalAmount), Gross = g.Sum(x => x.SubTotal), Orders = g.Count() }).ToListAsync();
        return monthly.ToDictionary(x => x.Key.ToString("00"), x => (x.Revenue, x.Gross, x.Orders));
    }

    private async Task<Dictionary<string, int>> GroupDetailsAsync(IQueryable<OrderDetail> details, ResolvedReportPeriod period)
    {
        if (period.GroupBy == "day")
        {
            var data = await details.GroupBy(d => d.Order!.CompletedAt!.Value.AddHours(7).Day).Select(g => new { Key = g.Key, Quantity = g.Sum(x => x.Quantity) }).ToListAsync();
            return data.ToDictionary(x => x.Key.ToString("00"), x => x.Quantity);
        }
        if (period.GroupBy == "quarter")
        {
            var data = await details.GroupBy(d => (d.Order!.CompletedAt!.Value.AddHours(7).Month - 1) / 3 + 1).Select(g => new { Key = g.Key, Quantity = g.Sum(x => x.Quantity) }).ToListAsync();
            return data.ToDictionary(x => $"Q{x.Key}", x => x.Quantity);
        }
        var monthly = await details.GroupBy(d => d.Order!.CompletedAt!.Value.AddHours(7).Month).Select(g => new { Key = g.Key, Quantity = g.Sum(x => x.Quantity) }).ToListAsync();
        return monthly.ToDictionary(x => x.Key.ToString("00"), x => x.Quantity);
    }

    private async Task AddProductsAsync(AnalyticsReportDto report, ResolvedReportPeriod period, ReportPeriodFilter filter, int? bookId, bool includeDetails)
    {
        var details = _context.OrderDetails.AsNoTracking().Where(d => d.Order != null && d.Order.OrderStatus == OrderStatus.Paid && d.Order.CompletedAt >= period.FromUtc && d.Order.CompletedAt < period.ToUtcExclusive);
        if (bookId.HasValue) details = details.Where(d => d.BookId == bookId.Value);
        if (filter.CategoryId.HasValue) details = details.Where(d => d.Book != null && d.Book.CategoryId == filter.CategoryId.Value);
        if (filter.SaleChannel.HasValue) details = details.Where(d => (int)d.Order!.SaleChannel == filter.SaleChannel.Value);
        if (filter.PaymentMethod.HasValue) details = details.Where(d => (int)d.Order!.PaymentMethod == filter.PaymentMethod.Value);
        var imports = _context.ImportReceiptDetails.AsNoTracking().Where(d => d.ImportReceipt != null && d.ImportReceipt.CreatedAt >= period.FromUtc && d.ImportReceipt.CreatedAt < period.ToUtcExclusive);
        if (bookId.HasValue) imports = imports.Where(d => d.BookId == bookId.Value);
        if (filter.CategoryId.HasValue) imports = imports.Where(d => d.Book != null && d.Book.CategoryId == filter.CategoryId.Value);

        var sold = await details.SumAsync(d => (int?)d.Quantity) ?? 0;
        var gross = await details.SumAsync(d => (decimal?)d.LineTotal) ?? 0;
        var directDiscount = await details.SumAsync(d => (decimal?)(d.DiscountPerUnitAtTime * d.Quantity)) ?? 0;
        var orders = await details.Select(d => d.OrderId).Distinct().CountAsync();
        var imported = await imports.SumAsync(d => (int?)d.Quantity) ?? 0;
        var importValue = await imports.SumAsync(d => (decimal?)(d.CostPrice * d.Quantity)) ?? 0;
        AddMetric(report, "books.sold", sold, "book");
        AddMetric(report, "sales.gross", gross, "vnd");
        AddMetric(report, "product.discount", directDiscount, "vnd");
        AddMetric(report, "orders.with_product", orders, "count");
        AddMetric(report, "books.imported", imported, "book");
        AddMetric(report, "inventory.import_value", importValue, "vnd");

        var saleBuckets = await GroupProductDetailsAsync(details, period);
        var importBuckets = await GroupImportsAsync(imports, period);
        foreach (var bucket in Buckets(period))
        {
            saleBuckets.TryGetValue(bucket.Key, out var sales);
            importBuckets.TryGetValue(bucket.Key, out var importQty);
            report.Series.Add(new ReportSeriesPointDto { BucketKey = bucket.Key, Label = bucket.Label, Metrics = new()
            {
                ["books.sold"] = sales.Quantity,
                ["books.imported"] = importQty,
                ["sales.gross"] = sales.Gross,
                ["product.discount"] = sales.Discount,
                ["orders.with_product"] = sales.Orders,
                ["product.channel.pos"] = sales.PosQuantity,
                ["product.channel.kiosk"] = sales.KioskQuantity
            } });
        }

        var channelBreakdown = await details.GroupBy(d => d.Order!.SaleChannel)
            .Select(g => new { g.Key, Quantity = g.Sum(x => x.Quantity), Gross = g.Sum(x => x.LineTotal) }).ToListAsync();
        report.Breakdowns.AddRange(channelBreakdown.Select(x => Breakdown(
            $"product.channel.{x.Key.ToString().ToLowerInvariant()}",
            x.Key == SaleChannel.Counter ? "Quầy POS" : "Kiosk",
            ("books.sold", x.Quantity), ("sales.gross", x.Gross))));

        var topCategories = await details.Where(d => d.Book != null && d.Book.Category != null)
            .GroupBy(d => new { d.Book!.CategoryId, d.Book.Category!.Name })
            .Select(g => new { g.Key.CategoryId, g.Key.Name, Quantity = g.Sum(x => x.Quantity), Gross = g.Sum(x => x.LineTotal) })
            .OrderByDescending(x => filter.Metric == "sales.gross" ? x.Gross : x.Quantity).ThenBy(x => x.CategoryId).Take(5).ToListAsync();
        report.Breakdowns.AddRange(topCategories.Select(x => Breakdown($"category.{x.CategoryId}", x.Name,
            ("books.sold", x.Quantity), ("sales.gross", x.Gross))));

        var ranking = await details.GroupBy(d => new { d.BookId, Title = d.BookTitleAtTime ?? (d.Book != null ? d.Book.Title : "Sách không xác định") })
            .Select(g => new { g.Key.BookId, g.Key.Title, Quantity = g.Sum(x => x.Quantity), Gross = g.Sum(x => x.LineTotal) })
            .OrderByDescending(x => filter.Metric == "sales.gross" ? x.Gross : x.Quantity).ThenBy(x => x.BookId).Take(5).ToListAsync();
        report.Rankings.AddRange(ranking.Select(x => Ranking(x.BookId.ToString(), x.Title, null, ("books.sold", x.Quantity), ("sales.gross", x.Gross))));

        if (!includeDetails) return;
        var books = _context.Books.AsNoTracking().AsQueryable();
        if (bookId.HasValue) books = books.Where(b => b.BookId == bookId.Value);
        if (filter.CategoryId.HasValue) books = books.Where(b => b.CategoryId == filter.CategoryId.Value);
        if (!string.IsNullOrWhiteSpace(filter.Keyword))
        {
            var keyword = filter.Keyword.Trim();
            books = books.Where(b => b.Title.Contains(keyword) || b.Barcode.Contains(keyword));
        }
        report.Details.TotalCount = await books.CountAsync();
        var bookRows = await books.OrderBy(b => b.BookId).Skip((filter.Page - 1) * 10).Take(10)
            .Select(b => new { b.BookId, b.Title, b.Barcode, b.IsActive, b.CategoryId, b.StockQuantity, b.ReservedQuantity }).ToListAsync();
        report.Details.Items = bookRows.Select(b => Detail(b.BookId.ToString(), ("title", b.Title), ("barcode", b.Barcode), ("status", b.IsActive ? "active" : "inactive"), ("categoryId", b.CategoryId.ToString()), ("stock", b.StockQuantity.ToString()), ("availableStock", (b.StockQuantity - b.ReservedQuantity).ToString()))).ToList();
    }

    private async Task<Dictionary<string, (int Quantity, decimal Gross, decimal Discount, int Orders, int PosQuantity, int KioskQuantity)>> GroupProductDetailsAsync(IQueryable<OrderDetail> details, ResolvedReportPeriod period)
    {
        if (period.GroupBy == "day")
        {
            var data = await details.GroupBy(d => d.Order!.CompletedAt!.Value.AddHours(7).Day).Select(g => new
            {
                Key = g.Key, Quantity = g.Sum(x => x.Quantity), Gross = g.Sum(x => x.LineTotal),
                Discount = g.Sum(x => x.DiscountPerUnitAtTime * x.Quantity), Orders = g.Select(x => x.OrderId).Distinct().Count(),
                Pos = g.Where(x => x.Order!.SaleChannel == SaleChannel.Counter).Sum(x => x.Quantity),
                Kiosk = g.Where(x => x.Order!.SaleChannel == SaleChannel.Kiosk).Sum(x => x.Quantity)
            }).ToListAsync();
            return data.ToDictionary(x => x.Key.ToString("00"), x => (x.Quantity, x.Gross, x.Discount, x.Orders, x.Pos, x.Kiosk));
        }
        if (period.GroupBy == "quarter")
        {
            var data = await details.GroupBy(d => (d.Order!.CompletedAt!.Value.AddHours(7).Month - 1) / 3 + 1).Select(g => new
            {
                Key = g.Key, Quantity = g.Sum(x => x.Quantity), Gross = g.Sum(x => x.LineTotal),
                Discount = g.Sum(x => x.DiscountPerUnitAtTime * x.Quantity), Orders = g.Select(x => x.OrderId).Distinct().Count(),
                Pos = g.Where(x => x.Order!.SaleChannel == SaleChannel.Counter).Sum(x => x.Quantity),
                Kiosk = g.Where(x => x.Order!.SaleChannel == SaleChannel.Kiosk).Sum(x => x.Quantity)
            }).ToListAsync();
            return data.ToDictionary(x => $"Q{x.Key}", x => (x.Quantity, x.Gross, x.Discount, x.Orders, x.Pos, x.Kiosk));
        }
        var monthly = await details.GroupBy(d => d.Order!.CompletedAt!.Value.AddHours(7).Month).Select(g => new
        {
            Key = g.Key, Quantity = g.Sum(x => x.Quantity), Gross = g.Sum(x => x.LineTotal),
            Discount = g.Sum(x => x.DiscountPerUnitAtTime * x.Quantity), Orders = g.Select(x => x.OrderId).Distinct().Count(),
            Pos = g.Where(x => x.Order!.SaleChannel == SaleChannel.Counter).Sum(x => x.Quantity),
            Kiosk = g.Where(x => x.Order!.SaleChannel == SaleChannel.Kiosk).Sum(x => x.Quantity)
        }).ToListAsync();
        return monthly.ToDictionary(x => x.Key.ToString("00"), x => (x.Quantity, x.Gross, x.Discount, x.Orders, x.Pos, x.Kiosk));
    }

    private async Task<Dictionary<string, int>> GroupImportsAsync(IQueryable<ImportReceiptDetail> imports, ResolvedReportPeriod period)
    {
        if (period.GroupBy == "day")
        {
            var data = await imports.GroupBy(d => d.ImportReceipt!.CreatedAt.AddHours(7).Day).Select(g => new { Key = g.Key, Quantity = g.Sum(x => x.Quantity) }).ToListAsync();
            return data.ToDictionary(x => x.Key.ToString("00"), x => x.Quantity);
        }
        if (period.GroupBy == "quarter")
        {
            var data = await imports.GroupBy(d => (d.ImportReceipt!.CreatedAt.AddHours(7).Month - 1) / 3 + 1).Select(g => new { Key = g.Key, Quantity = g.Sum(x => x.Quantity) }).ToListAsync();
            return data.ToDictionary(x => $"Q{x.Key}", x => x.Quantity);
        }
        var monthly = await imports.GroupBy(d => d.ImportReceipt!.CreatedAt.AddHours(7).Month).Select(g => new { Key = g.Key, Quantity = g.Sum(x => x.Quantity) }).ToListAsync();
        return monthly.ToDictionary(x => x.Key.ToString("00"), x => x.Quantity);
    }

    private async Task AddInventoryAsync(AnalyticsReportDto report, ResolvedReportPeriod period, ReportPeriodFilter filter, bool includeDetails)
    {
        var receipts = _context.ImportReceipts.AsNoTracking().Where(r => r.CreatedAt >= period.FromUtc && r.CreatedAt < period.ToUtcExclusive);
        if (filter.SupplierId.HasValue) receipts = receipts.Where(r => r.SupplierId == filter.SupplierId.Value);
        var details = _context.ImportReceiptDetails.AsNoTracking().Where(d => d.ImportReceipt != null && receipts.Select(r => r.ImportReceiptId).Contains(d.ImportReceiptId));
        var importValue = await receipts.SumAsync(r => (decimal?)r.TotalAmount) ?? 0;
        var receiptCount = await receipts.CountAsync();
        var imported = await details.SumAsync(d => (int?)d.Quantity) ?? 0;
        AddMetric(report, "inventory.import_value", importValue, "vnd");
        AddMetric(report, "inventory.receipts", receiptCount, "count");
        AddMetric(report, "books.imported", imported, "book");
        await AddCurrentInventoryMetricsAsync(report);

        var importBuckets = await GroupImportsAsync(details, period);
        var soldDetails = _context.OrderDetails.AsNoTracking().Where(d => d.Order != null && d.Order.OrderStatus == OrderStatus.Paid && d.Order.CompletedAt >= period.FromUtc && d.Order.CompletedAt < period.ToUtcExclusive);
        var soldBuckets = await GroupDetailsAsync(soldDetails, period);
        foreach (var bucket in Buckets(period))
        {
            importBuckets.TryGetValue(bucket.Key, out var importQty);
            soldBuckets.TryGetValue(bucket.Key, out var soldQty);
            report.Series.Add(new ReportSeriesPointDto { BucketKey = bucket.Key, Label = bucket.Label, Metrics = new() { ["books.imported"] = importQty, ["books.sold"] = soldQty } });
        }

        var suppliers = await receipts.GroupBy(r => new { r.SupplierId, Name = r.Supplier != null ? r.Supplier.Name : "NCC không xác định" })
            .Select(g => new { g.Key.SupplierId, g.Key.Name, Value = g.Sum(x => x.TotalAmount) }).OrderByDescending(x => x.Value).ThenBy(x => x.SupplierId).Take(5).ToListAsync();
        var importedBooks = await details.GroupBy(d => new { d.BookId, Title = d.Book != null ? d.Book.Title : "Sách không xác định" })
            .Select(g => new { g.Key.BookId, g.Key.Title, Quantity = g.Sum(x => x.Quantity), Value = g.Sum(x => x.Quantity * x.CostPrice) })
            .OrderByDescending(x => x.Quantity).ThenBy(x => x.BookId).Take(5).ToListAsync();
        if (filter.Metric == "books.imported")
            report.Rankings.AddRange(importedBooks.Select(x => Ranking(x.BookId.ToString(), x.Title, "Sách nhập", ("books.imported", x.Quantity), ("inventory.import_value", x.Value))));
        else
            report.Rankings.AddRange(suppliers.Select(x => Ranking(x.SupplierId.ToString(), x.Name, "Nhà cung cấp", ("inventory.import_value", x.Value))));
        report.Breakdowns.AddRange(importedBooks.Select(x => Breakdown($"imported-book.{x.BookId}", x.Title, ("books.imported", x.Quantity), ("inventory.import_value", x.Value))));
        if (!includeDetails) return;
        var books = _context.Books.AsNoTracking();
        report.Details.TotalCount = await books.CountAsync();
        var rows = await books.OrderBy(b => b.BookId).Skip((filter.Page - 1) * 10).Take(10).Select(b => new { b.BookId, b.Title, b.IsActive, b.StockQuantity, b.ReservedQuantity, b.CostPrice }).ToListAsync();
        report.Details.Items = rows.Select(b => Detail(b.BookId.ToString(), ("title", b.Title), ("status", b.IsActive ? "active" : "inactive"), ("stock", b.StockQuantity.ToString()), ("availableStock", (b.StockQuantity - b.ReservedQuantity).ToString()), ("estimatedValue", (b.StockQuantity * b.CostPrice).ToString()))).ToList();
    }

    private async Task AddCurrentInventoryMetricsAsync(AnalyticsReportDto report)
    {
        var books = _context.Books.AsNoTracking();
        var stock = await books.SumAsync(b => (int?)b.StockQuantity) ?? 0;
        var available = await books.SumAsync(b => (int?)(b.StockQuantity - b.ReservedQuantity)) ?? 0;
        var outOfStock = await books.CountAsync(b => b.StockQuantity - b.ReservedQuantity <= 0);
        var lowStock = await books.CountAsync(b => b.IsActive && b.StockQuantity - b.ReservedQuantity > 0 && b.StockQuantity - b.ReservedQuantity <= 5);
        var estimatedValue = await books.SumAsync(b => (decimal?)(b.StockQuantity * b.CostPrice)) ?? 0;
        AddMetric(report, "inventory.stock", stock, "book");
        AddMetric(report, "inventory.available", available, "book");
        AddMetric(report, "inventory.out_of_stock", outOfStock, "count");
        AddMetric(report, "inventory.low_stock", lowStock, "count");
        AddMetric(report, "inventory.estimated_value", estimatedValue, "vnd");
        report.Breakdowns.Add(Breakdown("inventory.current", "Tồn kho hiện tại",
            ("inventory.stock", stock), ("inventory.available", available),
            ("inventory.out_of_stock", outOfStock), ("inventory.low_stock", lowStock),
            ("inventory.estimated_value", estimatedValue)));
    }

    private async Task AddMembersAsync(AnalyticsReportDto report, ResolvedReportPeriod period, ReportPeriodFilter filter, bool includeDetails)
    {
        var members = _context.Members.AsNoTracking().Where(m => m.CreatedAt >= period.FromUtc && m.CreatedAt < period.ToUtcExclusive);
        var orders = PaidOrders(period, filter).Where(o => o.MemberId.HasValue);
        var points = _context.PointTransactions.AsNoTracking().Where(p => p.CreatedAt >= period.FromUtc && p.CreatedAt < period.ToUtcExclusive);
        AddMetric(report, "members.new", await members.CountAsync(), "count");
        AddMetric(report, "members.transacting", await orders.Select(o => o.MemberId).Distinct().CountAsync(), "count");
        AddMetric(report, "members.orders", await orders.CountAsync(), "count");
        AddMetric(report, "members.revenue", await orders.SumAsync(o => (decimal?)o.TotalAmount) ?? 0, "vnd");
        var pointsEarned = await points.Where(p => p.Type == PointTransactionType.Earned).SumAsync(p => (int?)p.Points) ?? 0;
        var pointsRedeemed = Math.Abs(await points.Where(p => p.Type == PointTransactionType.Redeemed).SumAsync(p => (int?)p.Points) ?? 0);
        AddMetric(report, "points.earned", pointsEarned, "point");
        AddMetric(report, "points.redeemed", pointsRedeemed, "point");
        report.Breakdowns.Add(Breakdown("members.points", "Điểm thành viên",
            ("points.earned", pointsEarned), ("points.redeemed", pointsRedeemed)));
        var ranking = await orders.GroupBy(o => o.MemberId!.Value).Select(g => new { MemberId = g.Key, Revenue = g.Sum(x => x.TotalAmount), Orders = g.Count() }).OrderByDescending(x => x.Revenue).ThenBy(x => x.MemberId).Take(5).ToListAsync();
        report.Rankings.AddRange(ranking.Select(x => Ranking(x.MemberId.ToString(), $"Thành viên #{x.MemberId}", null, ("members.revenue", x.Revenue), ("members.orders", x.Orders))));
        if (includeDetails)
        {
            report.Details.TotalCount = await orders.CountAsync();
            var rows = await orders.OrderByDescending(o => o.CompletedAt).ThenBy(o => o.OrderId).Skip((filter.Page - 1) * 10).Take(10).Select(o => new { o.OrderId, o.MemberId, o.OrderCode, o.TotalAmount, o.CompletedAt }).ToListAsync();
            report.Details.Items = rows.Select(o => Detail(o.OrderId.ToString(), ("member", $"Thành viên #{o.MemberId}"), ("orderCode", o.OrderCode), ("revenue", o.TotalAmount.ToString()), ("completedAtUtc", o.CompletedAt?.ToString("O")))).ToList();
        }
        await AddMemberSeriesAsync(report, period, members, orders);
    }

    private async Task AddMemberSeriesAsync(AnalyticsReportDto report, ResolvedReportPeriod period, IQueryable<Member> members, IQueryable<Order> orders)
    {
        var orderBuckets = await GroupOrdersAsync(orders, period);
        var memberBuckets = period.GroupBy == "day"
            ? (await members.GroupBy(m => m.CreatedAt.AddHours(7).Day).Select(g => new { Key = g.Key.ToString(), Count = g.Count() }).ToListAsync()).ToDictionary(x => x.Key.PadLeft(2, '0'), x => x.Count)
            : period.GroupBy == "quarter"
                ? (await members.GroupBy(m => (m.CreatedAt.AddHours(7).Month - 1) / 3 + 1).Select(g => new { Key = g.Key, Count = g.Count() }).ToListAsync()).ToDictionary(x => $"Q{x.Key}", x => x.Count)
                : (await members.GroupBy(m => m.CreatedAt.AddHours(7).Month).Select(g => new { Key = g.Key, Count = g.Count() }).ToListAsync()).ToDictionary(x => x.Key.ToString("00"), x => x.Count);
        foreach (var bucket in Buckets(period))
        {
            orderBuckets.TryGetValue(bucket.Key, out var sales);
            memberBuckets.TryGetValue(bucket.Key, out var count);
            report.Series.Add(new ReportSeriesPointDto { BucketKey = bucket.Key, Label = bucket.Label, Metrics = new() { ["members.new"] = count, ["members.revenue"] = sales.Revenue, ["members.orders"] = sales.Orders } });
        }
    }

    private async Task AddPromotionsAsync(AnalyticsReportDto report, ResolvedReportPeriod period, ReportPeriodFilter filter, bool includeDetails)
    {
        var allOrders = PaidOrders(period, filter);
        var orders = allOrders.Where(o => o.AppliedPromotions.Any() || o.PromotionId.HasValue || o.PromotionNameAtTime != null);
        var orderRows = await orders.Select(o => new
        {
            o.OrderId, o.OrderCode, o.CompletedAt, o.TotalAmount, o.DiscountAmount,
            Applied = o.AppliedPromotions.Select(a => new
            {
                a.PromotionId, a.PromotionNameAtTime, a.PromotionTypeAtTime, a.DiscountAmount,
                a.TierLevelAtTime, a.VoucherCodeAtTime
            }).ToList(),
            o.PromotionId, o.PromotionNameAtTime, o.PromotionTypeAtTime,
            o.PromotionTierLevelAtTime, o.VoucherCodeAtTime
        }).ToListAsync();
        var uses = orderRows.Count;
        var all = await allOrders.CountAsync();
        AddMetric(report, "promotions.orders", uses, "count");
        AddMetric(report, "promotions.discount", orderRows.Sum(o => o.DiscountAmount), "vnd");
        AddMetric(report, "promotions.revenue", orderRows.Sum(o => o.TotalAmount), "vnd");
        AddMetric(report, "promotions.usage_rate", all == 0 ? 0 : uses * 100m / all, "percent");
        var appliedRows = orderRows.SelectMany(o => o.Applied.Count > 0
            ? o.Applied.Select(a => new { o.OrderId, o.TotalAmount, Type = (PromotionType?)a.PromotionTypeAtTime, Discount = a.DiscountAmount, Tier = a.TierLevelAtTime, Id = a.PromotionId ?? 0, Name = a.PromotionNameAtTime, Voucher = a.VoucherCodeAtTime })
            : new[] { new { o.OrderId, o.TotalAmount, Type = o.PromotionTypeAtTime, Discount = o.DiscountAmount, Tier = o.PromotionTierLevelAtTime, Id = o.PromotionId ?? 0, Name = o.PromotionNameAtTime ?? "Khuyến mãi lịch sử", Voucher = o.VoucherCodeAtTime } })
            .ToList();
        var typeRows = appliedRows.GroupBy(x => x.Type)
            .Select(g => new { Type = g.Key, Orders = g.Select(x => x.OrderId).Distinct().Count(), Discount = g.Sum(x => x.Discount), Revenue = g.GroupBy(x => x.OrderId).Sum(x => x.First().TotalAmount) });
        foreach (var row in typeRows)
        {
            var typeKey = row.Type switch
            {
                PromotionType.OrderDiscount => "order",
                PromotionType.ProductDiscount => "product",
                PromotionType.VoucherDiscount => "voucher",
                _ => "unknown"
            };
            report.Breakdowns.Add(Breakdown($"promotion-type.{typeKey}", row.Type?.ToString() ?? "Legacy/Unknown",
                ("promotions.orders", row.Orders), ("promotions.discount", row.Discount), ("promotions.revenue", row.Revenue)));
        }

        var tierRows = appliedRows.Where(x => x.Type == PromotionType.OrderDiscount)
            .GroupBy(x => x.Tier)
            .Select(g => new { Tier = g.Key, Orders = g.Select(x => x.OrderId).Distinct().Count(), Discount = g.Sum(x => x.Discount) });
        report.Breakdowns.AddRange(tierRows.Select(x => Breakdown(
            $"promotion-tier.{(x.Tier.HasValue ? x.Tier.Value.ToString() : "unknown")}",
            x.Tier.HasValue ? $"Giảm hóa đơn — Mức {x.Tier}" : "Giảm hóa đơn — Legacy/Unknown",
            ("promotions.orders", x.Orders), ("promotions.discount", x.Discount))));

        var voucherLedger = _context.VoucherRedemptions.AsNoTracking();
        var reserved = await voucherLedger.CountAsync(x => x.Status == VoucherRedemptionStatus.Reserved && x.CreatedAt >= period.FromUtc && x.CreatedAt < period.ToUtcExclusive);
        var redeemed = await voucherLedger.CountAsync(x => x.Status == VoucherRedemptionStatus.Redeemed && x.RedeemedAt >= period.FromUtc && x.RedeemedAt < period.ToUtcExclusive);
        var released = await voucherLedger.CountAsync(x => x.Status == VoucherRedemptionStatus.Released && x.ReleasedAt >= period.FromUtc && x.ReleasedAt < period.ToUtcExclusive);
        AddMetric(report, "promotions.voucher.reserved", reserved, "count");
        AddMetric(report, "promotions.voucher.redeemed", redeemed, "count");
        AddMetric(report, "promotions.voucher.released", released, "count");
        report.Breakdowns.Add(Breakdown("voucher.lifecycle", "Voucher lifecycle",
            ("promotions.voucher.reserved", reserved), ("promotions.voucher.redeemed", redeemed), ("promotions.voucher.released", released)));
        var ranking = appliedRows.GroupBy(x => new { x.Id, x.Name })
            .Select(g => new { g.Key.Id, g.Key.Name, Uses = g.Select(x => x.OrderId).Distinct().Count(), Discount = g.Sum(x => x.Discount), Revenue = g.GroupBy(x => x.OrderId).Sum(x => x.First().TotalAmount) })
            .OrderByDescending(x => filter.Metric == "promotions.discount" ? x.Discount : x.Uses).ThenBy(x => x.Id).Take(5).ToList();
        report.Rankings.AddRange(ranking.Select(x => Ranking(x.Id.ToString(), x.Name, null, ("promotions.orders", x.Uses), ("promotions.discount", x.Discount), ("promotions.revenue", x.Revenue))));
        var buckets = await GroupOrdersAsync(orders, period);
        foreach (var bucket in Buckets(period))
        {
            buckets.TryGetValue(bucket.Key, out var value);
            report.Series.Add(new ReportSeriesPointDto { BucketKey = bucket.Key, Label = bucket.Label, Metrics = new() { ["promotions.revenue"] = value.Revenue, ["promotions.orders"] = value.Orders } });
        }
        if (includeDetails)
        {
            report.Details.TotalCount = uses;
            var rows = orderRows.OrderByDescending(o => o.CompletedAt).ThenBy(o => o.OrderId).Skip((filter.Page - 1) * 10).Take(10);
            report.Details.Items = rows.Select(o =>
            {
                var snapshots = appliedRows.Where(a => a.OrderId == o.OrderId).ToList();
                return Detail(o.OrderId.ToString(), ("orderCode", o.OrderCode),
                    ("promotion", string.Join(" + ", snapshots.Select(a => a.Name))),
                    ("promotionType", string.Join(", ", snapshots.Select(a => a.Type?.ToString()))),
                    ("tier", string.Join(", ", snapshots.Where(a => a.Tier.HasValue).Select(a => a.Tier!.Value.ToString()))),
                    ("voucherCode", snapshots.FirstOrDefault(a => a.Type == PromotionType.VoucherDiscount)?.Voucher),
                    ("discount", o.DiscountAmount.ToString()), ("revenue", o.TotalAmount.ToString()),
                    ("completedAtUtc", o.CompletedAt?.ToString("O")));
            }).ToList();
        }
    }

    private async Task AddHrAsync(AnalyticsReportDto report, ResolvedReportPeriod period, ReportPeriodFilter filter, bool includeDetails)
    {
        var fromLocalDate = DateOnly.FromDateTime(period.FromUtc.AddHours(7));
        var toLocalDate = DateOnly.FromDateTime(period.ToUtcExclusive.AddHours(7));
        var employees = _context.Employees.AsNoTracking().Where(e => e.HireDate.HasValue && e.HireDate >= period.FromUtc.AddHours(7).Date && e.HireDate < period.ToUtcExclusive.AddHours(7).Date);
        var shifts = _context.WorkShifts.AsNoTracking().Where(s => s.Status == WorkShiftStatus.Finalized && s.WorkDate >= fromLocalDate && s.WorkDate < toLocalDate);
        var assignments = _context.EmployeeShiftAssignments.AsNoTracking().Where(a => a.IsActive && a.WorkedHours.HasValue && a.WorkedHours >= 0 && shifts.Select(s => s.WorkShiftId).Contains(a.WorkShiftId));
        if (filter.EmployeeId.HasValue) assignments = assignments.Where(a => a.EmployeeId == filter.EmployeeId.Value);
        var salaries = _context.SalaryPayments.AsNoTracking().Where(s => s.Status == SalaryPaymentStatus.Paid && s.PaidAt >= period.FromUtc && s.PaidAt < period.ToUtcExclusive);
        if (filter.EmployeeId.HasValue) salaries = salaries.Where(s => s.EmployeeId == filter.EmployeeId.Value);
        var fromPeriod = period.FromUtc.AddHours(7).Year * 100 + period.FromUtc.AddHours(7).Month;
        var toPeriodLocal = period.ToUtcExclusive.AddHours(7).AddTicks(-1);
        var toPeriod = toPeriodLocal.Year * 100 + toPeriodLocal.Month;
        var workPeriodSalaries = _context.SalaryPayments.AsNoTracking().Where(s => s.Status == SalaryPaymentStatus.Paid && s.PayYear * 100 + s.PayMonth >= fromPeriod && s.PayYear * 100 + s.PayMonth <= toPeriod);
        if (filter.EmployeeId.HasValue) workPeriodSalaries = workPeriodSalaries.Where(s => s.EmployeeId == filter.EmployeeId.Value);
        var orders = PaidOrders(period, filter);
        AddMetric(report, "hr.new_employees", await employees.CountAsync(), "count");
        AddMetric(report, "hr.finalized_shifts", await shifts.CountAsync(), "count");
        AddMetric(report, "hr.worked_hours", await assignments.SumAsync(a => (decimal?)a.WorkedHours) ?? 0, "hour");
        var salaryPaid = await salaries.SumAsync(s => (decimal?)s.NetSalary) ?? 0;
        var salaryWorkPeriod = await workPeriodSalaries.SumAsync(s => (decimal?)s.NetSalary) ?? 0;
        var allowancePaid = await salaries.SumAsync(s => (decimal?)s.AllowanceAmount) ?? 0;
        var deductionPaid = await salaries.SumAsync(s => (decimal?)s.DeductionAmount) ?? 0;
        AddMetric(report, "hr.salary_paid", salaryPaid, "vnd");
        AddMetric(report, "hr.salary_work_period", salaryWorkPeriod, "vnd");
        AddMetric(report, "hr.allowance_paid", allowancePaid, "vnd");
        AddMetric(report, "hr.deduction", deductionPaid, "vnd");
        report.Breakdowns.Add(Breakdown("hr.salary", "Đối chiếu lương",
            ("hr.salary_work_period", salaryWorkPeriod), ("hr.salary_paid", salaryPaid),
            ("hr.allowance_paid", allowancePaid), ("hr.deduction", deductionPaid)));
        AddMetric(report, "hr.orders", await orders.CountAsync(), "count");
        AddMetric(report, "hr.revenue", await orders.SumAsync(o => (decimal?)o.TotalAmount) ?? 0, "vnd");

        var ranking = await orders.GroupBy(o => new { EmployeeId = o.EmployeeShiftAssignment != null ? (int?)o.EmployeeShiftAssignment.EmployeeId : null, Code = o.EmployeeCodeAtTime, Name = o.EmployeeNameAtTime })
            .Select(g => new { g.Key.EmployeeId, g.Key.Code, g.Key.Name, Orders = g.Count(), Revenue = g.Sum(x => x.TotalAmount) })
            .OrderByDescending(x => filter.Metric == "hr.orders" ? x.Orders : x.Revenue).ThenBy(x => x.EmployeeId ?? int.MaxValue).Take(5).ToListAsync();
        report.Rankings.AddRange(ranking.Select(x => Ranking(x.EmployeeId?.ToString() ?? "unknown", x.Name ?? "Chưa xác định", x.Code, ("hr.orders", x.Orders), ("hr.revenue", x.Revenue))));
        if (includeDetails)
        {
            report.Details.TotalCount = await salaries.CountAsync();
            var rows = await salaries.OrderByDescending(s => s.PaidAt).ThenBy(s => s.SalaryPaymentId).Skip((filter.Page - 1) * 10).Take(10).Select(s => new { s.SalaryPaymentId, s.EmployeeId, EmployeeName = s.Employee != null ? s.Employee.FullName : "Nhân viên lịch sử", s.PayMonth, s.PayYear, s.NetSalary, s.AllowanceAmount, s.DeductionAmount, s.PaidAt }).ToListAsync();
            report.Details.Items = rows.Select(s => Detail(s.SalaryPaymentId.ToString(), ("employee", s.EmployeeName), ("payPeriod", $"{s.PayMonth:00}/{s.PayYear}"), ("netSalary", s.NetSalary.ToString()), ("allowance", s.AllowanceAmount.ToString()), ("deduction", s.DeductionAmount.ToString()), ("paidAtUtc", s.PaidAt?.ToString("O")))).ToList();
        }
        var buckets = await GroupOrdersAsync(orders, period);
        foreach (var bucket in Buckets(period))
        {
            buckets.TryGetValue(bucket.Key, out var sales);
            report.Series.Add(new ReportSeriesPointDto { BucketKey = bucket.Key, Label = bucket.Label, Metrics = new() { ["hr.revenue"] = sales.Revenue, ["hr.orders"] = sales.Orders } });
        }
    }

    public async Task<ReportDetailsDto> GetAnalyticsExportDetailsAsync(
        string section, ResolvedReportPeriod period, ReportPeriodFilter filter, int? routeBookId = null)
    {
        var result = new ReportDetailsDto { Page = 1, PageSize = 0 };
        var bookId = routeBookId ?? filter.BookId;

        switch (section)
        {
            case "overview":
                return result;
            case "sales":
            {
                var orders = PaidOrders(period, filter);
                var rows = await orders.OrderByDescending(o => o.CompletedAt).ThenBy(o => o.OrderId)
                    .Select(o => new { o.OrderId, o.OrderCode, o.CompletedAt, o.TotalAmount, o.SubTotal, o.DiscountAmount, o.PointsUsedAmountAtTime, o.SaleChannel, o.PaymentMethod })
                    .ToListAsync();
                result.Items = rows.Select(o => Detail(o.OrderId.ToString(),
                    ("orderCode", o.OrderCode), ("completedAtUtc", o.CompletedAt?.ToString("O")),
                    ("netRevenue", Invariant(o.TotalAmount)), ("grossSales", Invariant(o.SubTotal)),
                    ("discount", Invariant(o.DiscountAmount)), ("pointsValue", Invariant(o.PointsUsedAmountAtTime ?? 0)),
                    ("channel", o.SaleChannel.ToString()), ("payment", o.PaymentMethod.ToString()))).ToList();
                break;
            }
            case "products":
            {
                var books = _context.Books.AsNoTracking().AsQueryable();
                if (bookId.HasValue) books = books.Where(b => b.BookId == bookId.Value);
                if (filter.CategoryId.HasValue) books = books.Where(b => b.CategoryId == filter.CategoryId.Value);
                if (!string.IsNullOrWhiteSpace(filter.Keyword))
                {
                    var keyword = filter.Keyword.Trim();
                    books = books.Where(b => b.Title.Contains(keyword) || b.Barcode.Contains(keyword));
                }
                var rows = await books.OrderBy(b => b.BookId)
                    .Select(b => new { b.BookId, b.Title, b.Barcode, b.IsActive, b.CategoryId, b.StockQuantity, b.ReservedQuantity })
                    .ToListAsync();
                result.Items = rows.Select(b => Detail(b.BookId.ToString(), ("title", b.Title), ("barcode", b.Barcode),
                    ("status", b.IsActive ? "active" : "inactive"), ("categoryId", b.CategoryId.ToString()),
                    ("stock", b.StockQuantity.ToString()), ("availableStock", (b.StockQuantity - b.ReservedQuantity).ToString()))).ToList();
                break;
            }
            case "inventory":
            {
                var rows = await _context.Books.AsNoTracking().OrderBy(b => b.BookId)
                    .Select(b => new { b.BookId, b.Title, b.IsActive, b.StockQuantity, b.ReservedQuantity, b.CostPrice })
                    .ToListAsync();
                result.Items = rows.Select(b => Detail(b.BookId.ToString(), ("title", b.Title),
                    ("status", b.IsActive ? "active" : "inactive"), ("stock", b.StockQuantity.ToString()),
                    ("availableStock", (b.StockQuantity - b.ReservedQuantity).ToString()),
                    ("estimatedValue", Invariant(b.StockQuantity * b.CostPrice)))).ToList();
                break;
            }
            case "members":
            {
                var orders = PaidOrders(period, filter).Where(o => o.MemberId.HasValue);
                var rows = await orders.OrderByDescending(o => o.CompletedAt).ThenBy(o => o.OrderId)
                    .Select(o => new { o.OrderId, o.MemberId, o.OrderCode, o.TotalAmount, o.CompletedAt }).ToListAsync();
                result.Items = rows.Select(o => Detail(o.OrderId.ToString(), ("member", $"Thành viên #{o.MemberId}"),
                    ("orderCode", o.OrderCode), ("revenue", Invariant(o.TotalAmount)),
                    ("completedAtUtc", o.CompletedAt?.ToString("O")))).ToList();
                break;
            }
            case "promotions":
            {
                var orders = PaidOrders(period, filter).Where(o => o.AppliedPromotions.Any() || o.PromotionId.HasValue || o.PromotionNameAtTime != null);
                var rows = await orders.OrderByDescending(o => o.CompletedAt).ThenBy(o => o.OrderId)
                    .Select(o => new
                    {
                        o.OrderId, o.OrderCode, o.PromotionId, o.PromotionNameAtTime, o.PromotionTypeAtTime,
                        o.PromotionTierLevelAtTime, o.VoucherCodeAtTime, o.DiscountAmount, o.TotalAmount, o.CompletedAt,
                        Applied = o.AppliedPromotions.Select(a => new { a.PromotionNameAtTime, a.PromotionTypeAtTime, a.TierLevelAtTime, a.VoucherCodeAtTime }).ToList()
                    })
                    .ToListAsync();
                result.Items = rows.Select(o =>
                {
                    var names = o.Applied.Count > 0 ? string.Join(" + ", o.Applied.Select(a => a.PromotionNameAtTime)) : o.PromotionNameAtTime ?? $"Khuyến mãi #{o.PromotionId}";
                    var types = o.Applied.Count > 0 ? string.Join(", ", o.Applied.Select(a => a.PromotionTypeAtTime.ToString())) : o.PromotionTypeAtTime?.ToString();
                    var tiers = o.Applied.Count > 0 ? string.Join(", ", o.Applied.Where(a => a.TierLevelAtTime.HasValue).Select(a => a.TierLevelAtTime!.Value)) : o.PromotionTierLevelAtTime?.ToString();
                    var voucher = o.Applied.FirstOrDefault(a => a.PromotionTypeAtTime == PromotionType.VoucherDiscount)?.VoucherCodeAtTime ?? o.VoucherCodeAtTime;
                    return Detail(o.OrderId.ToString(), ("orderCode", o.OrderCode), ("promotion", names),
                        ("promotionType", types), ("tier", tiers), ("voucherCode", voucher),
                        ("discount", Invariant(o.DiscountAmount)), ("revenue", Invariant(o.TotalAmount)),
                        ("completedAtUtc", o.CompletedAt?.ToString("O")));
                }).ToList();
                break;
            }
            case "hr":
            {
                var salaries = _context.SalaryPayments.AsNoTracking()
                    .Where(s => s.Status == SalaryPaymentStatus.Paid && s.PaidAt >= period.FromUtc && s.PaidAt < period.ToUtcExclusive);
                if (filter.EmployeeId.HasValue) salaries = salaries.Where(s => s.EmployeeId == filter.EmployeeId.Value);
                var rows = await salaries.OrderByDescending(s => s.PaidAt).ThenBy(s => s.SalaryPaymentId)
                    .Select(s => new { s.SalaryPaymentId, EmployeeName = s.Employee != null ? s.Employee.FullName : "Nhân viên lịch sử", s.PayMonth, s.PayYear, s.NetSalary, s.AllowanceAmount, s.DeductionAmount, s.PaidAt })
                    .ToListAsync();
                result.Items = rows.Select(s => Detail(s.SalaryPaymentId.ToString(), ("employee", s.EmployeeName),
                    ("payPeriod", $"{s.PayMonth:00}/{s.PayYear}"), ("netSalary", Invariant(s.NetSalary)),
                    ("allowance", Invariant(s.AllowanceAmount)), ("deduction", Invariant(s.DeductionAmount)),
                    ("paidAtUtc", s.PaidAt?.ToString("O")))).ToList();
                break;
            }
        }

        result.TotalCount = result.Items.Count;
        return result;
    }

    private static IEnumerable<(string Key, string Label)> Buckets(ResolvedReportPeriod period)
    {
        if (period.GroupBy == "day")
        {
            var days = DateTime.DaysInMonth(period.Year, period.Month!.Value);
            return Enumerable.Range(1, days).Select(d => (d.ToString("00"), $"Ngày {d}"));
        }
        if (period.GroupBy == "quarter") return Enumerable.Range(1, 4).Select(q => ($"Q{q}", $"Quý {q}"));
        var start = period.Period == "quarter" ? (period.Quarter!.Value - 1) * 3 + 1 : 1;
        var count = period.Period == "quarter" ? 3 : 12;
        return Enumerable.Range(start, count).Select(m => (m.ToString("00"), $"Tháng {m}"));
    }

    private static void AddMetric(AnalyticsReportDto report, string key, decimal? value, string unit) => report.Summary.Add(new ReportMetricDto { Key = key, Value = value, Unit = unit });
    private static ReportBreakdownDto Breakdown(string key, string label, params (string Key, decimal Value)[] metrics) => new() { Key = key, Label = label, Metrics = metrics.ToDictionary(x => x.Key, x => x.Value) };
    private static ReportRankingDto Ranking(string id, string label, string? secondary, params (string Key, decimal Value)[] metrics) => new() { Id = id, Label = label, SecondaryLabel = secondary, Metrics = metrics.ToDictionary(x => x.Key, x => x.Value) };
    private static ReportDetailRowDto Detail(string id, params (string Key, string? Value)[] values) => new() { Id = id, Values = values.ToDictionary(x => x.Key, x => x.Value) };
    private static string Invariant(decimal value) => value.ToString(System.Globalization.CultureInfo.InvariantCulture);
}
