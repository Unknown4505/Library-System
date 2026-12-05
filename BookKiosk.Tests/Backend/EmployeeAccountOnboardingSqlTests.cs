using BookKiosk.Application.DTOs.HR;
using BookKiosk.Application.Exceptions;
using BookKiosk.Application.Services;
using BookKiosk.Domain.Entities;
using BookKiosk.Domain.Enums;
using BookKiosk.Infrastructure.Repositories;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace BookKiosk.Tests.Backend;

public sealed class EmployeeAccountOnboardingSqlTests(DisposableSqlQa database) : IClassFixture<DisposableSqlQa>
{
    [SqlQaFact]
    public async Task Lookup_is_sql_filtered_paginated_and_keeps_current_inactive_account_visible()
    {
        var prefix = "lookup_" + Guid.NewGuid().ToString("N")[..8];
        int currentEmployeeId, currentUserId;
        await using (var setup = database.Context())
        {
            var currentUser = User(prefix + "_current", false);
            var linkedElsewhere = User(prefix + "_linked", true);
            var inactiveUnlinked = User(prefix + "_inactive", false);
            setup.Users.AddRange(currentUser, linkedElsewhere, inactiveUnlinked);
            for (var i = 0; i < 12; i++) setup.Users.Add(User($"{prefix}_eligible_{i:00}", true));
            await setup.SaveChangesAsync();
            var employee = Employee(prefix + "-CURRENT", currentUser.UserId);
            var other = Employee(prefix + "-OTHER", linkedElsewhere.UserId);
            setup.Employees.AddRange(employee, other);
            await setup.SaveChangesAsync();
            currentEmployeeId = employee.EmployeeId;
            currentUserId = currentUser.UserId;
        }

        await using var context = database.Context();
        var service = new EmployeeService(new EmployeeRepository(context), new UnitOfWork(context));
        var first = await service.GetAccountCandidatesAsync(new EmployeeAccountLookupFilterDto { Keyword = prefix, CurrentEmployeeId = currentEmployeeId, Page = 1, PageSize = 5 });
        var last = await service.GetAccountCandidatesAsync(new EmployeeAccountLookupFilterDto { Keyword = prefix, CurrentEmployeeId = currentEmployeeId, Page = 3, PageSize = 5 });
        var currentResult = await service.GetAccountCandidatesAsync(new EmployeeAccountLookupFilterDto { Keyword = prefix + "_current", CurrentEmployeeId = currentEmployeeId, Page = 1, PageSize = 5 });

        first.TotalCount.Should().Be(13);
        first.Items.Should().HaveCount(5);
        last.Items.Should().HaveCount(3);
        currentResult.Items.Should().ContainSingle(item => item.UserId == currentUserId && !item.IsActive && item.IsEligible);
        first.Items.Concat(last.Items).Should().NotContain(item => item.Username.EndsWith("_linked") || item.Username.EndsWith("_inactive"));
    }

    [SqlQaFact]
    public async Task Link_unlink_duplicate_and_paid_salary_privacy_are_enforced_on_sql_server()
    {
        var prefix = "link_" + Guid.NewGuid().ToString("N")[..8];
        int employeeId, otherEmployeeId, activeUserId, replacementUserId;
        await using (var setup = database.Context())
        {
            var active = User(prefix + "_active", true);
            var replacement = User(prefix + "_replacement", true);
            var inactive = User(prefix + "_inactive", false);
            setup.Users.AddRange(active, replacement, inactive);
            await setup.SaveChangesAsync();
            var employee = Employee(prefix + "-ONE", null);
            var other = Employee(prefix + "-TWO", null);
            setup.Employees.AddRange(employee, other);
            await setup.SaveChangesAsync();
            employeeId = employee.EmployeeId; otherEmployeeId = other.EmployeeId;
            activeUserId = active.UserId; replacementUserId = replacement.UserId;
        }

        await Update(employeeId, prefix + "-ONE", activeUserId);
        await using (var verify = database.Context())
            (await verify.Employees.AsNoTracking().SingleAsync(item => item.EmployeeId == employeeId)).UserId.Should().Be(activeUserId);

        var duplicate = () => Update(otherEmployeeId, prefix + "-TWO", activeUserId);
        await duplicate.Should().ThrowAsync<ConflictException>();

        await Update(employeeId, prefix + "-ONE", null);
        await Update(employeeId, prefix + "-ONE", activeUserId);
        await using (var setupPaid = database.Context())
        {
            setupPaid.SalaryPayments.Add(new SalaryPayment
            {
                EmployeeId = employeeId, PayMonth = 11, PayYear = 2026, BaseSalarySnapshot = 10_000_000m,
                EmploymentTypeSnapshot = EmploymentType.FullTime, NetSalary = 10_000_000m,
                Status = SalaryPaymentStatus.Paid, PaidAt = DateTime.UtcNow
            });
            await setupPaid.SaveChangesAsync();
        }

        Func<Task> unlinkPaid = () => Update(employeeId, prefix + "-ONE", null);
        Func<Task> relinkPaid = () => Update(employeeId, prefix + "-ONE", replacementUserId);
        await unlinkPaid.Should().ThrowAsync<ConflictException>().WithMessage("*Paid*");
        await relinkPaid.Should().ThrowAsync<ConflictException>().WithMessage("*Paid*");

        await using var privacy = database.Context();
        var salaries = new SalaryPaymentRepository(privacy);
        var activeSalary = await salaries.GetOwnPaidPagedAsync(activeUserId, 1, 10, null, null);
        activeSalary.Items.Should().ContainSingle(item => item.EmployeeId == employeeId);
        activeSalary.TotalCount.Should().Be(1);
        var replacementSalary = await salaries.GetOwnPaidPagedAsync(replacementUserId, 1, 10, null, null);
        replacementSalary.Items.Should().BeEmpty();
        replacementSalary.TotalCount.Should().Be(0);
    }

    private async Task Update(int employeeId, string code, int? userId)
    {
        await using var context = database.Context();
        await new EmployeeService(new EmployeeRepository(context), new UnitOfWork(context)).UpdateAsync(employeeId, new UpdateEmployeeDto
        {
            EmployeeCode = code, FullName = code, Position = "Nhân viên", UserId = userId,
            EmploymentType = EmploymentType.FullTime, CurrentBaseSalary = 10_000_000m
        });
    }

    private static User User(string username, bool active) => new()
    {
        Username = username, FullName = username, PasswordHash = "qa-not-a-real-password", Role = UserRole.Staff, IsActive = active
    };

    private static Employee Employee(string code, int? userId) => new()
    {
        EmployeeCode = code, UserId = userId, FullName = code, Position = "Nhân viên",
        EmploymentType = EmploymentType.FullTime, CurrentBaseSalary = 10_000_000m, IsActive = true
    };
}
