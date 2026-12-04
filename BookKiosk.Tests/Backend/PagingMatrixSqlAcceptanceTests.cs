extern alias BackendApi;

using System.Net;
using System.Text.Json;
using BookKiosk.Application.DTOs.Books;
using BookKiosk.Application.DTOs.Common;
using BookKiosk.Domain.Entities;
using BookKiosk.Domain.Enums;
using BookKiosk.Infrastructure.Repositories;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using AreasController = BackendApi::BookKiosk.API.Controllers.AreasController;
using CategoriesController = BackendApi::BookKiosk.API.Controllers.CategoriesController;

namespace BookKiosk.Tests.Backend;

public sealed class PagingMatrixSqlAcceptanceTests(DisposableSqlQa db) : IClassFixture<DisposableSqlQa>
{
    [SqlQaFact]
    public async Task All_management_lists_apply_filters_count_order_and_paging_in_sql()
    {
        const string prefix = "PAGE35-";
        int supplierId, userId, memberId, ownUserId, ownEmployeeId;
        await using (var setup = db.Context())
        {
            var supplier = new Supplier { Name = prefix + "SUPPLIER", PhoneNumber = "0900000000", IsActive = true };
            var admin = new User { Username = "page35-admin", FullName = "QA", PasswordHash = "hash", Role = UserRole.Admin, IsActive = true };
            var member = new Member { PhoneNumber = "0912345678", FullName = prefix + "MEMBER" };
            var ownUser = new User { Username = "page35-own", FullName = "QA Own", PasswordHash = "hash", Role = UserRole.Staff, IsActive = true };
            var ownEmployee = new Employee
            {
                EmployeeCode = prefix + "OWN", User = ownUser, FullName = "QA Own", Position = "Staff",
                EmploymentType = EmploymentType.FullTime, CurrentBaseSalary = 1, IsActive = true
            };
            setup.AddRange(supplier, admin, member, ownEmployee);
            await setup.SaveChangesAsync();
            supplierId = supplier.SupplierId; userId = admin.UserId; memberId = member.MemberId;
            ownUserId = ownUser.UserId; ownEmployeeId = ownEmployee.EmployeeId;

            var categories = Enumerable.Range(1, 35).Select(i => new Category { Name = $"{prefix}CATEGORY-{i:D2}", IsActive = i % 2 == 0 }).ToArray();
            var areas = Enumerable.Range(1, 35).Select(i => new Area { Name = $"{prefix}AREA-{i:D2}", IsActive = i % 2 == 0 }).ToArray();
            var suppliers = Enumerable.Range(1, 35).Select(i => new Supplier { Name = $"{prefix}SUP-{i:D2}", PhoneNumber = $"09{i:D8}", IsActive = i % 2 == 0 }).ToArray();
            var users = Enumerable.Range(1, 35).Select(i => new User
            {
                Username = $"page35-user-{i:D2}", FullName = $"{prefix}USER-{i:D2}", PasswordHash = "hash",
                Role = UserRole.Staff, IsActive = i % 2 == 0
            }).ToArray();
            var employees = Enumerable.Range(1, 35).Select(i => new Employee
            {
                EmployeeCode = $"{prefix}EMP-{i:D2}", FullName = $"Employee {i:D2}", Position = "Staff",
                EmploymentType = EmploymentType.FullTime, CurrentBaseSalary = 1, IsActive = i % 2 == 0
            }).ToArray();
            var shifts = Enumerable.Range(1, 35).Select(i => new WorkShift
            {
                ShiftName = $"{prefix}SHIFT-{i:D2}", WorkDate = new DateOnly(2030, 1, 1).AddDays(i - 1),
                StartTime = new TimeOnly(8, 0), EndTime = new TimeOnly(12, 0), Status = WorkShiftStatus.Open
            }).ToArray();
            setup.AddRange(categories); setup.AddRange(areas); setup.AddRange(suppliers);
            setup.AddRange(users); setup.AddRange(employees); setup.AddRange(shifts);
            await setup.SaveChangesAsync();

            setup.Books.AddRange(Enumerable.Range(1, 35).Select(i => new Book
            {
                Barcode = $"{prefix}BOOK-{i:D2}", Title = $"{prefix}BOOK-{i:D2}", Author = "QA",
                CategoryId = categories[i - 1].CategoryId, AreaId = areas[i - 1].AreaId,
                StockQuantity = 20, ReservedQuantity = 0, CostPrice = 1, SellingPrice = 2, IsActive = true
            }));
            setup.Promotions.AddRange(Enumerable.Range(1, 35).Select(i => new Promotion
            {
                Name = $"{prefix}PROMO-{i:D2}", PromotionType = PromotionType.OrderDiscount,
                StartDate = DateTime.UtcNow.AddDays(-1), EndDate = DateTime.UtcNow.AddDays(1), IsActive = true
            }));
            setup.Orders.AddRange(Enumerable.Range(1, 35).Select(i => new Order
            {
                OrderCode = $"{prefix}ORDER-{i:D2}", SaleChannel = SaleChannel.Counter,
                OrderStatus = OrderStatus.Paid, PaymentMethod = PaymentMethod.Cash,
                SubTotal = i, TotalAmount = i, CompletedAt = DateTime.UtcNow.AddMinutes(i), CreatedAt = DateTime.UtcNow.AddMinutes(i)
            }));
            setup.ImportReceipts.AddRange(Enumerable.Range(1, 35).Select(i => new ImportReceipt
            {
                SupplierId = supplierId, UserId = userId, TotalAmount = i, Note = $"{prefix}RECEIPT-{i:D2}",
                CreatedAt = DateTime.UtcNow.AddMinutes(i)
            }));
            setup.PointTransactions.AddRange(Enumerable.Range(1, 35).Select(i => new PointTransaction
            {
                MemberId = memberId, Type = PointTransactionType.Earned, Points = i,
                Description = $"{prefix}POINT-{i:D2}", CreatedAt = DateTime.UtcNow.AddMinutes(i)
            }));
            setup.SalaryPayments.AddRange(employees.Select(employee => new SalaryPayment
            {
                EmployeeId = employee.EmployeeId, PayMonth = 8, PayYear = 2030,
                EmploymentTypeSnapshot = EmploymentType.FullTime, BaseSalarySnapshot = 1,
                NetSalary = 1, Status = SalaryPaymentStatus.Paid, PaidAt = DateTime.UtcNow
            }));
            setup.SalaryPayments.AddRange(Enumerable.Range(0, 35).Select(i => new SalaryPayment
            {
                EmployeeId = ownEmployeeId, PayMonth = 1 + i % 12, PayYear = 2040 + i / 12,
                EmploymentTypeSnapshot = EmploymentType.FullTime, BaseSalarySnapshot = 1,
                NetSalary = 1, Status = SalaryPaymentStatus.Paid, PaidAt = DateTime.UtcNow
            }));
            await setup.SaveChangesAsync();
        }

        await using var context = db.Context();
        var books = await Matrix(page => new BookRepository(context).GetManagementPagedAsync(page, 10, prefix + "BOOK-", null, null));
        Assert.Equal(35, books.Select(item => item.BookId).Distinct().Count());
        var kiosk = await Matrix(page => new BookRepository(context).GetPagedAsync(page, 12, prefix + "BOOK-", null), [12, 12, 11]);
        Assert.Equal(35, kiosk.Select(item => item.BookId).Distinct().Count());
        var stock = await Matrix(page => new InventoryRepository(context).GetStockPagedAsync(false, prefix + "BOOK-", page, 10));
        Assert.Equal(35, stock.Select(item => item.BookId).Distinct().Count());
        var suppliersPage = await Matrix(page => new SupplierRepository(context).GetPagedAsync(page, 10, prefix + "SUP-", null));
        Assert.Equal(35, suppliersPage.Select(item => item.SupplierId).Distinct().Count());
        var receipts = await Matrix(page => new InventoryRepository(context).GetReceiptsPagedAsync(supplierId, null, null, page, 10));
        Assert.Equal(35, receipts.Select(item => item.ImportReceiptId).Distinct().Count());
        var orders = await Matrix(page => new OrderRepository(context).GetOrdersPagedAsync(null, null, null, null, null, prefix + "ORDER-", null, page, 10));
        Assert.Equal(35, orders.Select(item => item.OrderId).Distinct().Count());
        var promotions = await Matrix(page => new PromotionRepository(context).GetPagedAsync(page, 10));
        Assert.Equal(35, promotions.Select(item => item.PromotionId).Distinct().Count());
        var points = await Matrix(page => new MemberRepository(context).GetPointHistoryPagedAsync(memberId, page, 10));
        Assert.Equal(35, points.Select(item => item.PointTransactionId).Distinct().Count());
        var usersPage = await Matrix(page => new UserRepository(context).GetUsersPagedAsync(page, 10, prefix + "USER-", null, null));
        Assert.Equal(35, usersPage.Select(item => item.UserId).Distinct().Count());
        var employeesPage = await MatrixReadOnly(page => new EmployeeRepository(context).GetPagedAsync(page, 10, prefix + "EMP-", null, null));
        Assert.Equal(35, employeesPage.Select(item => item.EmployeeId).Distinct().Count());
        var shiftsPage = await MatrixReadOnly(page => new WorkShiftRepository(context).GetPagedAsync(
            page, 10, new DateOnly(2030, 1, 1), new DateOnly(2030, 2, 4), null));
        Assert.Equal(35, shiftsPage.Select(item => item.WorkShiftId).Distinct().Count());
        var adminSalary = await MatrixReadOnly(page => new SalaryPaymentRepository(context).GetPagedAsync(page, 10, null, 8, 2030, null));
        Assert.Equal(35, adminSalary.Select(item => item.SalaryPaymentId).Distinct().Count());
        var ownSalary = await MatrixReadOnly(page => new SalaryPaymentRepository(context).GetOwnPaidPagedAsync(ownUserId, page, 10, null, null));
        Assert.Equal(35, ownSalary.Select(item => item.SalaryPaymentId).Distinct().Count());

        await AssertControllerPages(async page =>
        {
            var result = await new CategoriesController(context).GetManagement(new CategoryManagementFilterDto { Keyword = prefix + "CATEGORY-", Page = page, PageSize = 10 });
            return Assert.IsType<ApiResponseDto<PaginatedResultDto<CategoryDto>>>(Assert.IsType<OkObjectResult>(result).Value!).Data!;
        });
        await AssertControllerPages(async page =>
        {
            var result = await new AreasController(context).GetManagement(new AreaManagementFilterDto { Keyword = prefix + "AREA-", Page = page, PageSize = 10 });
            return Assert.IsType<ApiResponseDto<PaginatedResultDto<AreaDto>>>(Assert.IsType<OkObjectResult>(result).Value!).Data!;
        });

        using var host = new BooksApiTestHost(db.ConnectionString);
        using var adminClient = host.Client("Admin", userId.ToString());
        await AssertHttpPages(adminClient, $"/api/management/search/books?keyword={prefix}BOOK-", "bookId");
        await AssertHttpPages(adminClient, $"/api/management/search/categories?keyword={prefix}CATEGORY-", "id");
        await AssertHttpPages(adminClient, $"/api/management/search/areas?keyword={prefix}AREA-", "id");
        await AssertHttpPages(adminClient, $"/api/management/search/suppliers?keyword={prefix}SUP-", "supplierId");
        await AssertHttpPages(adminClient, $"/api/management/search/stock?keyword={prefix}BOOK-", "bookId");
        await AssertHttpPages(adminClient, $"/api/management/search/receipts?supplierId={supplierId}", "importReceiptId");
        await AssertHttpPages(adminClient, $"/api/orders?keyword={prefix}ORDER-", "orderId");
        await AssertHttpPages(adminClient, $"/api/management/search/promotions?keyword={prefix}PROMO-", "promotionId");
        await AssertHttpPages(adminClient, $"/api/management/search/members/{memberId}/points?keyword={prefix}POINT-", "pointTransactionId");
        await AssertHttpPages(adminClient, $"/api/users?keyword={prefix}USER-", "userId");
        await AssertHttpPages(adminClient, $"/api/employees?keyword={prefix}EMP-", "employeeId");
        await AssertHttpPages(adminClient, $"/api/management/search/work-shifts?keyword={prefix}SHIFT-", "workShiftId");
        await AssertHttpPages(adminClient, $"/api/management/search/salary?keyword={prefix}EMP-&payMonth=8&payYear=2030", "salaryPaymentId");

        using var ownClient = host.Client("Staff", ownUserId.ToString());
        await AssertHttpPages(ownClient, "/api/management/search/salary/me", "salaryPaymentId");

        using var publicClient = host.Client();
        await AssertHttpPages(publicClient, $"/api/books?keyword={prefix}BOOK-&pageSize=10", "bookId");
        await AssertHttpPages(publicClient, $"/api/books?keyword={prefix}BOOK-", "bookId", [12, 12, 11]);

        Assert.Equal(HttpStatusCode.BadRequest,
            (await adminClient.GetAsync("/api/management/search/books?page=0&pageSize=10")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await adminClient.GetAsync("/api/management/search/books?page=1&pageSize=101")).StatusCode);
    }

