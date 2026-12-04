using BookKiosk.Application.Exceptions;
using BookKiosk.Application.Services;
using BookKiosk.Domain.Entities;
using BookKiosk.Infrastructure.Data;
using BookKiosk.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace BookKiosk.Tests.Backend;

public sealed class CatalogSoftDeleteContractTests
{
    [Fact]
    public async Task Book_deactivation_rejects_reserved_stock_and_restore_rejects_inactive_placement()
    {
        await using var db = CreateContext();
        var category = new Category { Name = "C", IsActive = true };
        var area = new Area { Name = "A", IsActive = true };
        db.AddRange(category, area);
        await db.SaveChangesAsync();
        var book = new Book
        {
            Barcode = "B-1", Title = "Book", Author = "Author", CategoryId = category.CategoryId,
            AreaId = area.AreaId, StockQuantity = 2, ReservedQuantity = 1, IsActive = true
        };
        db.Books.Add(book);
        await db.SaveChangesAsync();
        var repository = new BookRepository(db);

        await Assert.ThrowsAsync<ConflictException>(() => repository.SetStatusAsync(book.BookId, false));
        Assert.True((await db.Books.AsNoTracking().SingleAsync()).IsActive);

        book.ReservedQuantity = 0;
        book.IsActive = false;
        area.IsActive = false;
        await db.SaveChangesAsync();
        await Assert.ThrowsAsync<ConflictException>(() => repository.SetStatusAsync(book.BookId, true));
        Assert.False((await db.Books.AsNoTracking().SingleAsync()).IsActive);
    }

    [Fact]
    public async Task Supplier_delete_is_always_soft_and_idempotent()
    {
        await using var db = CreateContext();
        var supplier = new Supplier { Name = "Supplier", PhoneNumber = "0900000000", IsActive = true };
        db.Suppliers.Add(supplier);
        await db.SaveChangesAsync();
        var service = new SupplierService(new SupplierRepository(db), new UnitOfWork(db));

        Assert.True(await service.DeleteSupplierAsync(supplier.SupplierId));
        Assert.True(await service.DeleteSupplierAsync(supplier.SupplierId));
        var persisted = await db.Suppliers.AsNoTracking().SingleAsync();
        Assert.False(persisted.IsActive);
    }

    [Theory]
    [InlineData(0, 0, 1, 10)]
    [InlineData(2, 100, 2, 10)]
    public void Cms_pagination_is_normalized_to_ten(int page, int pageSize, int expectedPage, int expectedSize)
    {
        var filter = new BookKiosk.Application.DTOs.Common.BookManagementFilterDto { Page = page, PageSize = pageSize };
        Assert.Equal((expectedPage, expectedSize), filter.NormalizePagination());
    }

    private static ApplicationDbContext CreateContext() => new(new DbContextOptionsBuilder<ApplicationDbContext>()
        .UseInMemoryDatabase($"catalog-contract-{Guid.NewGuid():N}").Options);
}
