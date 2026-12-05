using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BookKiosk.Domain.Entities;
using BookKiosk.Domain.Enums;
using FluentAssertions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace BookKiosk.Tests.Backend;

public sealed class CatalogStatusHttpSqlAcceptanceTests(DisposableSqlQa db) : IClassFixture<DisposableSqlQa>
{
    [SqlQaFact]
    public async Task Manager_legacy_delete_is_forbidden_and_supplier_status_remains_active()
    {
        int managerId, supplierId;
        var marker = Guid.NewGuid().ToString("N")[..10];
        await using (var setup = db.Context())
        {
            var manager = User($"manager_delete_{marker}", UserRole.Manager);
            var supplier = new Supplier
            {
                Name = $"QA protected supplier {marker}",
                PhoneNumber = "0912345678",
                IsActive = true
            };
            setup.AddRange(manager, supplier);
            await setup.SaveChangesAsync();
            managerId = manager.UserId;
            supplierId = supplier.SupplierId;
        }

        using var host = new BooksApiTestHost(db.ConnectionString);
        using var managerClient = host.Client("Manager", managerId.ToString());
        using var response = await managerClient.DeleteAsync($"/api/suppliers/{supplierId}");
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        await using var verify = db.Context();
        (await verify.Suppliers.AsNoTracking().SingleAsync(x => x.SupplierId == supplierId))
            .IsActive.Should().BeTrue();

        await verify.DisposeAsync();
        managerClient.Dispose();
        host.Dispose();
        SqlConnection.ClearAllPools();
    }

