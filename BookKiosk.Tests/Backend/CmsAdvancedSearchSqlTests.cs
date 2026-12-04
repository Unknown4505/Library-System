using BookKiosk.Application.DTOs.Search;
using BookKiosk.Domain.Entities;
using BookKiosk.Domain.Enums;
using BookKiosk.Infrastructure.Repositories;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace BookKiosk.Tests.Backend;

public sealed class CmsAdvancedSearchSqlTests(DisposableSqlQa db) : IClassFixture<DisposableSqlQa>
{
    [SqlQaFact]
    public async Task Book_management_filters_before_count_and_returns_stable_ten_ten_ten_five_pages()
    {
        await using var context = db.Context();
        var marker = "adv_" + Guid.NewGuid().ToString("N");
        var category = new Category { Name = marker + " category" };
        var area = new Area { Name = marker + " area" };
        context.Categories.Add(category); context.Areas.Add(area);
        for (var index = 1; index <= 35; index++)
        {
            context.Books.Add(new Book
            {
                Title = $"{marker} book {index:D2}", Author = "QA", Barcode = marker + index.ToString("D3"),
                Publisher = "QA Publisher", SellingPrice = 10000 + index, CostPrice = 5000,
                StockQuantity = index % 3 == 0 ? 0 : 10, ReservedQuantity = index % 3 == 0 ? 0 : 2,
                IsActive = true, Category = category, Area = area
            });
        }
        context.Books.Add(new Book { Title = marker + " inactive", Author = "QA", Barcode = marker + "inactive", SellingPrice = 10000, StockQuantity = 10, IsActive = false, Category = category, Area = area });
        await context.SaveChangesAsync();

        var repository = new CmsSearchRepository(context);
        var pages = new List<int>(); var ids = new List<int>();
        for (var page = 1; page <= 4; page++)
        {
            var result = await repository.BooksAsync(new BookManagementSearchFilter
            {
                Keyword = marker, CategoryId = category.CategoryId, AreaId = area.AreaId,
                IsActive = true, Page = page, PageSize = 10, Sort = "title"
            });
            result.TotalCount.Should().Be(35);
            pages.Add(result.Items.Count); ids.AddRange(result.Items.Select(item => item.BookId));
        }

        pages.Should().Equal(10, 10, 10, 5);
        ids.Should().OnlyHaveUniqueItems();
        ids.Should().HaveCount(35);
    }

    [SqlQaFact]
    public async Task Book_management_combines_area_price_and_available_stock_filters()
    {
        await using var context = db.Context();
        var marker = "combined_" + Guid.NewGuid().ToString("N");
        var category = new Category { Name = marker + " category" };
        var area = new Area { Name = marker + " area" };
        context.Books.AddRange(
            new Book { Title = marker + " match", Author = "QA", Barcode = marker + "1", SellingPrice = 150000, CostPrice = 100000, StockQuantity = 10, ReservedQuantity = 2, IsActive = true, Category = category, Area = area },
            new Book { Title = marker + " wrong price", Author = "QA", Barcode = marker + "2", SellingPrice = 300000, CostPrice = 100000, StockQuantity = 10, IsActive = true, Category = category, Area = area },
            new Book { Title = marker + " unavailable", Author = "QA", Barcode = marker + "3", SellingPrice = 150000, CostPrice = 100000, StockQuantity = 2, ReservedQuantity = 2, IsActive = true, Category = category, Area = area });
        await context.SaveChangesAsync();

        var result = await new CmsSearchRepository(context).BooksAsync(new BookManagementSearchFilter
        {
            Keyword = marker, AreaId = area.AreaId, SellingPriceMin = 100000,
            SellingPriceMax = 200000, StockStatus = BookStockStatus.Available, Page = 1, PageSize = 10
        });

        result.TotalCount.Should().Be(1);
        result.Items.Single().Title.Should().Be(marker + " match");
    }

