extern alias BackendApi;

using BookKiosk.Application.DTOs.Common;
using BookKiosk.Application.DTOs.HR;
using BookKiosk.Application.Exceptions;
using BookKiosk.Application.Interfaces.Repositories;
using BookKiosk.Application.Services;
using ActiveAccountFilter = BackendApi::BookKiosk.API.Filters.ActiveAccountFilter;
using SalaryPaymentsController = BackendApi::BookKiosk.API.Controllers.SalaryPaymentsController;
using BookKiosk.Domain.Entities;
using BookKiosk.Domain.Enums;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using System.Security.Claims;
using Moq;

namespace BookKiosk.Tests.Backend;

public sealed class MiniHrBackendTests
{
    [Fact]
    public async Task Stale_admin_jwt_is_rejected_when_database_role_is_staff()
    {
        var users = new Mock<IUserRepository>();
        users.Setup(r => r.GetByIdAsync(7)).ReturnsAsync(new User { UserId = 7, IsActive = true, Role = UserRole.Staff });
        var http = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([
                new Claim(ClaimTypes.NameIdentifier, "7"),
                new Claim(ClaimTypes.Role, "Admin")
            ], "test"))
        };
        var descriptor = new ActionDescriptor { EndpointMetadata = [new AuthorizeAttribute { Roles = "Admin" }] };
        var actionContext = new ActionContext(http, new RouteData(), descriptor);
        var context = new ActionExecutingContext(actionContext, [], new Dictionary<string, object?>(), new object());
        var nextCalled = false;

        await new ActiveAccountFilter(users.Object).OnActionExecutionAsync(context, () =>
        {
            nextCalled = true;
            return Task.FromResult(new ActionExecutedContext(actionContext, [], new object()));
        });

        context.Result.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(403);
        nextCalled.Should().BeFalse();
    }

    [Fact]
    public async Task Salary_detail_uses_current_database_role_instead_of_stale_jwt_role()
    {
        var service = new Mock<ISalaryPaymentService>();
        service.Setup(s => s.GetByIdAsync(3, 7, false)).ReturnsAsync(new SalaryPaymentDto { SalaryPaymentId = 3 });
        var controller = new SalaryPaymentsController(service.Object)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        controller.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity([
            new Claim(ClaimTypes.NameIdentifier, "7"), new Claim(ClaimTypes.Role, "Admin")
        ], "test"));
        controller.HttpContext.Items[ActiveAccountFilter.CurrentRoleItemKey] = UserRole.Staff;

        await controller.GetById(3);

        service.Verify(s => s.GetByIdAsync(3, 7, false), Times.Once);
        service.Verify(s => s.GetByIdAsync(3, 7, true), Times.Never);
    }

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
    public async Task Shift_update_cannot_shrink_below_existing_worked_hours()
    {
        var repo = new Mock<IWorkShiftRepository>();
        repo.Setup(r => r.GetByIdAsync(1, true)).ReturnsAsync(ShiftWithAssignment(8m));
        var action = () => ShiftService(repo).UpdateAsync(1, new UpdateWorkShiftDto
        {
            ShiftName = "Ca rút ngắn", WorkDate = new(2026, 11, 30),
            StartTime = new(8, 0), EndTime = new(12, 0)
        });
        await action.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task Shift_update_rejects_employee_overlap_after_time_change()
    {
        var repo = new Mock<IWorkShiftRepository>();
        repo.Setup(r => r.GetByIdAsync(1, true)).ReturnsAsync(ShiftWithAssignment(4m));
        repo.Setup(r => r.HasOverlappingAssignmentAsync(7, It.IsAny<DateOnly>(), It.IsAny<TimeOnly>(), It.IsAny<TimeOnly>(), 1)).ReturnsAsync(true);
        var action = () => ShiftService(repo).UpdateAsync(1, new UpdateWorkShiftDto
        {
            ShiftName = "Ca đổi", WorkDate = new(2026, 11, 30), StartTime = new(7, 0), EndTime = new(12, 0)
        });
        await action.Should().ThrowAsync<ConflictException>();
    }

    [Fact]
    public async Task Paid_period_rejects_new_active_assignment()
    {
        var repo = new Mock<IWorkShiftRepository>();
        repo.Setup(r => r.GetByIdAsync(1, true)).ReturnsAsync(new WorkShift
        {
            WorkShiftId=1,ShiftName="Sáng",WorkDate=new(2026,11,30),StartTime=new(8,0),EndTime=new(12,0),Status=WorkShiftStatus.Open
        });
        repo.Setup(r => r.EmployeeExistsAndActiveAsync(7)).ReturnsAsync(true);
        repo.Setup(r => r.PeriodHasPaidSalaryAsync(7,11,2026)).ReturnsAsync(true);
        var action=()=>ShiftService(repo).UpdateAssignmentsAsync(1,new UpdateShiftAssignmentsDto
        {Assignments=[new(){EmployeeId=7,WorkedHours=4m,IsActive=true}]});
        await action.Should().ThrowAsync<ConflictException>();
    }

    [Fact]
    public async Task Paid_period_rejects_finalize_that_would_add_hours()
    {
        var repo = new Mock<IWorkShiftRepository>();
        repo.Setup(r => r.GetByIdAsync(1, true)).ReturnsAsync(ShiftWithAssignment(8m));
        var users = new Mock<IUserRepository>();
        users.Setup(r => r.GetByIdAsync(99)).ReturnsAsync(new User{UserId=99,IsActive=true,Role=UserRole.Admin});
        repo.Setup(r => r.PeriodHasPaidSalaryAsync(7,11,2026)).ReturnsAsync(true);
        var service=new WorkShiftService(repo.Object,users.Object,UnitOfWork().Object,TimeProvider.System);
        var action=()=>service.FinalizeAsync(1,99);
        await action.Should().ThrowAsync<ConflictException>();
        repo.Verify(r=>r.TryFinalizeAsync(It.IsAny<int>(),It.IsAny<int>(),It.IsAny<DateTime>()),Times.Never);
    }

    [Fact]
    public async Task Null_assignment_item_returns_validation_error_instead_of_null_reference()
    {
        var dto=new UpdateShiftAssignmentsDto();
        dto.Assignments.Add(null!);
        var action=()=>ShiftService(new Mock<IWorkShiftRepository>()).UpdateAssignmentsAsync(1,dto);
        await action.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task Full_replacement_preserves_inactive_history_while_updating_active_employee()
    {
        var historical = new EmployeeShiftAssignment
        {
            AssignmentId=10,EmployeeId=1,AssignedKioskId=2,WorkedHours=3m,IsActive=false,Note="history",
            UpdatedAt=new DateTime(2026,11,1,0,0,0,DateTimeKind.Utc),Employee=Employee(1,EmploymentType.PartTime,hourlyRate:1m)
        };
        historical.Employee.IsActive=false;
        var active = new EmployeeShiftAssignment { AssignmentId=11,EmployeeId=2,WorkedHours=2m,IsActive=true,Employee=Employee(2,EmploymentType.PartTime,hourlyRate:1m) };
        var shift = new WorkShift { WorkShiftId=1,ShiftName="Ca",WorkDate=new(2026,12,1),StartTime=new(8,0),EndTime=new(12,0),Status=WorkShiftStatus.Open,Assignments=[historical,active] };
        var repo = new Mock<IWorkShiftRepository>();
        repo.Setup(r=>r.GetByIdAsync(1,true)).ReturnsAsync(shift);
        repo.Setup(r=>r.GetByIdAsync(1,false)).ReturnsAsync(shift);
        repo.Setup(r=>r.EmployeeExistsAndActiveAsync(2)).ReturnsAsync(true);

        await ShiftService(repo).UpdateAssignmentsAsync(1,new UpdateShiftAssignmentsDto{Assignments=
        [
            new(){EmployeeId=1,AssignedKioskId=2,WorkedHours=3m,IsActive=false,Note="history"},
            new(){EmployeeId=2,WorkedHours=4m,IsActive=true}
        ]});

        historical.UpdatedAt.Should().Be(new DateTime(2026,11,1,0,0,0,DateTimeKind.Utc));
        historical.WorkedHours.Should().Be(3m);
        active.WorkedHours.Should().Be(4m);
        repo.Verify(r=>r.EmployeeExistsAndActiveAsync(1),Times.Never);
    }

    [Fact]
    public async Task Full_replacement_rejects_mutation_of_inactive_history()
    {
        var historical=new EmployeeShiftAssignment{AssignmentId=10,EmployeeId=1,WorkedHours=3m,IsActive=false,Employee=Employee(1,EmploymentType.PartTime,hourlyRate:1m)};
        historical.Employee.IsActive=false;
        var shift=new WorkShift{WorkShiftId=1,ShiftName="Ca",WorkDate=new(2026,12,1),StartTime=new(8,0),EndTime=new(12,0),Status=WorkShiftStatus.Open,Assignments=[historical]};
        var repo=new Mock<IWorkShiftRepository>();repo.Setup(r=>r.GetByIdAsync(1,true)).ReturnsAsync(shift);
        var action=()=>ShiftService(repo).UpdateAssignmentsAsync(1,new UpdateShiftAssignmentsDto{Assignments=[new(){EmployeeId=1,WorkedHours=4m,IsActive=false}]});
        await action.Should().ThrowAsync<ConflictException>().WithMessage("*lịch sử*");
    }

    [Theory]
    [InlineData(int.MaxValue,100)]
    [InlineData(int.MaxValue,int.MaxValue)]
    [InlineData(int.MaxValue,1)]
    [InlineData(0,0)]
    public void Pagination_guard_never_overflows_skip(int page,int pageSize)
    {
        var normalized=PaginationGuard.Normalize(page,pageSize);
        var offset=PaginationGuard.Offset(normalized.Page,normalized.PageSize);
        normalized.Page.Should().BeGreaterThan(0);
        normalized.PageSize.Should().BeInRange(1,100);
        offset.Should().BeGreaterThanOrEqualTo(0);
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
    public async Task Employee_deactivation_is_blocked_when_open_assignment_exists()
    {
        var repo = new Mock<IEmployeeRepository>();
        repo.Setup(r => r.GetByIdAsync(7, true)).ReturnsAsync(Employee(7, EmploymentType.FullTime, baseSalary: 10_000_000m));
        repo.Setup(r => r.HasActiveAssignmentsAsync(7)).ReturnsAsync(true);

        var action = () => new EmployeeService(repo.Object, UnitOfWork().Object).UpdateStatusAsync(7, false);

        await action.Should().ThrowAsync<ConflictException>().WithMessage("*ca Open*");
        repo.Verify(r => r.HasDraftSalaryPaymentAsync(It.IsAny<int>()), Times.Never);
    }

    [Fact]
    public async Task Employee_deactivation_is_blocked_when_unpaid_draft_exists()
    {
        var repo = new Mock<IEmployeeRepository>();
        repo.Setup(r => r.GetByIdAsync(7, true)).ReturnsAsync(Employee(7, EmploymentType.FullTime, baseSalary: 10_000_000m));
        repo.Setup(r => r.HasDraftSalaryPaymentAsync(7)).ReturnsAsync(true);

        var action = () => new EmployeeService(repo.Object, UnitOfWork().Object).UpdateStatusAsync(7, false);

        await action.Should().ThrowAsync<ConflictException>().WithMessage("*Draft*");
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

        var revision=(await service.GetByIdAsync(9,99,true)).ConfirmationRevision!;
        Func<Task> action = () => service.PayAsync(9, 99, revision);
        await action.Should().ThrowAsync<ConflictException>();
    }

    [Fact]
    public async Task Salary_create_rejects_inactive_employee()
    {
        var repo = new Mock<ISalaryPaymentRepository>();
        var employee = Employee(1, EmploymentType.FullTime, baseSalary: 10_000_000m);
        employee.IsActive = false;
        repo.Setup(r => r.GetEmployeeAsync(1)).ReturnsAsync(employee);

        var action = () => SalaryService(repo).CreateAsync(new CreateSalaryPaymentDto
        { EmployeeId = 1, PayMonth = 11, PayYear = 2026 });

        await action.Should().ThrowAsync<ConflictException>().WithMessage("*không thể phát sinh*");
    }

    [Fact]
    public async Task Salary_existing_valid_draft_can_be_paid_after_employee_is_inactive()
    {
        var repo = new Mock<ISalaryPaymentRepository>();
        var employee = Employee(1, EmploymentType.FullTime, baseSalary: 10_000_000m);
        employee.IsActive = false;
        var draft = new SalaryPayment
        {
            SalaryPaymentId = 9, EmployeeId = 1, Status = SalaryPaymentStatus.Draft,
            EmploymentTypeSnapshot = EmploymentType.FullTime, BaseSalarySnapshot = 10_000_000m,
            NetSalary = 10_000_000m, Employee = employee
        };
        var paid = new SalaryPayment
        {
            SalaryPaymentId = 9, EmployeeId = 1, Status = SalaryPaymentStatus.Paid,
            EmploymentTypeSnapshot = EmploymentType.FullTime, BaseSalarySnapshot = 10_000_000m,
            NetSalary = 10_000_000m, Employee = employee
        };
        repo.SetupSequence(r => r.GetByIdAsync(9, false)).ReturnsAsync(draft).ReturnsAsync(draft).ReturnsAsync(paid);
        repo.Setup(r => r.GetEmployeeAsync(1)).ReturnsAsync(employee);
        repo.Setup(r => r.TryPayAsync(draft, 99, It.IsAny<DateTime>())).ReturnsAsync(true);
        var users = new Mock<IUserRepository>();
        users.Setup(r => r.GetByIdAsync(99)).ReturnsAsync(new User { UserId = 99, IsActive = true, Role = UserRole.Admin });

        var service = new SalaryPaymentService(repo.Object, users.Object, UnitOfWork().Object, TimeProvider.System);
        var revision=(await service.GetByIdAsync(9,99,true)).ConfirmationRevision!;
        var result = await service.PayAsync(9, 99, revision);

        result.Status.Should().Be(SalaryPaymentStatus.Paid);
    }

    [Fact]
    public async Task Salary_pay_rejects_stale_revision_when_components_change_but_net_is_same()
    {
        var employee=Employee(1,EmploymentType.FullTime,baseSalary:10_000_000m);
        var draft=new SalaryPayment{SalaryPaymentId=9,EmployeeId=1,Status=SalaryPaymentStatus.Draft,EmploymentTypeSnapshot=EmploymentType.FullTime,
            BaseSalarySnapshot=10_000_000m,AllowanceAmount=100m,DeductionAmount=50m,NetSalary=10_000_050m,Employee=employee};
        var repo=new Mock<ISalaryPaymentRepository>();repo.Setup(r=>r.GetByIdAsync(9,false)).ReturnsAsync(draft);repo.Setup(r=>r.GetEmployeeAsync(1)).ReturnsAsync(employee);
        var users=new Mock<IUserRepository>();users.Setup(r=>r.GetByIdAsync(99)).ReturnsAsync(new User{UserId=99,IsActive=true,Role=UserRole.Admin});
        var service=new SalaryPaymentService(repo.Object,users.Object,UnitOfWork().Object,TimeProvider.System);
        var stale=(await service.GetByIdAsync(9,99,true)).ConfirmationRevision!;
        draft.AllowanceAmount=200m;draft.DeductionAmount=150m;draft.UpdatedAt=DateTime.UtcNow;

        var action=()=>service.PayAsync(9,99,stale);
        await action.Should().ThrowAsync<ConflictException>().WithMessage("*thay đổi*");
        repo.Verify(r=>r.TryPayAsync(It.IsAny<SalaryPayment>(),It.IsAny<int>(),It.IsAny<DateTime>()),Times.Never);
    }

    [Fact]
    public async Task Salary_edit_revision_survives_SQL_datetime2_rehydration_and_can_pay_immediately()
    {
        var employee=Employee(1,EmploymentType.FullTime,baseSalary:10_000_000m);
        var tracked=new SalaryPayment
        {
            SalaryPaymentId=9,EmployeeId=1,PayMonth=11,PayYear=2026,Status=SalaryPaymentStatus.Draft,
            EmploymentTypeSnapshot=EmploymentType.FullTime,BaseSalarySnapshot=10_000_000m,
            AllowanceAmount=100m,DeductionAmount=50m,NetSalary=10_000_050m,
            CreatedAt=new DateTime(2026,11,1,1,2,3,DateTimeKind.Utc),Employee=employee
        };
        SalaryPayment? rehydrated=null;
        static SalaryPayment Rehydrate(SalaryPayment source, SalaryPaymentStatus status) => new()
        {
            SalaryPaymentId=source.SalaryPaymentId,EmployeeId=source.EmployeeId,PayMonth=source.PayMonth,PayYear=source.PayYear,
            Status=status,EmploymentTypeSnapshot=source.EmploymentTypeSnapshot,WorkedHoursSnapshot=source.WorkedHoursSnapshot,
            HourlyRateSnapshot=source.HourlyRateSnapshot,BaseSalarySnapshot=source.BaseSalarySnapshot,
            AllowanceAmount=source.AllowanceAmount,DeductionAmount=source.DeductionAmount,NetSalary=source.NetSalary,
            Note=source.Note,CreatedAt=DateTime.SpecifyKind(source.CreatedAt,DateTimeKind.Unspecified),
            UpdatedAt=source.UpdatedAt.HasValue
                ? DateTime.SpecifyKind(source.UpdatedAt.Value,DateTimeKind.Unspecified)
                : null,
            Employee=source.Employee
        };

        var repo=new Mock<ISalaryPaymentRepository>();
        repo.Setup(r=>r.GetByIdAsync(9,true)).ReturnsAsync(tracked);
        repo.Setup(r=>r.GetEmployeeAsync(1)).ReturnsAsync(employee);
        var noTrackingCalls=0;
        repo.Setup(r=>r.GetByIdAsync(9,false)).ReturnsAsync(() =>
        {
            noTrackingCalls++;
            return noTrackingCalls < 3
                ? rehydrated
                : Rehydrate(rehydrated!,SalaryPaymentStatus.Paid);
        });
        repo.Setup(r=>r.TryPayAsync(It.IsAny<SalaryPayment>(),99,It.IsAny<DateTime>())).ReturnsAsync(true);

        var unit=UnitOfWork();
        unit.Setup(u=>u.SaveChangesAsync()).Callback(() =>
        {
            rehydrated=Rehydrate(tracked,SalaryPaymentStatus.Draft);
        }).ReturnsAsync(1);
        var users=new Mock<IUserRepository>();
        users.Setup(r=>r.GetByIdAsync(99)).ReturnsAsync(new User{UserId=99,IsActive=true,Role=UserRole.Admin});
        var service=new SalaryPaymentService(repo.Object,users.Object,unit.Object,TimeProvider.System);

        var edited=await service.UpdateDraftAsync(9,new UpdateSalaryPaymentDto
        {
            AllowanceAmount=200m,DeductionAmount=100m,Note="reviewed"
        });
        edited.ConfirmationRevision.Should().NotBeNullOrWhiteSpace();

        var paid=await service.PayAsync(9,99,edited.ConfirmationRevision!);

        paid.Status.Should().Be(SalaryPaymentStatus.Paid);
        repo.Verify(r=>r.TryPayAsync(It.IsAny<SalaryPayment>(),99,It.IsAny<DateTime>()),Times.Once);
    }

    [Theory]
    [InlineData("")]
    [InlineData("NOT-A-REVISION")]
    public async Task Salary_pay_rejects_missing_or_malformed_revision(string revision)
    {
        var employee=Employee(1,EmploymentType.FullTime,baseSalary:10_000_000m);
        var draft=new SalaryPayment{SalaryPaymentId=9,EmployeeId=1,Status=SalaryPaymentStatus.Draft,EmploymentTypeSnapshot=EmploymentType.FullTime,BaseSalarySnapshot=10_000_000m,NetSalary=10_000_000m,Employee=employee};
        var repo=new Mock<ISalaryPaymentRepository>();repo.Setup(r=>r.GetByIdAsync(9,false)).ReturnsAsync(draft);
        var users=new Mock<IUserRepository>();users.Setup(r=>r.GetByIdAsync(99)).ReturnsAsync(new User{UserId=99,IsActive=true,Role=UserRole.Admin});
        var action=()=>new SalaryPaymentService(repo.Object,users.Object,UnitOfWork().Object,TimeProvider.System).PayAsync(9,99,revision);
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

    [Fact]
    public async Task Legacy_pos_mode_allows_missing_assignment_but_rejects_supplied_invalid_assignment()
    {
        var repo=new Mock<IWorkShiftRepository>();
        var service=Responsibility(repo,new Dictionary<string,string?>{{"HrIdentity:StrictPosAssignment","false"}});
        service.IsStrictPosAssignmentRequired().Should().BeFalse();
        (await service.ResolvePosAsync(null)).Should().BeNull();
        var action=()=>service.ResolvePosAsync(123);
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

    private static WorkShift ShiftWithAssignment(decimal? workedHours) => new()
    {
        WorkShiftId=1,ShiftName="Ca ngày",WorkDate=new(2026,11,30),StartTime=new(8,0),EndTime=new(16,0),Status=WorkShiftStatus.Open,
        Assignments=[new EmployeeShiftAssignment{AssignmentId=10,EmployeeId=7,WorkedHours=workedHours,IsActive=true,Employee=Employee(7,EmploymentType.PartTime,hourlyRate:30_000m)}]
    };
}
