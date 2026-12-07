extern alias BackendApi;

using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using BookKiosk.Application.DTOs.Common;
using BookKiosk.Application.DTOs.HR;
using BookKiosk.Application.DTOs.Order;
using BookKiosk.Application.Exceptions;
using BookKiosk.Application.Interfaces.Repositories;
using BookKiosk.Application.Services;
using BookKiosk.Domain.Entities;
using BookKiosk.Domain.Enums;
using BookKiosk.Infrastructure.Repositories;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Tokens;
using ActiveAccountFilter = BackendApi::BookKiosk.API.Filters.ActiveAccountFilter;
using EmployeesController = BackendApi::BookKiosk.API.Controllers.EmployeesController;
using GlobalExceptionHandlerMiddleware = BackendApi::BookKiosk.API.Middleware.GlobalExceptionHandlerMiddleware;

namespace BookKiosk.Tests.Backend;

public sealed class MiniHrSqlAcceptanceTests(DisposableSqlQa db) : IClassFixture<DisposableSqlQa>
{
    private const string KeyText = "QA_ONLY_MINI_HR_KEY_12345678901234567890123456789";

    [SqlQaFact]
    public async Task Own_salary_is_server_filtered_paginated_and_never_exposes_draft_or_other_employee()
    {
        int staffId;
        await using (var setup = db.Context())
        {
            var staff = User("hr_own_page", UserRole.Staff);
            var other = User("hr_own_other", UserRole.Staff);
            setup.Users.AddRange(staff, other);
            await setup.SaveChangesAsync();
            staffId = staff.UserId;
            var employee = Employee("HR-OWN-01", staff.UserId);
            var otherEmployee = Employee("HR-OWN-02", other.UserId);
            setup.Employees.AddRange(employee, otherEmployee);
            await setup.SaveChangesAsync();
            setup.SalaryPayments.AddRange(Enumerable.Range(2000, 25).Select(year => new SalaryPayment
            {
                EmployeeId = employee.EmployeeId, PayMonth = 6, PayYear = year,
                EmploymentTypeSnapshot = EmploymentType.FullTime,
                BaseSalarySnapshot = 10_000_000m, NetSalary = 10_000_000m,
                Status = SalaryPaymentStatus.Paid, PaidAt = DateTime.UtcNow
            }));
            setup.SalaryPayments.AddRange(
                new SalaryPayment
                {
                    EmployeeId = employee.EmployeeId, PayMonth = 7, PayYear = 2024,
                    EmploymentTypeSnapshot = EmploymentType.FullTime,
                    BaseSalarySnapshot = 10_000_000m, NetSalary = 10_000_000m,
                    Status = SalaryPaymentStatus.Draft
                },
                new SalaryPayment
                {
                    EmployeeId = otherEmployee.EmployeeId, PayMonth = 6, PayYear = 2024,
                    EmploymentTypeSnapshot = EmploymentType.FullTime,
                    BaseSalarySnapshot = 10_000_000m, NetSalary = 10_000_000m,
                    Status = SalaryPaymentStatus.Paid, PaidAt = DateTime.UtcNow
                });
            await setup.SaveChangesAsync();
        }

        using var host = await Host();
        using var client = host.GetTestClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token(staffId, "Staff"));

