extern alias BackendApi;

using System.Collections.Concurrent;
using System.Data.Common;
using BookKiosk.Application.DTOs.Books;
using BookKiosk.Application.DTOs.Common;
using BookKiosk.Application.DTOs.Inventory;
using BookKiosk.Application.Services;
using BookKiosk.Domain.Entities;
using BookKiosk.Domain.Enums;
using BookKiosk.Infrastructure.Repositories;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using AreasController = BackendApi::BookKiosk.API.Controllers.AreasController;
using CategoriesController = BackendApi::BookKiosk.API.Controllers.CategoriesController;

namespace BookKiosk.Tests.Backend;

public sealed class CatalogConcurrencySqlAcceptanceTests(
    DisposableSqlQa db,
    Xunit.Abstractions.ITestOutputHelper output) : IClassFixture<DisposableSqlQa>
{
    [SqlQaFact]
    public async Task Catalog_update_and_stock_adjust_are_serializable_recoverable_and_never_overwrite_inventory()
    {
        int bookId, categoryId;
        await using (var setup = db.Context())
        {
            var category = new Category { Name = "Book race " + Guid.NewGuid().ToString("N"), IsActive = true };
            var book = new Book
            {
                Barcode = Guid.NewGuid().ToString("N"), Title = "Before", Author = "QA",
                Category = category, StockQuantity = 10, ReservedQuantity = 0,
                CostPrice = 10, SellingPrice = 20, IsActive = true
            };
            setup.Books.Add(book);
            await setup.SaveChangesAsync();
            bookId = book.BookId;
            categoryId = category.CategoryId;
        }

        var gate = new BeforeSelectGate("[Books]", 2);
        await using var catalogContext = db.Context(gate);
        await using var stockContext = db.Context(gate);
        var catalog = Capture(async () => await new BookRepository(catalogContext).UpdateAsync(new Book
        {
            BookId = bookId, Title = "After", Author = "QA", CategoryId = categoryId,
            StockQuantity = 999, CostPrice = 10, SellingPrice = 20, IsActive = true
        }));
        var stock = Capture(async () => await new InventoryService(
            new UnitOfWork(stockContext), new InventoryRepository(stockContext))
            .AdjustStockAsync(new AdjustStockDto { BookId = bookId, ActualQuantity = 15 }, 1));
        var first = await Task.WhenAll(catalog, stock);
        Assert.Contains(first, outcome => outcome.Success);
        AssertExpectedFailures("book-update-vs-stock-adjust", first);

        await using (var check = db.Context())
        {
            var persisted = await check.Books.AsNoTracking().SingleAsync(b => b.BookId == bookId);
            Assert.Equal(first[1].Success ? 15 : 10, persisted.StockQuantity);
            Assert.Equal(first[0].Success ? "After" : "Before", persisted.Title);
            Assert.Equal(0, persisted.ReservedQuantity);
        }

        if (!first[1].Success)
        {
            await using var retry = db.Context();
            Assert.True(await new InventoryService(new UnitOfWork(retry), new InventoryRepository(retry))
                .AdjustStockAsync(new AdjustStockDto { BookId = bookId, ActualQuantity = 15 }, 1));
        }
        if (!first[0].Success)
        {
            await using var retry = db.Context();
            await new BookRepository(retry).UpdateAsync(new Book
            {
                BookId = bookId, Title = "After", Author = "QA", CategoryId = categoryId,
                StockQuantity = 999, CostPrice = 10, SellingPrice = 20, IsActive = true
            });
        }
        await using var final = db.Context();
        var recovered = await final.Books.AsNoTracking().SingleAsync(b => b.BookId == bookId);
        Assert.Equal("After", recovered.Title);
        Assert.Equal(15, recovered.StockQuantity);
    }

    [SqlQaFact]
    public async Task Supplier_deactivation_and_receipt_creation_serialize_without_partial_stock_or_receipt()
    {
        int supplierId, bookId, userId;
        await using (var setup = db.Context())
        {
            var supplier = new Supplier { Name = "Supplier race", PhoneNumber = "0900000000", IsActive = true };
            var user = new User
            {
                Username = "supplier_race", FullName = "QA", Role = UserRole.Admin, IsActive = true,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword("Password1", 4)
            };
            var book = new Book
            {
                Barcode = Guid.NewGuid().ToString("N"), Title = "Receipt race", Author = "QA",
                Category = new Category { Name = "Receipt category", IsActive = true },
                StockQuantity = 10, CostPrice = 10, SellingPrice = 20, IsActive = true
            };
            setup.AddRange(supplier, user, book);
            await setup.SaveChangesAsync();
            supplierId = supplier.SupplierId; bookId = book.BookId; userId = user.UserId;
        }

        var gate = new BeforeSelectGate("[Suppliers]", 2);
        await using var statusContext = db.Context(gate);
        await using var receiptContext = db.Context(gate);
        var status = Capture(async () => await new SupplierService(
            new SupplierRepository(statusContext), new UnitOfWork(statusContext)).SetStatusAsync(supplierId, false));
        var receipt = Capture(async () => await new InventoryService(
            new UnitOfWork(receiptContext), new InventoryRepository(receiptContext)).CreateReceiptAsync(
                new CreateImportReceiptDto
                {
                    SupplierId = supplierId,
                    Items = [new CreateImportReceiptItemDto { BookId = bookId, Quantity = 3, CostPrice = 12 }]
                }, userId));
        var raced = await Task.WhenAll(status, receipt);
        Assert.Contains(raced, outcome => outcome.Success);
        AssertExpectedFailures("supplier-patch-vs-create-receipt", raced);

        await using (var check = db.Context())
        {
            var receiptCount = await check.ImportReceipts.CountAsync(r => r.SupplierId == supplierId);
            var stock = await check.Books.Where(b => b.BookId == bookId).Select(b => b.StockQuantity).SingleAsync();
            Assert.Equal(raced[1].Success ? 1 : 0, receiptCount);
            Assert.Equal(raced[1].Success ? 13 : 10, stock);
        }

        await using (var deactivate = db.Context())
            await new SupplierService(new SupplierRepository(deactivate), new UnitOfWork(deactivate))
                .SetStatusAsync(supplierId, false);
        await using (var blocked = db.Context())
        {
            var before = await blocked.ImportReceipts.CountAsync(r => r.SupplierId == supplierId);
            await Assert.ThrowsAsync<InvalidOperationException>(() => new InventoryService(
                new UnitOfWork(blocked), new InventoryRepository(blocked)).CreateReceiptAsync(
                    new CreateImportReceiptDto
                    {
                        SupplierId = supplierId,
                        Items = [new CreateImportReceiptItemDto { BookId = bookId, Quantity = 1, CostPrice = 12 }]
                    }, userId));
            blocked.ChangeTracker.Clear();
            Assert.Equal(before, await blocked.ImportReceipts.CountAsync(r => r.SupplierId == supplierId));
        }
    }

    [SqlQaTheory]
    [InlineData("put", "legacy")]
    [InlineData("put", "create")]
    [InlineData("patch", "legacy")]
    [InlineData("patch", "create")]
    [InlineData("delete", "legacy")]
    [InlineData("delete", "create")]
    public async Task Every_supplier_deactivation_and_receipt_path_is_serializable_and_recoverable(
        string mutationPath,
        string receiptPath)
    {
        int supplierId, bookId, userId;
        await using (var setup = db.Context())
        {
            var suffix = Guid.NewGuid().ToString("N")[..10];
            var supplier = new Supplier { Name = "Supplier " + suffix, PhoneNumber = "0900000000", IsActive = true };
            var user = new User
            {
                Username = "supplier_" + suffix, FullName = "QA", Role = UserRole.Admin, IsActive = true,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword("Password1", 4)
            };
            var book = new Book
            {
                Barcode = Guid.NewGuid().ToString("N"), Title = "Receipt " + suffix, Author = "QA",
                Category = new Category { Name = "Category " + suffix, IsActive = true },
                StockQuantity = 10, CostPrice = 10, SellingPrice = 20, IsActive = true
            };
            setup.AddRange(supplier, user, book);
            await setup.SaveChangesAsync();
            supplierId = supplier.SupplierId; bookId = book.BookId; userId = user.UserId;
        }

        var gate = new BeforeSelectGate("[Suppliers]", 2);
        await using var mutationContext = db.Context(gate);
        await using var receiptContext = db.Context(gate);
        var mutation = Capture(() => DeactivateSupplier(mutationPath, mutationContext, supplierId));
        var receipt = Capture(() => CreateReceipt(receiptPath, receiptContext, supplierId, bookId, userId));
        var outcomes = await Task.WhenAll(mutation, receipt);

        Assert.Contains(outcomes, outcome => outcome.Success);
        AssertExpectedFailures($"supplier-{mutationPath}-vs-{receiptPath}", outcomes);

        await using (var check = db.Context())
        {
            var receipts = await check.ImportReceipts
                .Where(item => item.SupplierId == supplierId)
                .Select(item => new { DetailCount = item.ImportReceiptDetails.Count })
                .ToListAsync();
            var stock = await check.Books.Where(item => item.BookId == bookId)
                .Select(item => item.StockQuantity).SingleAsync();
            Assert.Equal(outcomes[1].Success ? 1 : 0, receipts.Count);
            Assert.All(receipts, item => Assert.Equal(1, item.DetailCount));
            Assert.Equal(outcomes[1].Success ? 13 : 10, stock);
        }

        if (!outcomes[0].Success)
        {
            await using var retry = db.Context();
            await DeactivateSupplier(mutationPath, retry, supplierId);
        }

        if (!outcomes[1].Success)
        {
            await using (var reactivate = db.Context())
                await new SupplierService(new SupplierRepository(reactivate), new UnitOfWork(reactivate))
                    .SetStatusAsync(supplierId, true);
            await using var retry = db.Context();
            await CreateReceipt(receiptPath, retry, supplierId, bookId, userId);
        }
    }

    [SqlQaFact]
    public async Task Category_and_area_deactivation_races_never_leave_active_books_on_inactive_placement()
    {
        await VerifyPlacementRace(isCategory: true);
        await VerifyPlacementRace(isCategory: false);
    }

    private async Task VerifyPlacementRace(bool isCategory)
    {
        int categoryId, areaId;
        await using (var setup = db.Context())
        {
            var category = new Category { Name = "Placement category " + Guid.NewGuid().ToString("N"), IsActive = true };
            var area = new Area { Name = "Placement area " + Guid.NewGuid().ToString("N"), IsActive = true };
            setup.AddRange(category, area);
            await setup.SaveChangesAsync();
            categoryId = category.CategoryId; areaId = area.AreaId;
        }

        var gate = new BeforeSelectGate(isCategory ? "[Categories]" : "[Areas]", 2);
        await using var statusContext = db.Context(gate);
        await using var bookContext = db.Context(gate);
        var deactivate = Capture(async () =>
        {
            IActionResult result = isCategory
                ? await new CategoriesController(statusContext).SetStatus(categoryId, new CatalogStatusRequestDto { IsActive = false })
                : await new AreasController(statusContext).SetStatus(areaId, new CatalogStatusRequestDto { IsActive = false });
            if (result is not OkObjectResult) throw new InvalidOperationException("Placement deactivation was rejected.");
        });
        var create = Capture(async () => await new BookRepository(bookContext).AddAsync(new Book
        {
            Barcode = Guid.NewGuid().ToString("N"), Title = "Placement race", Author = "QA",
            CategoryId = categoryId, AreaId = areaId, StockQuantity = 1, SellingPrice = 1, IsActive = true
        }));
        var outcomes = await Task.WhenAll(deactivate, create);
        Assert.Single(outcomes, outcome => outcome.Success);
        AssertExpectedFailures(isCategory ? "category-deactivate-vs-book-create" : "area-deactivate-vs-book-create", outcomes);

        await using var check = db.Context();
        var categoryActive = await check.Categories.Where(c => c.CategoryId == categoryId).Select(c => c.IsActive).SingleAsync();
        var areaActive = await check.Areas.Where(a => a.AreaId == areaId).Select(a => a.IsActive).SingleAsync();
        var activeBook = await check.Books.AnyAsync(b => b.CategoryId == categoryId && b.AreaId == areaId && b.IsActive);
        Assert.False(activeBook && (!categoryActive || !areaActive));
    }

    private void AssertExpectedFailures(
        string scenario,
        IEnumerable<(bool Success, Exception? Error)> outcomes)
    {
        foreach (var (success, error) in outcomes)
        {
            output.WriteLine($"{scenario}: success={success}; error={error?.GetBaseException().GetType().Name}; message={error?.GetBaseException().Message}");
            if (success) continue;

            Assert.NotNull(error);
            var root = error.GetBaseException();
            Assert.True(
                root is InvalidOperationException or DbException or DbUpdateException,
                $"Unexpected race failure for {scenario}: {root.GetType().FullName}: {root.Message}");
        }
    }

    private static async Task<(bool Success, Exception? Error)> Capture(Func<Task> action)
    {
        try { await action(); return (true, null); }
        catch (Exception error) { return (false, error); }
    }

    private static async Task DeactivateSupplier(
        string path,
        BookKiosk.Infrastructure.Data.ApplicationDbContext context,
        int supplierId)
    {
        var service = new SupplierService(new SupplierRepository(context), new UnitOfWork(context));
        switch (path)
        {
            case "put":
                await service.UpdateSupplierAsync(supplierId, new UpdateSupplierDto
                {
                    Name = "Supplier updated", PhoneNumber = "0900000000", IsActive = false
                });
                break;
            case "patch":
                await service.SetStatusAsync(supplierId, false);
                break;
            case "delete":
                await service.DeleteSupplierAsync(supplierId);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(path));
        }
    }

    private static async Task CreateReceipt(
        string path,
        BookKiosk.Infrastructure.Data.ApplicationDbContext context,
        int supplierId,
        int bookId,
        int userId)
    {
        var service = new InventoryService(new UnitOfWork(context), new InventoryRepository(context));
        if (path == "legacy")
        {
            var result = await service.ImportStockAsync(new ImportReceipt
            {
                SupplierId = supplierId,
                UserId = userId,
                ImportReceiptDetails =
                [
                    new ImportReceiptDetail { BookId = bookId, Quantity = 3, CostPrice = 12 }
                ]
            });
            if (!result.Success) throw new InvalidOperationException(result.Message);
            return;
        }

        if (path == "create")
        {
            await service.CreateReceiptAsync(new CreateImportReceiptDto
            {
                SupplierId = supplierId,
                Items = [new CreateImportReceiptItemDto { BookId = bookId, Quantity = 3, CostPrice = 12 }]
            }, userId);
            return;
        }

        throw new ArgumentOutOfRangeException(nameof(path));
    }

    private sealed class BeforeSelectGate(string table, int participants) : DbCommandInterceptor
    {
        private readonly TaskCompletionSource ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly ConcurrentDictionary<Guid, byte> contexts = [];

        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("SELECT", StringComparison.Ordinal) &&
                command.CommandText.Contains(table, StringComparison.Ordinal) &&
                contexts.TryAdd(eventData.Context!.ContextId.InstanceId, 0))
            {
                if (contexts.Count >= participants) ready.TrySetResult();
                await ready.Task.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);
            }
            return result;
        }
    }
}