    [SqlQaFact]
    public async Task Actual_http_status_lifecycle_and_read_policies_persist_in_disposable_sql()
    {
        int adminId, managerId, staffId, bookId, categoryId, areaId, supplierId, conflictCategoryId;
        var marker = Guid.NewGuid().ToString("N")[..10];
        await using (var setup = db.Context())
        {
            var admin = User($"admin_{marker}", UserRole.Admin);
            var manager = User($"manager_{marker}", UserRole.Manager);
            var staff = User($"staff_{marker}", UserRole.Staff);
            var category = new Category { Name = $"QA category {marker}", IsActive = true };
            var area = new Area { Name = $"QA area {marker}", IsActive = true };
            var supplier = new Supplier { Name = $"QA supplier {marker}", PhoneNumber = "0912345678", IsActive = true };
            var bookCategory = new Category { Name = $"QA book category {marker}", IsActive = true };
            var bookArea = new Area { Name = $"QA book area {marker}", IsActive = true };
            var book = new Book
            {
                Barcode = $"QA-{marker}", Title = $"QA book {marker}", Author = "QA",
                Category = bookCategory, Area = bookArea, StockQuantity = 10, ReservedQuantity = 0,
                CostPrice = 1000, SellingPrice = 2000, IsActive = true
            };
            var conflictCategory = new Category { Name = $"QA conflict {marker}", IsActive = true };
            var conflictBook = new Book
            {
                Barcode = $"QA-C-{marker}", Title = $"QA conflict book {marker}", Author = "QA",
                Category = conflictCategory, StockQuantity = 1, CostPrice = 1000, SellingPrice = 2000, IsActive = true
            };
            var now = DateTime.UtcNow;
            for (var i = 1; i <= 15; i++)
                setup.Promotions.Add(new Promotion
                {
                    Name = $"QA active promo {marker} {i:00}", PromotionType = PromotionType.OrderDiscount,
                    StartDate = now.AddDays(-1), EndDate = now.AddDays(1), IsActive = true
                });
            setup.Promotions.Add(new Promotion
            {
                Name = $"QA inactive promo {marker}", PromotionType = PromotionType.OrderDiscount,
                StartDate = now.AddDays(-1), EndDate = now.AddDays(1), IsActive = false
            });
            setup.AddRange(admin, manager, staff, category, area, supplier, book, conflictBook);
            await setup.SaveChangesAsync();
            adminId = admin.UserId; managerId = manager.UserId; staffId = staff.UserId;
            bookId = book.BookId; categoryId = category.CategoryId; areaId = area.AreaId;
            supplierId = supplier.SupplierId; conflictCategoryId = conflictCategory.CategoryId;
        }

        using var host = new BooksApiTestHost(db.ConnectionString);
        using var adminClient = host.Client("Admin", adminId.ToString());
        using var managerClient = host.Client("Manager", managerId.ToString());
        using var staffClient = host.Client("Staff", staffId.ToString());

        await AssertLifecycle(adminClient, "/api/books", bookId, "books", "bookId", marker);
        await AssertLifecycle(adminClient, "/api/categories", categoryId, "categories", "id", marker,
            "/api/categories", "categoryId");
        await AssertLifecycle(adminClient, "/api/areas", areaId, "areas", "id", marker,
            "/api/areas", "areaId");
        await AssertLifecycle(adminClient, "/api/suppliers", supplierId, "suppliers", "supplierId", marker,
            "/api/suppliers", "supplierId");

        (await managerClient.GetAsync($"/api/management/search/suppliers?keyword={marker}&page=1&pageSize=10"))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        (await staffClient.GetAsync($"/api/management/search/suppliers?keyword={marker}&page=1&pageSize=10"))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await managerClient.PatchAsJsonAsync($"/api/suppliers/{supplierId}/status", new { isActive = false }))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);

        int managerSupplierId;
        using (var managerCreate = await managerClient.PostAsJsonAsync("/api/suppliers", new
        {
            name = $"QA manager supplier {marker}", phoneNumber = "0934567890", isActive = false
        }))
        {
            managerCreate.StatusCode.Should().Be(HttpStatusCode.OK);
            using var json = JsonDocument.Parse(await managerCreate.Content.ReadAsStringAsync());
            var data = json.RootElement.GetProperty("data");
            managerSupplierId = data.GetProperty("supplierId").GetInt32();
            data.GetProperty("isActive").GetBoolean().Should().BeTrue();
        }
        await AssertSqlStatus("suppliers", managerSupplierId, true);
        using (var managerList = await managerClient.GetAsync(
                   $"/api/management/search/suppliers?keyword=manager%20supplier%20{marker}&page=1&pageSize=10"))
        {
            managerList.StatusCode.Should().Be(HttpStatusCode.OK);
            using var json = JsonDocument.Parse(await managerList.Content.ReadAsStringAsync());
            json.RootElement.GetProperty("data").GetProperty("items").EnumerateArray()
                .Should().Contain(item => item.GetProperty("supplierId").GetInt32() == managerSupplierId);
        }
        using (var managerEdit = await managerClient.PutAsJsonAsync($"/api/suppliers/{managerSupplierId}", new
        {
            name = $"QA supplier edited {marker}", phoneNumber = "0912345678", isActive = false
        }))
            managerEdit.StatusCode.Should().Be(HttpStatusCode.OK);
        await AssertSqlStatus("suppliers", managerSupplierId, true);
        (await managerClient.PatchAsJsonAsync($"/api/suppliers/{managerSupplierId}/status", new { isActive = false }))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);

        using (var page = await managerClient.GetAsync($"/api/management/search/promotions/active?keyword={marker}&status=4&page=2&pageSize=10"))
        {
            page.StatusCode.Should().Be(HttpStatusCode.OK);
            using var json = JsonDocument.Parse(await page.Content.ReadAsStringAsync());
            var data = json.RootElement.GetProperty("data");
            data.GetProperty("totalCount").GetInt32().Should().Be(15);
            data.GetProperty("page").GetInt32().Should().Be(2);
            data.GetProperty("pageSize").GetInt32().Should().Be(10);
            data.GetProperty("items").GetArrayLength().Should().Be(5);
            data.GetProperty("items").EnumerateArray().Should().OnlyContain(item => item.GetProperty("isActive").GetBoolean());
        }
        (await staffClient.GetAsync($"/api/management/search/promotions/active?keyword={marker}&page=1&pageSize=10"))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        (await adminClient.GetAsync($"/api/management/search/promotions/active?keyword={marker}&page=1&pageSize=10"))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);

        using (var conflict = await adminClient.PatchAsJsonAsync($"/api/categories/{conflictCategoryId}/status", new { isActive = false }))
        {
            conflict.StatusCode.Should().Be(HttpStatusCode.Conflict);
            (await conflict.Content.ReadAsStringAsync()).Should().Contain("CATEGORY_IN_USE");
        }
        await using var verify = db.Context();
        (await verify.Categories.AsNoTracking().SingleAsync(x => x.CategoryId == conflictCategoryId)).IsActive.Should().BeTrue();

        // Release TestServer and every SQL scope before the class fixture drops its disposable database.
        await verify.DisposeAsync();
        staffClient.Dispose();
        managerClient.Dispose();
        adminClient.Dispose();
        host.Dispose();
        SqlConnection.ClearAllPools();
    }

    private async Task AssertLifecycle(
        HttpClient client, string route, int id, string searchResource, string idProperty, string keyword,
        string? activeLookupRoute = null, string? activeLookupIdProperty = null)
    {
        (await client.PatchAsJsonAsync($"{route}/{id}/status", new { isActive = false }))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        // Same-state mutation must remain idempotent.
        (await client.PatchAsJsonAsync($"{route}/{id}/status", new { isActive = false }))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        await AssertSqlStatus(searchResource, id, false);

        using (var inactive = await client.GetAsync($"/api/management/search/{searchResource}?keyword={keyword}&isActive=false&page=1&pageSize=10"))
        {
            inactive.StatusCode.Should().Be(HttpStatusCode.OK);
            using var json = JsonDocument.Parse(await inactive.Content.ReadAsStringAsync());
            json.RootElement.GetProperty("data").GetProperty("items").EnumerateArray()
                .Should().Contain(item => item.GetProperty(idProperty).GetInt32() == id);
        }

        if (activeLookupRoute != null && activeLookupIdProperty != null)
        {
            using var lookup = await client.GetAsync(activeLookupRoute);
            lookup.StatusCode.Should().Be(HttpStatusCode.OK);
            using var json = JsonDocument.Parse(await lookup.Content.ReadAsStringAsync());
            json.RootElement.GetProperty("data").EnumerateArray()
                .Should().NotContain(item => item.GetProperty(activeLookupIdProperty).GetInt32() == id);
        }

        (await client.PatchAsJsonAsync($"{route}/{id}/status", new { isActive = true }))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        await AssertSqlStatus(searchResource, id, true);
    }

    private async Task AssertSqlStatus(string resource, int id, bool expected)
    {
        await using var context = db.Context();
        var actual = resource switch
        {
            "books" => await context.Books.AsNoTracking().Where(x => x.BookId == id).Select(x => x.IsActive).SingleAsync(),
            "categories" => await context.Categories.AsNoTracking().Where(x => x.CategoryId == id).Select(x => x.IsActive).SingleAsync(),
            "areas" => await context.Areas.AsNoTracking().Where(x => x.AreaId == id).Select(x => x.IsActive).SingleAsync(),
            "suppliers" => await context.Suppliers.AsNoTracking().Where(x => x.SupplierId == id).Select(x => x.IsActive).SingleAsync(),
            _ => throw new ArgumentOutOfRangeException(nameof(resource))
        };
        actual.Should().Be(expected);
    }

    private static User User(string username, UserRole role) => new()
    {
        Username = username, PasswordHash = "not-used", FullName = username,
        Role = role, IsActive = true
    };
}
