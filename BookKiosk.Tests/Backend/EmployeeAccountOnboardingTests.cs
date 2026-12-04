using BookKiosk.Application.DTOs.HR;
using BookKiosk.Application.Exceptions;
using BookKiosk.Application.Interfaces.Repositories;
using BookKiosk.Application.Services;
using BookKiosk.Domain.Entities;
using BookKiosk.Domain.Enums;
using FluentAssertions;
using Moq;

namespace BookKiosk.Tests.Backend;

public sealed class EmployeeAccountOnboardingTests
{
    [Fact]
    public async Task Lookup_maps_only_repository_candidates_and_marks_current_inactive_link_eligible()
    {
        var repository = new Mock<IEmployeeRepository>();
        repository.Setup(item => item.GetAccountCandidatesAsync(1, 10, "an", 12)).ReturnsAsync((
            new List<EmployeeAccountCandidate>
            {
                new(new User { UserId = 4, Username = "an", FullName = "An", Role = UserRole.Staff, IsActive = true }, null),
                new(new User { UserId = 9, Username = "old", FullName = "Old", Role = UserRole.Manager, IsActive = false }, 12)
            }, 2));

        var result = await new EmployeeService(repository.Object, Unit().Object)
            .GetAccountCandidatesAsync(new EmployeeAccountLookupFilterDto { Keyword = "an", CurrentEmployeeId = 12, Page = 1, PageSize = 10 });

        result.Items.Should().HaveCount(2).And.OnlyContain(item => item.IsEligible);
        result.Items.Single(item => item.UserId == 9).IsActive.Should().BeFalse();
        result.Items.Should().OnlyContain(item => !string.IsNullOrEmpty(item.Username));
    }

    [Fact]
    public async Task New_link_rejects_inactive_or_already_linked_account()
    {
        var inactive = new Mock<IEmployeeRepository>();
        inactive.Setup(item => item.UserExistsAsync(7)).ReturnsAsync(true);
        inactive.Setup(item => item.UserExistsAndActiveAsync(7)).ReturnsAsync(false);
        var inactiveAction = () => new EmployeeService(inactive.Object, Unit().Object).CreateAsync(Dto(7));
        await inactiveAction.Should().ThrowAsync<ConflictException>().WithMessage("*đang hoạt động*");

        var duplicate = new Mock<IEmployeeRepository>();
        duplicate.Setup(item => item.UserExistsAsync(7)).ReturnsAsync(true);
        duplicate.Setup(item => item.UserExistsAndActiveAsync(7)).ReturnsAsync(true);
        duplicate.Setup(item => item.UserAlreadyLinkedAsync(7, null)).ReturnsAsync(true);
        var duplicateAction = () => new EmployeeService(duplicate.Object, Unit().Object).CreateAsync(Dto(7));
        await duplicateAction.Should().ThrowAsync<ConflictException>().WithMessage("*nhân viên khác*");
    }

    [Fact]
    public async Task Existing_link_can_be_retained_even_if_account_is_now_inactive()
    {
        var repository = new Mock<IEmployeeRepository>();
        var employee = Employee(7);
        repository.Setup(item => item.GetByIdAsync(3, true)).ReturnsAsync(employee);
        repository.Setup(item => item.GetByIdAsync(3, false)).ReturnsAsync(employee);
        var unit = Unit();

        var result = await new EmployeeService(repository.Object, unit.Object).UpdateAsync(3, UpdateDto(7));

        result.UserId.Should().Be(7);
        repository.Verify(item => item.UserExistsAndActiveAsync(It.IsAny<int>()), Times.Never);
        unit.Verify(item => item.CommitAsync(), Times.Once);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(8)]
    public async Task Paid_salary_history_blocks_unlink_or_relink(int? replacementUserId)
    {
        var repository = new Mock<IEmployeeRepository>();
        repository.Setup(item => item.GetByIdAsync(3, true)).ReturnsAsync(Employee(7));
        repository.Setup(item => item.HasPaidSalaryPaymentAsync(3)).ReturnsAsync(true);
        var unit = Unit();

        var action = () => new EmployeeService(repository.Object, unit.Object).UpdateAsync(3, UpdateDto(replacementUserId));

        await action.Should().ThrowAsync<ConflictException>().WithMessage("*lịch sử lương Paid*");
        unit.Verify(item => item.RollbackAsync(), Times.Once);
        unit.Verify(item => item.SaveChangesAsync(), Times.Never);
    }

    private static Mock<IUnitOfWork> Unit()
    {
        var unit = new Mock<IUnitOfWork>();
        unit.Setup(item => item.BeginTransactionAsync(It.IsAny<System.Data.IsolationLevel>())).Returns(Task.CompletedTask);
        unit.Setup(item => item.CommitAsync()).Returns(Task.CompletedTask);
        unit.Setup(item => item.RollbackAsync()).Returns(Task.CompletedTask);
        unit.Setup(item => item.SaveChangesAsync()).ReturnsAsync(1);
        return unit;
    }

    private static CreateEmployeeDto Dto(int? userId) => new()
    {
        EmployeeCode = "NV-ACCOUNT", FullName = "Nhân viên", Position = "Nhân viên", UserId = userId,
        EmploymentType = EmploymentType.FullTime, CurrentBaseSalary = 10_000_000m
    };

    private static UpdateEmployeeDto UpdateDto(int? userId) => new()
    {
        EmployeeCode = "NV-ACCOUNT", FullName = "Nhân viên", Position = "Nhân viên", UserId = userId,
        EmploymentType = EmploymentType.FullTime, CurrentBaseSalary = 10_000_000m
    };

    private static Employee Employee(int userId) => new()
    {
        EmployeeId = 3, EmployeeCode = "NV-ACCOUNT", FullName = "Nhân viên", Position = "Nhân viên",
        UserId = userId, User = new User { UserId = userId, Username = "staff", FullName = "Nhân viên", Role = UserRole.Staff, IsActive = false },
        EmploymentType = EmploymentType.FullTime, CurrentBaseSalary = 10_000_000m, IsActive = true
    };
}
