using BookKiosk.Application.DTOs.HR;
using BookKiosk.Application.Exceptions;
using BookKiosk.Application.Interfaces.Repositories;
using BookKiosk.Application.Services;
using BookKiosk.Domain.Entities;
using BookKiosk.Domain.Enums;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Moq;

namespace BookKiosk.Tests.Backend;

public sealed class MiniHrBackendTests
{
    [Fact]
    public void Shift_overnight_duration_uses_start_date_and_end_exclusive_policy()
    {
        HrTimePolicy.DurationHours(new DateOnly(2026, 11, 30), new TimeOnly(22, 0), new TimeOnly(6, 0))
            .Should().Be(8m);
    }

    [Fact]
    public async Task Shift_equal_start_end_is_rejected_pending_24_hour_policy()
    {
        var service = ShiftService(new Mock<IWorkShiftRepository>());
        var action = () => service.CreateAsync(new CreateWorkShiftDto
        {
            ShiftName = "Ca 24h",
            WorkDate = new DateOnly(2026, 11, 30),
            StartTime = new TimeOnly(8, 0),
            EndTime = new TimeOnly(8, 0)
        });
        await action.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task Shift_duplicate_employee_assignment_is_rejected_atomically()
    {
        var service = ShiftService(new Mock<IWorkShiftRepository>());
        var action = () => service.UpdateAssignmentsAsync(1, new UpdateShiftAssignmentsDto
        {
            Assignments =
            [
                new() { EmployeeId = 7 },
                new() { EmployeeId = 7 }
            ]
        });
        await action.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task Shift_worked_hours_cannot_exceed_shift_duration()
    {
        var repo = new Mock<IWorkShiftRepository>();
        repo.Setup(r => r.GetByIdAsync(1, true)).ReturnsAsync(new WorkShift
        {
            WorkShiftId = 1, ShiftName = "Sáng", WorkDate = new(2026, 11, 30),
            StartTime = new(8, 0), EndTime = new(12, 0), Status = WorkShiftStatus.Open
        });
        repo.Setup(r => r.EmployeeExistsAndActiveAsync(7)).ReturnsAsync(true);
        var service = ShiftService(repo);
        var action = () => service.UpdateAssignmentsAsync(1, new UpdateShiftAssignmentsDto
        {
            Assignments = [new() { EmployeeId = 7, WorkedHours = 4.01m }]
        });
        await action.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task Employee_create_normalizes_code_and_preserves_null_salary()
    {
        var repo = new Mock<IEmployeeRepository>();
        var unit = UnitOfWork();
        repo.Setup(r => r.AddAsync(It.IsAny<Employee>())).Returns(Task.CompletedTask);
        var service = new EmployeeService(repo.Object, unit.Object);

        var result = await service.CreateAsync(new CreateEmployeeDto
        {
            EmployeeCode = " nv-01 ", FullName = " Nguyễn An ", Position = " Staff ",
            EmploymentType = EmploymentType.PartTime, HourlyRate = null
        });

        result.EmployeeCode.Should().Be("NV-01");
        result.HourlyRate.Should().BeNull();
        unit.Verify(u => u.SaveChangesAsync(), Times.Once);
    }

    [Fact]
    public async Task Employee_duplicate_code_returns_conflict()
    {
        var repo = new Mock<IEmployeeRepository>();
        repo.Setup(r => r.EmployeeCodeExistsAsync("NV-01", null)).ReturnsAsync(true);
        var service = new EmployeeService(repo.Object, UnitOfWork().Object);
        var action = () => service.CreateAsync(new CreateEmployeeDto
        {
            EmployeeCode = "NV-01", FullName = "Nguyễn An", Position = "Staff",
            EmploymentType = EmploymentType.FullTime, CurrentBaseSalary = 10_000_000m
        });
        await action.Should().ThrowAsync<ConflictException>();
    }

    [Fact]
    public async Task Salary_full_time_snapshots_server_salary_and_calculates_net()
    {
        var repo = new Mock<ISalaryPaymentRepository>();
        var employee = Employee(1, EmploymentType.FullTime, baseSalary: 10_000_000m);
        SalaryPayment? stored = null;
        repo.Setup(r => r.GetEmployeeAsync(1)).ReturnsAsync(employee);
        repo.Setup(r => r.AddAsync(It.IsAny<SalaryPayment>())).Callback<SalaryPayment>(p =>
        {
            p.SalaryPaymentId = 11; p.Employee = employee; stored = p;
        }).Returns(Task.CompletedTask);
        repo.Setup(r => r.GetByIdAsync(11, false)).ReturnsAsync(() => stored);
        var service = SalaryService(repo);

        var result = await service.CreateAsync(new CreateSalaryPaymentDto
        { EmployeeId = 1, PayMonth = 11, PayYear = 2026, AllowanceAmount = 500_000m, DeductionAmount = 100_000m });

        result.BaseSalarySnapshot.Should().Be(10_000_000m);
        result.NetSalary.Should().Be(10_400_000m);
        result.WorkedHoursSnapshot.Should().BeNull();
    }

    [Fact]
    public async Task Salary_part_time_rounds_once_away_from_zero()
    {
        var repo = new Mock<ISalaryPaymentRepository>();
        var employee = Employee(2, EmploymentType.PartTime, hourlyRate: 10_001m);
        SalaryPayment? stored = null;
        repo.Setup(r => r.GetEmployeeAsync(2)).ReturnsAsync(employee);
        repo.Setup(r => r.SumFinalizedHoursAsync(2, 11, 2026)).ReturnsAsync(2.5m);
        repo.Setup(r => r.AddAsync(It.IsAny<SalaryPayment>())).Callback<SalaryPayment>(p =>
        { p.SalaryPaymentId = 12; p.Employee = employee; stored = p; }).Returns(Task.CompletedTask);
        repo.Setup(r => r.GetByIdAsync(12, false)).ReturnsAsync(() => stored);
        var result = await SalaryService(repo).CreateAsync(new CreateSalaryPaymentDto
        { EmployeeId = 2, PayMonth = 11, PayYear = 2026 });

        result.BaseSalarySnapshot.Should().Be(25_003m);
        result.WorkedHoursSnapshot.Should().Be(2.5m);
    }

    [Fact]
    public async Task Salary_pay_rejects_stale_draft_when_source_salary_changed()
    {
        var repo = new Mock<ISalaryPaymentRepository>();
        var employee = Employee(1, EmploymentType.FullTime, baseSalary: 11_000_000m);
        repo.Setup(r => r.GetByIdAsync(9, false)).ReturnsAsync(new SalaryPayment
        {
            SalaryPaymentId = 9, EmployeeId = 1, Status = SalaryPaymentStatus.Draft,
            EmploymentTypeSnapshot = EmploymentType.FullTime, BaseSalarySnapshot = 10_000_000m,
            NetSalary = 10_000_000m, Employee = employee
        });
        repo.Setup(r => r.GetEmployeeAsync(1)).ReturnsAsync(employee);
        var users = new Mock<IUserRepository>();
        users.Setup(r => r.GetByIdAsync(99)).ReturnsAsync(new User { UserId = 99, IsActive = true, Role = UserRole.Admin });
        var service = new SalaryPaymentService(repo.Object, users.Object, UnitOfWork().Object, TimeProvider.System);

        Func<Task> action = () => service.PayAsync(9, 99);
        await action.Should().ThrowAsync<ConflictException>();
    }

    [Fact]
    public async Task Kiosk_identity_rejects_wrong_device_secret()
    {
        var repo = new Mock<IWorkShiftRepository>();
        var service = Responsibility(repo, new Dictionary<string, string?>
        {
            ["HrIdentity:KioskCredentials:1"] = "secret-a"
        });
        Func<Task> action = () => service.ResolveKioskAsync(1, "secret-b");
        await action.Should().ThrowAsync<UnauthorizedAccessException>();
        repo.Verify(r => r.GetValidKioskAssignmentsAsync(It.IsAny<int>(), It.IsAny<DateTime>()), Times.Never);
    }

    [Fact]
    public async Task Kiosk_identity_requires_exactly_one_valid_assignment_and_returns_snapshot()
    {
        var repo = new Mock<IWorkShiftRepository>();
        repo.Setup(r => r.KioskExistsAsync(1)).ReturnsAsync(true);
        repo.Setup(r => r.GetValidKioskAssignmentsAsync(1, It.IsAny<DateTime>())).ReturnsAsync([
            new EmployeeShiftAssignment
            {
                AssignmentId = 8, EmployeeId = 2, AssignedKioskId = 1,
                Employee = Employee(2, EmploymentType.FullTime, baseSalary: 1m)
            }
        ]);
        var result = await Responsibility(repo, new Dictionary<string, string?>
        { ["HrIdentity:KioskCredentials:1"] = "secret-a" }).ResolveKioskAsync(1, "secret-a");

        result.Should().NotBeNull();
        result!.AssignmentId.Should().Be(8);
        result.EmployeeCode.Should().Be("NV-02");
    }

    [Fact]
    public async Task Strict_pos_mode_rejects_legacy_checkout_without_assignment()
    {
        var service = Responsibility(new Mock<IWorkShiftRepository>(), new Dictionary<string, string?>
        { ["HrIdentity:StrictPosAssignment"] = "true" });
        Func<Task> action = () => service.ResolvePosAsync(null);
        await action.Should().ThrowAsync<ConflictException>();
    }

    private static WorkShiftService ShiftService(Mock<IWorkShiftRepository> repository) =>
        new(repository.Object, new Mock<IUserRepository>().Object, UnitOfWork().Object, TimeProvider.System);

    private static SalaryPaymentService SalaryService(Mock<ISalaryPaymentRepository> repository) =>
        new(repository.Object, new Mock<IUserRepository>().Object, UnitOfWork().Object, TimeProvider.System);

    private static EmployeeResponsibilityService Responsibility(Mock<IWorkShiftRepository> repository, Dictionary<string, string?> values) =>
        new(repository.Object, new ConfigurationBuilder().AddInMemoryCollection(values).Build(), TimeProvider.System);

    private static Mock<IUnitOfWork> UnitOfWork()
    {
        var unit = new Mock<IUnitOfWork>();
        unit.Setup(u => u.BeginTransactionAsync(It.IsAny<System.Data.IsolationLevel>())).Returns(Task.CompletedTask);
        unit.Setup(u => u.SaveChangesAsync()).ReturnsAsync(1);
        unit.Setup(u => u.CommitAsync()).Returns(Task.CompletedTask);
        unit.Setup(u => u.RollbackAsync()).Returns(Task.CompletedTask);
        return unit;
    }

    private static Employee Employee(int id, EmploymentType type, decimal? baseSalary = null, decimal? hourlyRate = null) => new()
    {
        EmployeeId = id, EmployeeCode = $"NV-{id:00}", FullName = $"Nhân viên {id}", Position = "Staff",
        EmploymentType = type, CurrentBaseSalary = baseSalary, HourlyRate = hourlyRate, IsActive = true
    };
}