    [SqlQaFact]
    public async Task Management_http_uses_real_binding_jwt_and_current_database_role()
    {
        int adminId;
        int staffId;
        await using (var context = db.Context())
        {
            var marker = Guid.NewGuid().ToString("N");
            var adminUser = new User
            {
                Username = "search_admin_" + marker,
                PasswordHash = "not-used",
                FullName = "Search Admin",
                Role = UserRole.Admin,
                IsActive = true
            };
            var staffUser = new User
            {
                Username = "search_staff_" + marker,
                PasswordHash = "not-used",
                FullName = "Search Staff",
                Role = UserRole.Staff,
                IsActive = true
            };
            context.Users.AddRange(adminUser, staffUser);
            await context.SaveChangesAsync();
            adminId = adminUser.UserId;
            staffId = staffUser.UserId;
        }

        using var host = new BooksApiTestHost(db.ConnectionString);
        using var anonymous = host.Client();
        (await anonymous.GetAsync("/api/management/search/books")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        using var staff = host.Client("Staff", staffId.ToString());
        (await staff.GetAsync("/api/management/search/books")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // JWT claims Admin, but the current role in SQL is Staff: the active-account filter must fail closed.
        using var staleAdminToken = host.Client("Admin", staffId.ToString());
        (await staleAdminToken.GetAsync("/api/management/search/books")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        using var admin = host.Client("Admin", adminId.ToString());
        (await admin.GetAsync("/api/management/search/books?sellingPriceMin=1000&sellingPriceMax=2000"))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        (await admin.GetAsync("/api/management/search/members?registrationFrom=2026-12-01&registrationTo=2026-12-03"))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        (await admin.GetAsync("/api/management/search/books?sellingPriceMin=1000.5"))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await admin.GetAsync("/api/management/search/books?sellingPriceMin=not-money"))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await admin.GetAsync("/api/management/search/members?registrationFrom=2026-12-04&registrationTo=2026-12-03"))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [SqlQaFact]
    public async Task Salary_me_ignores_foreign_employee_and_draft_status_filters()
    {
        int actorId;
        int otherEmployeeId;
        await using (var context = db.Context())
        {
            var marker = Guid.NewGuid().ToString("N");
            var actor = new User { Username = "salary_actor_" + marker, PasswordHash = "not-used", FullName = "Actor", Role = UserRole.Manager, IsActive = true };
            var other = new User { Username = "salary_other_" + marker, PasswordHash = "not-used", FullName = "Other", Role = UserRole.Manager, IsActive = true };
            var actorEmployee = new Employee { EmployeeCode = "ACT-" + marker[..8], FullName = "Actor Employee", Position = "Manager", User = actor };
            var otherEmployee = new Employee { EmployeeCode = "OTH-" + marker[..8], FullName = "Other Employee", Position = "Manager", User = other };
            context.Employees.AddRange(actorEmployee, otherEmployee);
            context.SalaryPayments.AddRange(
                new SalaryPayment { Employee = actorEmployee, PayMonth = 10, PayYear = 2026, BaseSalarySnapshot = 1000000, NetSalary = 1000000, Status = SalaryPaymentStatus.Paid, PaidAt = DateTime.UtcNow },
                new SalaryPayment { Employee = actorEmployee, PayMonth = 11, PayYear = 2026, BaseSalarySnapshot = 2000000, NetSalary = 2000000, Status = SalaryPaymentStatus.Draft },
                new SalaryPayment { Employee = otherEmployee, PayMonth = 10, PayYear = 2026, BaseSalarySnapshot = 3000000, NetSalary = 3000000, Status = SalaryPaymentStatus.Paid, PaidAt = DateTime.UtcNow });
            await context.SaveChangesAsync();
            actorId = actor.UserId;
            otherEmployeeId = otherEmployee.EmployeeId;
        }

        using var host = new BooksApiTestHost(db.ConnectionString);
        using var client = host.Client("Manager", actorId.ToString());
        using var response = await client.GetAsync($"/api/management/search/salary/me?employeeId={otherEmployeeId}&status=1&pageSize=100");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var data = json.RootElement.GetProperty("data");
        data.GetProperty("totalCount").GetInt32().Should().Be(1);
        var item = data.GetProperty("items").EnumerateArray().Single();
        item.GetProperty("netSalary").GetDecimal().Should().Be(1000000);
        item.GetProperty("status").GetInt32().Should().Be((int)SalaryPaymentStatus.Paid);
    }

    [SqlQaFact]
    public async Task Every_management_repository_query_shape_executes_on_sql_server()
    {
        await using var context = db.Context();
        var repository = new CmsSearchRepository(context);

        await repository.BooksAsync(new());
        await repository.MembersAsync(new());
        await repository.ReceiptsAsync(new());
        await repository.StockAsync(new());
        await repository.PromotionsAsync(new());
        await repository.RedemptionsAsync(int.MaxValue, new());
        await repository.PointHistoryAsync(int.MaxValue, new());
        await repository.CategoriesAsync(new());
        await repository.AreasAsync(new());
        await repository.SuppliersAsync(new());
        await repository.WorkShiftsAsync(new());
        await repository.SalaryAsync(new());
    }

    [SqlQaFact]
    public async Task Book_page_uses_one_count_and_one_bounded_page_command()
    {
        var capture = new CommandCaptureInterceptor();
        await using var context = db.Context(capture);
        var result = await new CmsSearchRepository(context).BooksAsync(new BookManagementSearchFilter
        {
            Page = 2,
            PageSize = 10,
            Sort = "title"
        });

        capture.Commands.Should().HaveCount(2);
        capture.Commands.Should().Contain(command => command.Contains("COUNT", StringComparison.OrdinalIgnoreCase));
        capture.Commands.Should().Contain(command =>
            command.Contains("OFFSET", StringComparison.OrdinalIgnoreCase) &&
            command.Contains("FETCH NEXT", StringComparison.OrdinalIgnoreCase));
        result.Items.Count.Should().BeLessThanOrEqualTo(10);
    }

    [SqlQaFact]
    public async Task Public_catalog_omits_cost_price_while_admin_management_keeps_it()
    {
        int adminId;
        string barcode;
        await using (var context = db.Context())
        {
            var marker = Guid.NewGuid().ToString("N");
            var admin = new User { Username = "cost_admin_" + marker, PasswordHash = "not-used", FullName = "Cost Admin", Role = UserRole.Admin, IsActive = true };
            var book = new Book
            {
                Barcode = marker,
                Title = "Cost privacy " + marker,
                Author = "QA",
                SellingPrice = 200000,
                CostPrice = 123456,
                StockQuantity = 5,
                IsActive = true,
                Category = new Category { Name = "Cost category " + marker }
            };
            context.AddRange(admin, book);
            await context.SaveChangesAsync();
            adminId = admin.UserId;
            barcode = book.Barcode;
        }

        using var host = new BooksApiTestHost(db.ConnectionString);
        using var anonymous = host.Client();
        var publicPage = await anonymous.GetStringAsync($"/api/books?keyword={barcode}");
        var publicBarcode = await anonymous.GetStringAsync($"/api/books/barcode/{barcode}");
        publicPage.ToLowerInvariant().Should().NotContain("costprice");
        publicBarcode.ToLowerInvariant().Should().NotContain("costprice");

        using var adminClient = host.Client("Admin", adminId.ToString());
        var management = await adminClient.GetStringAsync($"/api/management/search/books?keyword={barcode}");
        management.ToLowerInvariant().Should().Contain("costprice");
        management.Should().Contain("123456");
    }

    [SqlQaFact]
    public async Task Inventory_receipt_http_submit_persists_ledger_and_updates_stock_without_losing_cost()
    {
        int adminId;
        int supplierId;
        int bookId;
        await using (var context = db.Context())
        {
            var marker = Guid.NewGuid().ToString("N");
            var admin = new User { Username = "receipt_admin_" + marker, PasswordHash = "not-used", FullName = "Receipt Admin", Role = UserRole.Admin, IsActive = true };
            var supplier = new Supplier { Name = "Receipt supplier " + marker, IsActive = true };
            var book = new Book
            {
                Barcode = "receipt_" + marker,
                Title = "Receipt book " + marker,
                Author = "QA",
                CostPrice = 50000,
                SellingPrice = 90000,
                StockQuantity = 7,
                IsActive = true,
                Category = new Category { Name = "Receipt category " + marker }
            };
            context.AddRange(admin, supplier, book);
            await context.SaveChangesAsync();
            adminId = admin.UserId;
            supplierId = supplier.SupplierId;
            bookId = book.BookId;
        }

        using var host = new BooksApiTestHost(db.ConnectionString);
        using var client = host.Client("Admin", adminId.ToString());
        using var response = await client.PostAsJsonAsync("/api/inventory/receipts", new
        {
            supplierId,
            note = "CMS advanced-search receipt acceptance",
            items = new[] { new { bookId, quantity = 4, costPrice = 60000m } }
        });
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var receiptId = json.RootElement.GetProperty("data").GetInt32();

        await using var verification = db.Context();
        var receipt = await verification.ImportReceipts
            .Include(item => item.ImportReceiptDetails)
            .SingleAsync(item => item.ImportReceiptId == receiptId);
        receipt.SupplierId.Should().Be(supplierId);
        receipt.UserId.Should().Be(adminId);
        receipt.TotalAmount.Should().Be(240000m);
        receipt.ImportReceiptDetails.Single().Quantity.Should().Be(4);
        receipt.ImportReceiptDetails.Single().CostPrice.Should().Be(60000m);
        var savedBook = await verification.Books.SingleAsync(item => item.BookId == bookId);
        savedBook.StockQuantity.Should().Be(11);
        savedBook.CostPrice.Should().Be(60000m);
    }

    private sealed class CommandCaptureInterceptor : DbCommandInterceptor
    {
        public List<string> Commands { get; } = [];

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            Commands.Add(command.CommandText);
            return ValueTask.FromResult(result);
        }
    }
}