    private static async Task<List<T>> Matrix<T>(
        Func<int, Task<(IEnumerable<T> Items, int TotalCount)>> query,
        int[]? expectedCounts = null)
    {
        expectedCounts ??= [10, 10, 10, 5];
        var all = new List<T>();
        for (var page = 1; page <= expectedCounts.Length; page++)
        {
            var result = await query(page);
            Assert.Equal(35, result.TotalCount);
            var items = result.Items.ToList();
            Assert.Equal(expectedCounts[page - 1], items.Count);
            all.AddRange(items);
        }
        return all;
    }

    private static async Task<List<T>> MatrixReadOnly<T>(
        Func<int, Task<(IReadOnlyList<T> Items, int TotalCount)>> query)
    {
        var all = new List<T>();
        for (var page = 1; page <= 4; page++)
        {
            var result = await query(page);
            Assert.Equal(35, result.TotalCount);
            Assert.Equal(page == 4 ? 5 : 10, result.Items.Count);
            all.AddRange(result.Items);
        }
        return all;
    }

    private static async Task AssertControllerPages<T>(Func<int, Task<PaginatedResultDto<T>>> query)
    {
        for (var page = 1; page <= 4; page++)
        {
            var result = await query(page);
            Assert.Equal(35, result.TotalCount);
            Assert.Equal(page, result.Page);
            Assert.Equal(10, result.PageSize);
            Assert.Equal(page == 4 ? 5 : 10, result.Items.Count);
        }
    }