        using (var response = await client.GetAsync("/api/salary-payments/me?page=2&pageSize=10&payMonth=6"))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var data = json.RootElement.GetProperty("data");
            Assert.Equal(25, data.GetProperty("totalCount").GetInt32());
            Assert.Equal(2, data.GetProperty("page").GetInt32());
            Assert.Equal(10, data.GetProperty("pageSize").GetInt32());
            var items = data.GetProperty("items").EnumerateArray().ToArray();
            Assert.Equal(10, items.Length);
            Assert.Equal(2014, items[0].GetProperty("payYear").GetInt32());
            Assert.All(items, item =>
            {
                Assert.Equal(6, item.GetProperty("payMonth").GetInt32());
                Assert.Equal((int)SalaryPaymentStatus.Paid, item.GetProperty("status").GetInt32());
                Assert.Equal("HR-OWN-01", item.GetProperty("employeeCode").GetString());
            });
        }

        using (var response = await client.GetAsync("/api/salary-payments/me?page=3&pageSize=10&payMonth=6"))
        {
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.Equal(5, json.RootElement.GetProperty("data").GetProperty("items").GetArrayLength());
        }
        using (var response = await client.GetAsync("/api/salary-payments/me?payMonth=6&payYear=2024"))
        {
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var data = json.RootElement.GetProperty("data");
            Assert.Equal(1, data.GetProperty("totalCount").GetInt32());
            Assert.Equal(2024, data.GetProperty("items")[0].GetProperty("payYear").GetInt32());
        }
        using (var response = await client.GetAsync("/api/salary-payments/me?payMonth=5"))
        {
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var data = json.RootElement.GetProperty("data");
            Assert.Equal(0, data.GetProperty("totalCount").GetInt32());
            Assert.Equal(0, data.GetProperty("items").GetArrayLength());
        }
    }

    [SqlQaFact]
    public async Task Actual_jwt_uses_current_database_role_and_enforces_salary_ownership()
    {
        int staffOneId, staffTwoId, ownSalaryId, otherSalaryId;
        await using (var setup = db.Context())
        {
            var staffOne = User("hr_staff_1", UserRole.Staff);
            var staffTwo = User("hr_staff_2", UserRole.Staff);
            setup.Users.AddRange(staffOne, staffTwo);
            await setup.SaveChangesAsync();
            staffOneId = staffOne.UserId; staffTwoId = staffTwo.UserId;
            var employeeOne = Employee("HR-SQL-01", staffOneId);
            var employeeTwo = Employee("HR-SQL-02", staffTwoId);
            setup.Employees.AddRange(employeeOne, employeeTwo);
            await setup.SaveChangesAsync();
            var own = Paid(employeeOne.EmployeeId); var other = Paid(employeeTwo.EmployeeId);
            setup.SalaryPayments.AddRange(own, other); await setup.SaveChangesAsync();
            ownSalaryId = own.SalaryPaymentId; otherSalaryId = other.SalaryPaymentId;
        }

        using var host = await Host();
        using var client = host.GetTestClient();

        // JWT still says Admin, but DB now says Staff: Admin-only endpoint must reject it.
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token(staffOneId, "Admin"));
        using (var employees = await client.GetAsync("/api/employees"))
            Assert.Equal(HttpStatusCode.Forbidden, employees.StatusCode);

        // The mixed-role detail endpoint must also use current DB role, not stale IsInRole(Admin).
        using (var other = await client.GetAsync($"/api/salary-payments/{otherSalaryId}"))
            Assert.Equal(HttpStatusCode.Forbidden, other.StatusCode);
        using (var own = await client.GetAsync($"/api/salary-payments/{ownSalaryId}"))
            Assert.Equal(HttpStatusCode.OK, own.StatusCode);
    }

    [SqlQaFact]
    public async Task Account_candidate_endpoint_is_admin_only_sql_paged_and_never_exposes_credentials()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        int adminId, currentEmployeeId, currentUserId, eligibleUserId;
        await using (var setup = db.Context())
        {
            var admin = User("account_admin_" + suffix, UserRole.Admin);
            var current = User("account_current_" + suffix, UserRole.Staff); current.IsActive = false;
            var eligible = User("account_eligible_" + suffix, UserRole.Staff);
            var inactive = User("account_inactive_" + suffix, UserRole.Staff); inactive.IsActive = false;
            setup.Users.AddRange(admin, current, eligible, inactive);
            await setup.SaveChangesAsync();
            var employee = Employee("ACCOUNT-" + suffix, current.UserId);
            setup.Employees.Add(employee); await setup.SaveChangesAsync();
            adminId = admin.UserId; currentEmployeeId = employee.EmployeeId;
            currentUserId = current.UserId; eligibleUserId = eligible.UserId;
        }

        using var host = await Host();
        using var client = host.GetTestClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token(adminId, "Admin"));
        using var response = await client.GetAsync($"/api/employees/account-candidates?keyword={suffix}&currentEmployeeId={currentEmployeeId}&page=1&pageSize=10");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("passwordHash", json, StringComparison.OrdinalIgnoreCase);
        using var document = System.Text.Json.JsonDocument.Parse(json);
        var items = document.RootElement.GetProperty("data").GetProperty("items").EnumerateArray().ToList();
        Assert.Contains(items, item => item.GetProperty("userId").GetInt32() == currentUserId && !item.GetProperty("isActive").GetBoolean());
        Assert.Contains(items, item => item.GetProperty("userId").GetInt32() == eligibleUserId && item.GetProperty("isEligible").GetBoolean());
        Assert.DoesNotContain(items, item => item.GetProperty("username").GetString()!.StartsWith("account_inactive_"));
    }

    [SqlQaFact]
    public async Task Concurrent_pay_and_finalize_have_exactly_one_winner_on_sql_server()
    {
        int adminId, salaryId, shiftId;
        await using (var setup = db.Context())
        {
            var admin = User("hr_admin", UserRole.Admin); setup.Users.Add(admin); await setup.SaveChangesAsync(); adminId = admin.UserId;
            var employee = Employee("HR-SQL-03", null); setup.Employees.Add(employee); await setup.SaveChangesAsync();
            var salary = new SalaryPayment { EmployeeId=employee.EmployeeId,PayMonth=11,PayYear=2026,EmploymentTypeSnapshot=EmploymentType.FullTime,BaseSalarySnapshot=10_000_000m,NetSalary=10_000_000m,Status=SalaryPaymentStatus.Draft };
            var shift = new WorkShift { ShiftName="SQL race",WorkDate=new(2026,12,1),StartTime=new(8,0),EndTime=new(16,0),Status=WorkShiftStatus.Open };
            shift.Assignments.Add(new EmployeeShiftAssignment { EmployeeId=employee.EmployeeId,WorkedHours=8m,IsActive=true });
            setup.AddRange(salary,shift); await setup.SaveChangesAsync(); salaryId=salary.SalaryPaymentId;shiftId=shift.WorkShiftId;
        }

        var revision = await Revision(salaryId, adminId);
        var payResults = await Task.WhenAll(Capture(() => Salary(db.Context()).PayAsync(salaryId,adminId,revision)), Capture(() => Salary(db.Context()).PayAsync(salaryId,adminId,revision)));
        Assert.Single(payResults, result => result.Success);
        Assert.Single(payResults, result => !result.Success);

        var finalizeResults = await Task.WhenAll(Capture(() => Shift(db.Context()).FinalizeAsync(shiftId,adminId)), Capture(() => Shift(db.Context()).FinalizeAsync(shiftId,adminId)));
        Assert.Single(finalizeResults, result => result.Success);
        Assert.Single(finalizeResults, result => !result.Success);
    }

    [SqlQaFact]
    public async Task Paid_period_blocks_new_assignment_and_employee_duplicates_are_database_safe()
    {
        int employeeId, shiftId;
        await using (var setup = db.Context())
        {
            var employee=Employee("HR-SQL-04",null);setup.Employees.Add(employee);await setup.SaveChangesAsync();employeeId=employee.EmployeeId;
            setup.SalaryPayments.Add(Paid(employeeId));
            var shift=new WorkShift{ShiftName="Paid period",WorkDate=new(2026,11,20),StartTime=new(8,0),EndTime=new(12,0),Status=WorkShiftStatus.Open};
            setup.WorkShifts.Add(shift);await setup.SaveChangesAsync();shiftId=shift.WorkShiftId;
        }
        await Assert.ThrowsAsync<ConflictException>(()=>Shift(db.Context()).UpdateAssignmentsAsync(shiftId,new UpdateShiftAssignmentsDto
        {Assignments=[new(){EmployeeId=employeeId,WorkedHours=4m,IsActive=true}]}));

        var duplicates=await Task.WhenAll(Capture(()=>EmployeeService(db.Context()).CreateAsync(EmployeeDto("HR-RACE"))),Capture(()=>EmployeeService(db.Context()).CreateAsync(EmployeeDto("HR-RACE"))));
        Assert.Single(duplicates,result=>result.Success);Assert.Single(duplicates,result=>!result.Success);
        await using var check=db.Context();Assert.Equal(1,await check.Employees.CountAsync(e=>e.EmployeeCode=="HR-RACE"));
    }

    [SqlQaFact]
    public async Task Inactive_settlement_policy_blocks_deactivation_but_allows_existing_draft_payment()
    {
        int adminId, employeeId, draftId;
        await using (var setup = db.Context())
        {
            var admin = User("hr_settlement_admin", UserRole.Admin);
            setup.Users.Add(admin);
            var employee = Employee("HR-SQL-05", null);
            setup.Employees.Add(employee);
            await setup.SaveChangesAsync();
            adminId = admin.UserId;
            employeeId = employee.EmployeeId;
            var draft = new SalaryPayment
            {
                EmployeeId = employeeId, PayMonth = 12, PayYear = 2026,
                EmploymentTypeSnapshot = EmploymentType.FullTime,
                BaseSalarySnapshot = 10_000_000m, NetSalary = 10_000_000m,
                Status = SalaryPaymentStatus.Draft
            };
            setup.SalaryPayments.Add(draft);
            await setup.SaveChangesAsync();
            draftId = draft.SalaryPaymentId;
        }

        await Assert.ThrowsAsync<ConflictException>(() => EmployeeService(db.Context()).UpdateStatusAsync(employeeId, false));

        // Simulate a legitimate legacy/administrative state where the Draft existed before deactivation.
        await using (var legacy = db.Context())
        {
            var employee = await legacy.Employees.SingleAsync(e => e.EmployeeId == employeeId);
            employee.IsActive = false;
            await legacy.SaveChangesAsync();
        }

        var paid = await Salary(db.Context()).PayAsync(draftId, adminId, await Revision(draftId, adminId));
        Assert.Equal(SalaryPaymentStatus.Paid, paid.Status);
        await Assert.ThrowsAsync<ConflictException>(() => Salary(db.Context()).CreateAsync(new CreateSalaryPaymentDto
        { EmployeeId = employeeId, PayMonth = 1, PayYear = 2027 }));
    }

    [SqlQaFact]
    public async Task Pos_checkout_keeps_employee_snapshot_and_invalid_assignment_has_no_side_effects()
    {
        int cashierId, assignmentId, shiftId, bookId, kioskId;
        var localDate = DateOnly.FromDateTime(HrTimePolicy.VietnamNow(TimeProvider.System));
        await using (var setup = db.Context())
        {
            var cashier = User("hr_pos_cashier", UserRole.Staff);
            setup.Users.Add(cashier);
            var employee = Employee("HR-SQL-06", null);
            setup.Employees.Add(employee);
            var category = new Category { Name = "HR POS " + Guid.NewGuid().ToString("N") };
            var book = new Book { Barcode = Guid.NewGuid().ToString("N"), Title = "HR POS book", Author = "QA", SellingPrice = 50_000m, StockQuantity = 5, IsActive = true, Category = category };
            setup.Books.Add(book);
            var kiosk = new Kiosk { KioskName = "HR POS Kiosk", MacAddress = Guid.NewGuid().ToString("N"), Status = KioskStatus.Online };
            setup.Kiosks.Add(kiosk);
            var shift = new WorkShift { ShiftName = "POS active", WorkDate = localDate, StartTime = new(0, 0), EndTime = new(23, 59), Status = WorkShiftStatus.Open };
            var assignment = new EmployeeShiftAssignment { Employee = employee, AssignedKiosk = kiosk, WorkedHours = 1m, IsActive = true };
            shift.Assignments.Add(assignment);
            setup.WorkShifts.Add(shift);
            await setup.SaveChangesAsync();
            cashierId = cashier.UserId; assignmentId = assignment.AssignmentId; shiftId = shift.WorkShiftId; bookId = book.BookId; kioskId = kiosk.KioskId;
        }

        await using (var kioskContext = db.Context())
        {
            var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            { [$"HrIdentity:KioskCredentials:{kioskId}"] = "sql-device-secret", ["HrIdentity:StrictKioskIdentity"] = "true" }).Build();
            var resolver = new EmployeeResponsibilityService(new WorkShiftRepository(kioskContext), config, TimeProvider.System);
            var resolved = await resolver.ResolveKioskAsync(kioskId, "sql-device-secret");
            Assert.Equal(assignmentId, resolved?.AssignmentId);
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => resolver.ResolveKioskAsync(kioskId, "wrong-secret"));
        }

        int orderId;
        await using (var checkoutContext = db.Context())
        {
            var orderService = Order(checkoutContext);
            var quote = await orderService.PreviewCounterAsync(new CheckoutPreviewRequestDto
            {
                Items = [new CheckoutItemDto { BookId = bookId, Quantity = 1 }]
            });
            var checkout = await orderService.CheckoutCounterAsync(new CounterCheckoutRequestDto
            {
                AssignmentId = assignmentId, PaymentMethod = "Cash",
                AcceptedQuoteToken = quote.QuoteToken,
                Items = [new CounterCheckoutItemDto { BookId = bookId, Quantity = 1 }]
            }, cashierId);
            orderId = checkout.OrderId;
        }

        await using (var invalidate = db.Context())
        {
            var shift = await invalidate.WorkShifts.SingleAsync(s => s.WorkShiftId == shiftId);
            shift.Status = WorkShiftStatus.Finalized;
            var assignment = await invalidate.EmployeeShiftAssignments.SingleAsync(a => a.AssignmentId == assignmentId);
            assignment.IsActive = false;
            await invalidate.SaveChangesAsync();
        }

        await using (var paymentContext = db.Context())
        {
            var receipt = await Order(paymentContext).ConfirmCounterPaymentAsync(orderId, cashierId);
            Assert.Equal("HR-SQL-06", receipt.EmployeeCode);
            Assert.Equal("HR-SQL-06", receipt.EmployeeName);
        }

        await using (var invalidContext = db.Context())
        {
            var before = await invalidContext.Books.AsNoTracking().SingleAsync(b => b.BookId == bookId);
            var orderCount = await invalidContext.Orders.CountAsync();
            await Assert.ThrowsAsync<ConflictException>(() => Order(invalidContext).CheckoutCounterAsync(new CounterCheckoutRequestDto
            {
                AssignmentId = 999_999, PaymentMethod = "Cash",
                Items = [new CounterCheckoutItemDto { BookId = bookId, Quantity = 1 }]
            }, cashierId));
            invalidContext.ChangeTracker.Clear();
            var after = await invalidContext.Books.AsNoTracking().SingleAsync(b => b.BookId == bookId);
            Assert.Equal(orderCount, await invalidContext.Orders.CountAsync());
            Assert.Equal(before.StockQuantity, after.StockQuantity);
            Assert.Equal(before.ReservedQuantity, after.ReservedQuantity);
            Assert.Equal(4, after.StockQuantity);
            Assert.Equal(0, after.ReservedQuantity);
        }
    }

    [SqlQaFact]
    public async Task Concurrent_pay_and_update_draft_end_in_one_consistent_paid_snapshot()
    {
        int adminId, salaryId;
        await using (var setup = db.Context())
        {
            var admin = User("hr_pay_update_admin", UserRole.Admin);
            var employee = Employee("HR-SQL-07", null);
            setup.AddRange(admin, employee);
            await setup.SaveChangesAsync();
            adminId = admin.UserId;
            var draft = new SalaryPayment
            {
                EmployeeId = employee.EmployeeId, PayMonth = 10, PayYear = 2026,
                EmploymentTypeSnapshot = EmploymentType.FullTime,
                BaseSalarySnapshot = 10_000_000m, NetSalary = 10_000_000m,
                Status = SalaryPaymentStatus.Draft
            };
            setup.SalaryPayments.Add(draft);
            await setup.SaveChangesAsync();
            salaryId = draft.SalaryPaymentId;
        }

        var staleRevision = await Revision(salaryId, adminId);
        var results = await Task.WhenAll(
            Capture(() => Salary(db.Context()).PayAsync(salaryId, adminId, staleRevision)),
            Capture(() => Salary(db.Context()).UpdateDraftAsync(salaryId, new UpdateSalaryPaymentDto { AllowanceAmount = 1m })));

        await using var check = db.Context();
        var final = await check.SalaryPayments.AsNoTracking().SingleAsync(s => s.SalaryPaymentId == salaryId);
        if (results[1].Success)
        {
            Assert.Equal(SalaryPaymentStatus.Draft, final.Status);
            Assert.Equal(10_000_001m, final.NetSalary);
            Assert.False(results[0].Success);
        }
        else
        {
            Assert.True(results[0].Success, results[0].Error?.ToString());
            Assert.Equal(SalaryPaymentStatus.Paid, final.Status);
            Assert.Equal(10_000_000m, final.NetSalary);
        }
    }

    [SqlQaFact]
    public async Task Duplicate_user_link_and_overlapping_primary_kiosk_are_rejected_on_sql_server()
    {
        int userId, employeeOneId, employeeTwoId, kioskId, firstShiftId, secondShiftId;
        await using (var setup = db.Context())
        {
            var user = User("hr_unique_link", UserRole.Staff);
            var employeeOne = Employee("HR-SQL-08", null);
            var employeeTwo = Employee("HR-SQL-09", null);
            var kiosk = new Kiosk { KioskName = "HR QA Kiosk", MacAddress = Guid.NewGuid().ToString("N"), Status = KioskStatus.Online };
            var first = new WorkShift { ShiftName = "Kiosk first", WorkDate = new(2026, 12, 2), StartTime = new(8, 0), EndTime = new(12, 0), Status = WorkShiftStatus.Open };
            var second = new WorkShift { ShiftName = "Kiosk second", WorkDate = new(2026, 12, 2), StartTime = new(10, 0), EndTime = new(14, 0), Status = WorkShiftStatus.Open };
            setup.AddRange(user, employeeOne, employeeTwo, kiosk, first, second);
            await setup.SaveChangesAsync();
            userId = user.UserId; employeeOneId = employeeOne.EmployeeId; employeeTwoId = employeeTwo.EmployeeId;
            kioskId = kiosk.KioskId; firstShiftId = first.WorkShiftId; secondShiftId = second.WorkShiftId;
        }

        var linked = await Task.WhenAll(
            Capture(() => EmployeeService(db.Context()).UpdateAsync(employeeOneId, EmployeeUpdateDto("HR-SQL-08", userId))),
            Capture(() => EmployeeService(db.Context()).UpdateAsync(employeeTwoId, EmployeeUpdateDto("HR-SQL-09", userId))));
        Assert.Single(linked, r => r.Success);
        Assert.Single(linked, r => !r.Success);

        await Shift(db.Context()).UpdateAssignmentsAsync(firstShiftId, new UpdateShiftAssignmentsDto
        { Assignments = [new() { EmployeeId = employeeOneId, AssignedKioskId = kioskId, IsActive = true }] });
        await Assert.ThrowsAsync<ConflictException>(() => Shift(db.Context()).UpdateAssignmentsAsync(secondShiftId, new UpdateShiftAssignmentsDto
        { Assignments = [new() { EmployeeId = employeeTwoId, AssignedKioskId = kioskId, IsActive = true }] }));
    }

    [SqlQaFact]
    public async Task Pay_racing_open_assignment_removal_never_pays_unsettled_hours_and_can_recover()
    {
        int adminId, salaryId, openShiftId, openAssignmentId;
        await using (var setup = db.Context())
        {
            var admin = User("hr_pay_shift_admin", UserRole.Admin);
            var employee = Employee("HR-SQL-10", null);
            employee.EmploymentType = EmploymentType.PartTime;
            employee.CurrentBaseSalary = null;
            employee.HourlyRate = 100_000m;
            var finalized = new WorkShift { ShiftName = "Finalized source", WorkDate = new(2026, 9, 2), StartTime = new(8, 0), EndTime = new(16, 0), Status = WorkShiftStatus.Finalized };
            finalized.Assignments.Add(new EmployeeShiftAssignment { Employee = employee, WorkedHours = 8m, IsActive = true });
            var open = new WorkShift { ShiftName = "Open source", WorkDate = new(2026, 9, 3), StartTime = new(8, 0), EndTime = new(12, 0), Status = WorkShiftStatus.Open };
            var openAssignment = new EmployeeShiftAssignment { Employee = employee, WorkedHours = null, IsActive = true };
            open.Assignments.Add(openAssignment);
            setup.AddRange(admin, finalized, open);
            await setup.SaveChangesAsync();
            adminId = admin.UserId; openShiftId = open.WorkShiftId; openAssignmentId = openAssignment.AssignmentId;
            var draft = new SalaryPayment
            {
                EmployeeId = employee.EmployeeId, PayMonth = 9, PayYear = 2026,
                EmploymentTypeSnapshot = EmploymentType.PartTime, WorkedHoursSnapshot = 8m,
                HourlyRateSnapshot = 100_000m, BaseSalarySnapshot = 800_000m,
                NetSalary = 800_000m, Status = SalaryPaymentStatus.Draft
            };
            setup.SalaryPayments.Add(draft); await setup.SaveChangesAsync(); salaryId = draft.SalaryPaymentId;
        }

        var revision = await Revision(salaryId, adminId);
        var race = await Task.WhenAll(
            Capture(() => Salary(db.Context()).PayAsync(salaryId, adminId, revision)),
            Capture(() => Shift(db.Context()).UpdateAssignmentsAsync(openShiftId, new UpdateShiftAssignmentsDto())));

        if (!race[1].Success)
            await Shift(db.Context()).UpdateAssignmentsAsync(openShiftId, new UpdateShiftAssignmentsDto());
        await using (var state = db.Context())
            Assert.False((await state.EmployeeShiftAssignments.AsNoTracking().SingleAsync(a => a.AssignmentId == openAssignmentId)).IsActive);
        if (!race[0].Success)
            await Salary(db.Context()).PayAsync(salaryId, adminId, await Revision(salaryId, adminId));
        await using var check = db.Context();
        Assert.Equal(SalaryPaymentStatus.Paid, (await check.SalaryPayments.AsNoTracking().SingleAsync(s => s.SalaryPaymentId == salaryId)).Status);
    }

    [SqlQaFact]
    public async Task Checkout_racing_assignment_invalidation_is_fail_closed_or_keeps_server_snapshot()
    {
        int cashierId, shiftId, assignmentId, bookId;
        var localDate = DateOnly.FromDateTime(HrTimePolicy.VietnamNow(TimeProvider.System));
        await using (var setup = db.Context())
        {
            var cashier = User("hr_checkout_race", UserRole.Staff);
            var employee = Employee("HR-SQL-11", null);
            var category = new Category { Name = "HR race " + Guid.NewGuid().ToString("N") };
            var book = new Book { Barcode = Guid.NewGuid().ToString("N"), Title = "Race book", Author = "QA", SellingPrice = 10_000m, StockQuantity = 2, IsActive = true, Category = category };
            var shift = new WorkShift { ShiftName = "Checkout race", WorkDate = localDate, StartTime = new(0, 0), EndTime = new(23, 59), Status = WorkShiftStatus.Open };
            var assignment = new EmployeeShiftAssignment { Employee = employee, IsActive = true };
            shift.Assignments.Add(assignment);
            setup.AddRange(cashier, book, shift); await setup.SaveChangesAsync();
            cashierId = cashier.UserId; shiftId = shift.WorkShiftId; assignmentId = assignment.AssignmentId; bookId = book.BookId;
        }

        var race = await Task.WhenAll(
            Capture(() => Checkout(db.Context(), assignmentId, bookId, cashierId)),
            Capture(() => Shift(db.Context()).UpdateAssignmentsAsync(shiftId, new UpdateShiftAssignmentsDto())));
        if (!race[1].Success && !race[0].Success)
            await Shift(db.Context()).UpdateAssignmentsAsync(shiftId, new UpdateShiftAssignmentsDto());

        await using var check = db.Context();
        var assignmentState = await check.EmployeeShiftAssignments.AsNoTracking().SingleAsync(a => a.AssignmentId == assignmentId);
        var orders = await check.Orders.AsNoTracking().Where(o => o.EmployeeShiftAssignmentId == assignmentId).ToListAsync();
        var bookState = await check.Books.AsNoTracking().SingleAsync(b => b.BookId == bookId);
        if (race[0].Success)
        {
            Assert.True(assignmentState.IsActive);
            Assert.Single(orders);
            Assert.Equal("HR-SQL-11", orders[0].EmployeeCodeAtTime);
            Assert.Equal("HR-SQL-11", orders[0].EmployeeNameAtTime);
            Assert.Equal(1, bookState.ReservedQuantity);
        }
        else
        {
            Assert.False(assignmentState.IsActive);
            Assert.Empty(orders);
            Assert.Equal(0, bookState.ReservedQuantity);
        }
    }

    [SqlQaFact]
    public async Task Full_replacement_preserves_inactive_employee_history_and_updates_other_assignment()
    {
        int shiftId, historicalId, activeEmployeeId;
        DateTime? historicalUpdatedAt;
        await using(var setup=db.Context())
        {
            var inactive=Employee("HR-SQL-HISTORY-A",null);inactive.IsActive=false;
            var active=Employee("HR-SQL-HISTORY-B",null);
            var shift=new WorkShift{ShiftName="History replacement",WorkDate=new(2026,12,3),StartTime=new(8,0),EndTime=new(12,0),Status=WorkShiftStatus.Open};
            var history=new EmployeeShiftAssignment{Employee=inactive,WorkedHours=2m,IsActive=false,Note="locked"};
            shift.Assignments.Add(history);shift.Assignments.Add(new EmployeeShiftAssignment{Employee=active,WorkedHours=1m,IsActive=true});
            setup.WorkShifts.Add(shift);await setup.SaveChangesAsync();
            shiftId=shift.WorkShiftId;historicalId=history.AssignmentId;historicalUpdatedAt=history.UpdatedAt;activeEmployeeId=active.EmployeeId;
        }

        await Shift(db.Context()).UpdateAssignmentsAsync(shiftId,new UpdateShiftAssignmentsDto{Assignments=
        [new(){EmployeeId=(await Assignment(historicalId)).EmployeeId,WorkedHours=2m,IsActive=false,Note="locked"},
         new(){EmployeeId=activeEmployeeId,WorkedHours=3m,IsActive=true}]});

        await using var check=db.Context();
        var rows=await check.EmployeeShiftAssignments.AsNoTracking().Where(a=>a.WorkShiftId==shiftId).OrderBy(a=>a.AssignmentId).ToListAsync();
        Assert.Single(rows,a=>a.AssignmentId==historicalId&&a.WorkedHours==2m&&!a.IsActive&&a.Note=="locked"&&a.UpdatedAt==historicalUpdatedAt);
        Assert.Single(rows,a=>a.EmployeeId==activeEmployeeId&&a.WorkedHours==3m&&a.IsActive);
    }

    [SqlQaFact]
    public async Task Stale_salary_revision_rejects_same_net_with_different_components()
    {
        int adminId,salaryId;
        await using(var setup=db.Context())
        {
            var admin=User("hr_revision_admin",UserRole.Admin);var employee=Employee("HR-SQL-REV",null);setup.AddRange(admin,employee);await setup.SaveChangesAsync();
            var draft=new SalaryPayment{EmployeeId=employee.EmployeeId,PayMonth=8,PayYear=2026,EmploymentTypeSnapshot=EmploymentType.FullTime,
                BaseSalarySnapshot=10_000_000m,AllowanceAmount=100m,DeductionAmount=50m,NetSalary=10_000_050m,Status=SalaryPaymentStatus.Draft};
            setup.SalaryPayments.Add(draft);await setup.SaveChangesAsync();adminId=admin.UserId;salaryId=draft.SalaryPaymentId;
        }
        var stale=await Revision(salaryId,adminId);
        await Salary(db.Context()).UpdateDraftAsync(salaryId,new UpdateSalaryPaymentDto{AllowanceAmount=200m,DeductionAmount=150m});
        await Assert.ThrowsAsync<ConflictException>(()=>Salary(db.Context()).PayAsync(salaryId,adminId,stale));
        await using var check=db.Context();var row=await check.SalaryPayments.AsNoTracking().SingleAsync(s=>s.SalaryPaymentId==salaryId);
        Assert.Equal(SalaryPaymentStatus.Draft,row.Status);Assert.Null(row.PaidAt);Assert.Null(row.PaidByUserId);Assert.Equal(10_000_050m,row.NetSalary);
    }

    [SqlQaFact]
    public async Task Sequential_shift_create_and_single_update_preserve_distinct_rows_and_assignments()
    {
        int employeeId;
        await using (var setup = db.Context())
        {
            var employee = Employee("HR-SQL-SHIFT-FLOW", null);
            setup.Employees.Add(employee);
            await setup.SaveChangesAsync();
            employeeId = employee.EmployeeId;
        }

        var first = await Shift(db.Context()).CreateAsync(new CreateWorkShiftDto
        {
            ShiftName = "SQL flow morning", WorkDate = new(2027, 1, 11),
            StartTime = new(8, 0), EndTime = new(12, 0)
        });
        await Shift(db.Context()).UpdateAssignmentsAsync(first.WorkShiftId, new UpdateShiftAssignmentsDto
        {
            Assignments = [new() { EmployeeId = employeeId, WorkedHours = 4m, IsActive = true }]
        });
        var second = await Shift(db.Context()).CreateAsync(new CreateWorkShiftDto
        {
            ShiftName = "SQL flow afternoon", WorkDate = new(2027, 1, 11),
            StartTime = new(13, 0), EndTime = new(17, 0)
        });
        var third = await Shift(db.Context()).CreateAsync(new CreateWorkShiftDto
        {
            ShiftName = "SQL flow evening", WorkDate = new(2027, 1, 11),
            StartTime = new(18, 0), EndTime = new(22, 0)
        });

        Assert.Equal(3, new[] { first.WorkShiftId, second.WorkShiftId, third.WorkShiftId }.Distinct().Count());
        await Shift(db.Context()).UpdateAsync(second.WorkShiftId, new UpdateWorkShiftDto
        {
            ShiftName = "SQL flow afternoon updated", WorkDate = new(2027, 1, 11),
            StartTime = new(13, 30), EndTime = new(17, 30)
        });

        await using var check = db.Context();
        var ids = new[] { first.WorkShiftId, second.WorkShiftId, third.WorkShiftId };
        var shifts = await check.WorkShifts.AsNoTracking().Where(item => ids.Contains(item.WorkShiftId))
            .OrderBy(item => item.WorkShiftId).ToListAsync();
        Assert.Equal(3, shifts.Count);
        Assert.Equal("SQL flow morning", shifts.Single(item => item.WorkShiftId == first.WorkShiftId).ShiftName);
        Assert.Equal("SQL flow afternoon updated", shifts.Single(item => item.WorkShiftId == second.WorkShiftId).ShiftName);
        Assert.Equal("SQL flow evening", shifts.Single(item => item.WorkShiftId == third.WorkShiftId).ShiftName);
        var assignment = await check.EmployeeShiftAssignments.AsNoTracking()
            .SingleAsync(item => item.WorkShiftId == first.WorkShiftId && item.EmployeeId == employeeId);
        Assert.True(assignment.IsActive);
        Assert.Equal(4m, assignment.WorkedHours);
    }

    private async Task<IHost> Host()
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(KeyText));
        return await new HostBuilder().ConfigureWebHost(builder => builder.UseTestServer().ConfigureServices(services =>
        {
            services.AddControllers().AddApplicationPart(typeof(EmployeesController).Assembly);
            services.Configure<ApiBehaviorOptions>(o=>o.InvalidModelStateResponseFactory=_=>new BadRequestObjectResult(ApiResponseDto<object>.Error("BAD_REQUEST","Dữ liệu không hợp lệ.")));
            services.AddScoped(_=>db.Context());
            services.AddScoped<IEmployeeRepository,EmployeeRepository>();services.AddScoped<IWorkShiftRepository,WorkShiftRepository>();services.AddScoped<ISalaryPaymentRepository,SalaryPaymentRepository>();services.AddScoped<IUserRepository,UserRepository>();
            services.AddScoped<IUnitOfWork,UnitOfWork>();services.AddScoped<IEmployeeService,BookKiosk.Application.Services.EmployeeService>();services.AddScoped<IWorkShiftService,WorkShiftService>();services.AddScoped<ISalaryPaymentService,SalaryPaymentService>();
            services.AddScoped<ActiveAccountFilter>();services.AddSingleton(TimeProvider.System);
            services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o=>o.TokenValidationParameters=new(){ValidateIssuer=false,ValidateAudience=false,ValidateLifetime=true,ValidateIssuerSigningKey=true,IssuerSigningKey=key});
            services.AddAuthorization();
        }).Configure(app=>{app.UseRouting();app.UseMiddleware<GlobalExceptionHandlerMiddleware>();app.UseAuthentication();app.UseAuthorization();app.UseEndpoints(e=>e.MapControllers());})).StartAsync();
    }

    private static SalaryPaymentService Salary(BookKiosk.Infrastructure.Data.ApplicationDbContext context)=>new(new SalaryPaymentRepository(context),new UserRepository(context),new UnitOfWork(context),TimeProvider.System);
    private async Task<string> Revision(int salaryId,int adminId)
    {
        await using var context=db.Context();
        return (await Salary(context).GetByIdAsync(salaryId,adminId,true)).ConfirmationRevision!;
    }
    private async Task<EmployeeShiftAssignment> Assignment(int assignmentId)
    {
        await using var context=db.Context();
        return await context.EmployeeShiftAssignments.AsNoTracking().SingleAsync(a=>a.AssignmentId==assignmentId);
    }
    private static WorkShiftService Shift(BookKiosk.Infrastructure.Data.ApplicationDbContext context)=>new(new WorkShiftRepository(context),new UserRepository(context),new UnitOfWork(context),TimeProvider.System);
    private static BookKiosk.Application.Services.EmployeeService EmployeeService(BookKiosk.Infrastructure.Data.ApplicationDbContext context)=>new(new EmployeeRepository(context),new UnitOfWork(context));
    private static OrderService Order(BookKiosk.Infrastructure.Data.ApplicationDbContext context)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        { ["HrIdentity:StrictPosAssignment"] = "true" }).Build();
        var responsibility = new EmployeeResponsibilityService(new WorkShiftRepository(context), configuration, TimeProvider.System);
        return new OrderService(new UnitOfWork(context), new OrderRepository(context), new PromotionRepository(context),
            new MemberRepository(context), new PaymentRepository(context), configuration, responsibility);
    }
    private static async Task<CounterCheckoutResponseDto> Checkout(BookKiosk.Infrastructure.Data.ApplicationDbContext context,int assignmentId,int bookId,int cashierId)
    {
        await using (context)
        {
            var orderService = Order(context);
            var quote = await orderService.PreviewCounterAsync(new CheckoutPreviewRequestDto
            {
                Items = [new CheckoutItemDto { BookId = bookId, Quantity = 1 }]
            });
            return await orderService.CheckoutCounterAsync(new CounterCheckoutRequestDto
            {
                AssignmentId=assignmentId,PaymentMethod="Cash",AcceptedQuoteToken=quote.QuoteToken,
                Items=[new CounterCheckoutItemDto{BookId=bookId,Quantity=1}]
            },cashierId);
        }
    }
    private static async Task<(bool Success,Exception? Error)> Capture<T>(Func<Task<T>> action){try{await action();return(true,null);}catch(Exception ex){return(false,ex);}}
    private static User User(string name,UserRole role)=>new(){Username=name,FullName=name,Role=role,IsActive=true,PasswordHash=BCrypt.Net.BCrypt.HashPassword("Password1",4)};
    private static Employee Employee(string code,int? userId)=>new(){EmployeeCode=code,UserId=userId,FullName=code,Position="Staff",EmploymentType=EmploymentType.FullTime,CurrentBaseSalary=10_000_000m,IsActive=true};
    private static SalaryPayment Paid(int employeeId)=>new(){EmployeeId=employeeId,PayMonth=11,PayYear=2026,EmploymentTypeSnapshot=EmploymentType.FullTime,BaseSalarySnapshot=10_000_000m,NetSalary=10_000_000m,Status=SalaryPaymentStatus.Paid,PaidAt=DateTime.UtcNow};
    private static CreateEmployeeDto EmployeeDto(string code,int? userId=null)=>new(){EmployeeCode=code,UserId=userId,FullName=code,Position="Staff",EmploymentType=EmploymentType.FullTime,CurrentBaseSalary=10_000_000m};
    private static UpdateEmployeeDto EmployeeUpdateDto(string code,int? userId=null)=>new(){EmployeeCode=code,UserId=userId,FullName=code,Position="Staff",EmploymentType=EmploymentType.FullTime,CurrentBaseSalary=10_000_000m};
    private static string Token(int id,string role)=>new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(claims:[new Claim(ClaimTypes.NameIdentifier,id.ToString()),new Claim(ClaimTypes.Role,role)],expires:DateTime.UtcNow.AddMinutes(5),signingCredentials:new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(KeyText)),SecurityAlgorithms.HmacSha256)));
}