    private static async Task AssertHttpPages(
        HttpClient client,
        string route,
        string idProperty,
        int[]? expectedCounts = null)
    {
        expectedCounts ??= [10, 10, 10, 5];
        var ids = new List<int>();
        var separator = route.Contains('?') ? "&" : "?";
        for (var page = 1; page <= expectedCounts.Length; page++)
        {
            using var response = await client.GetAsync($"{route}{separator}page={page}");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var data = json.RootElement.GetProperty("data");
            Assert.Equal(35, data.GetProperty("totalCount").GetInt32());
            Assert.Equal(page, data.GetProperty("page").GetInt32());
            Assert.Equal(expectedCounts[0], data.GetProperty("pageSize").GetInt32());
            Assert.Equal(expectedCounts.Length, data.GetProperty("totalPages").GetInt32());
            Assert.Equal(page < expectedCounts.Length, data.GetProperty("hasNextPage").GetBoolean());
            Assert.Equal(page > 1, data.GetProperty("hasPreviousPage").GetBoolean());
            var items = data.GetProperty("items").EnumerateArray().ToArray();
            Assert.Equal(expectedCounts[page - 1], items.Length);
            ids.AddRange(items.Select(item => item.GetProperty(idProperty).GetInt32()));
        }

        Assert.Equal(35, ids.Count);
        Assert.Equal(35, ids.Distinct().Count());

        using var outOfRange = await client.GetAsync($"{route}{separator}page={expectedCounts.Length + 1}");
        Assert.Equal(HttpStatusCode.OK, outOfRange.StatusCode);
        using var outOfRangeJson = JsonDocument.Parse(await outOfRange.Content.ReadAsStringAsync());
        var outOfRangeData = outOfRangeJson.RootElement.GetProperty("data");
        Assert.Equal(0, outOfRangeData.GetProperty("items").GetArrayLength());
        Assert.False(outOfRangeData.GetProperty("hasNextPage").GetBoolean());
        Assert.True(outOfRangeData.GetProperty("hasPreviousPage").GetBoolean());
    }
}
