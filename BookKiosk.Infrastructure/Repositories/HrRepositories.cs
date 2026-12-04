using BookKiosk.Application.Interfaces.Repositories;
using BookKiosk.Domain.Entities;
using BookKiosk.Domain.Enums;
using BookKiosk.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace BookKiosk.Infrastructure.Repositories;

public sealed class EmployeeRepository(ApplicationDbContext context) : IEmployeeRepository
{
    public async Task<(IReadOnlyList<Employee> Items, int TotalCount)> GetPagedAsync(int page, int pageSize, string? keyword, EmploymentType? type, bool? isActive)
    {
        var query = context.Employees.AsNoTracking().Include(e => e.User).AsQueryable();
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var value = keyword.Trim().ToLower();
            query = query.Where(e => e.EmployeeCode.ToLower().Contains(value) || e.FullName.ToLower().Contains(value) || e.Position.ToLower().Contains(value));
        }
        if (type.HasValue) query = query.Where(e => e.EmploymentType == type.Value);
        if (isActive.HasValue) query = query.Where(e => e.IsActive == isActive.Value);
        var count = await query.CountAsync();
        var items = await query.OrderBy(e => e.EmployeeCode).Skip(BookKiosk.Application.DTOs.Common.PaginationGuard.Offset(page, pageSize)).Take(pageSize).ToListAsync();
        return (items, count);
    }

    public Task<Employee?> GetByIdAsync(int id, bool tracking = true) => tracking
        ? context.Employees.Include(e => e.User).FirstOrDefaultAsync(e => e.EmployeeId == id)
        : context.Employees.AsNoTracking().Include(e => e.User).FirstOrDefaultAsync(e => e.EmployeeId == id);
    public async Task AddAsync(Employee employee) => await context.Employees.AddAsync(employee);
    public Task<bool> EmployeeCodeExistsAsync(string normalizedCode, int? excludeId = null) => context.Employees.AnyAsync(e => e.EmployeeCode == normalizedCode && (!excludeId.HasValue || e.EmployeeId != excludeId));
    public Task<bool> UserExistsAsync(int userId) => context.Users.AnyAsync(u => u.UserId == userId);
    public Task<bool> UserExistsAndActiveAsync(int userId) => context.Users.AnyAsync(u => u.UserId == userId && u.IsActive);
    public Task<bool> UserAlreadyLinkedAsync(int userId, int? excludeEmployeeId = null) => context.Employees.AnyAsync(e => e.UserId == userId && (!excludeEmployeeId.HasValue || e.EmployeeId != excludeEmployeeId));
    public async Task<(IReadOnlyList<EmployeeAccountCandidate> Items, int TotalCount)> GetAccountCandidatesAsync(
        int page, int pageSize, string? keyword, int? currentEmployeeId)
    {
        var query = context.Users.AsNoTracking().Select(user => new
        {
            User = user,
            LinkedEmployeeId = context.Employees.Where(employee => employee.UserId == user.UserId)
                .Select(employee => (int?)employee.EmployeeId).FirstOrDefault()
        });
        query = query.Where(item =>
            (item.User.IsActive && item.LinkedEmployeeId == null) ||
            (currentEmployeeId.HasValue && item.LinkedEmployeeId == currentEmployeeId));
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var value = keyword.Trim().ToLower();
            var numericId = int.TryParse(value, out var parsedId) ? parsedId : -1;
            query = query.Where(item => item.User.UserId == numericId ||
                item.User.Username.ToLower().Contains(value) || item.User.FullName.ToLower().Contains(value));
        }
        var totalCount = await query.CountAsync();
        var rows = await query.OrderBy(item => item.User.FullName).ThenBy(item => item.User.Username)
            .Skip(BookKiosk.Application.DTOs.Common.PaginationGuard.Offset(page, pageSize)).Take(pageSize).ToListAsync();
        return (rows.Select(item => new EmployeeAccountCandidate(item.User, item.LinkedEmployeeId)).ToList(), totalCount);
    }
    public Task<bool> HasActiveAssignmentsAsync(int employeeId) => context.EmployeeShiftAssignments.AnyAsync(a => a.EmployeeId == employeeId && a.IsActive && a.WorkShift.Status == WorkShiftStatus.Open);
    public Task<bool> HasDraftSalaryPaymentAsync(int employeeId) => context.SalaryPayments.AnyAsync(s => s.EmployeeId == employeeId && s.Status == SalaryPaymentStatus.Draft);
    public Task<bool> HasPaidSalaryPaymentAsync(int employeeId) => context.SalaryPayments.AnyAsync(s => s.EmployeeId == employeeId && s.Status == SalaryPaymentStatus.Paid);
}

public sealed class WorkShiftRepository(ApplicationDbContext context) : IWorkShiftRepository
{
    public async Task<(IReadOnlyList<WorkShift> Items, int TotalCount)> GetPagedAsync(int page, int pageSize, DateOnly? fromDate, DateOnly? toDate, WorkShiftStatus? status)
    {
        var query = context.WorkShifts.AsNoTracking().Include(s => s.Assignments).ThenInclude(a => a.Employee).Include(s => s.Assignments).ThenInclude(a => a.AssignedKiosk).AsQueryable();
        if (fromDate.HasValue) query = query.Where(s => s.WorkDate >= fromDate.Value);
        if (toDate.HasValue) query = query.Where(s => s.WorkDate <= toDate.Value);
        if (status.HasValue) query = query.Where(s => s.Status == status.Value);
        var count = await query.CountAsync();
        var items = await query.OrderByDescending(s => s.WorkDate).ThenBy(s => s.StartTime).Skip(BookKiosk.Application.DTOs.Common.PaginationGuard.Offset(page, pageSize)).Take(pageSize).ToListAsync();
        return (items, count);
    }

    public Task<WorkShift?> GetByIdAsync(int id, bool tracking = true)
    {
        var query = context.WorkShifts.Include(s => s.Assignments).ThenInclude(a => a.Employee).Include(s => s.Assignments).ThenInclude(a => a.AssignedKiosk).AsQueryable();
        if (!tracking) query = query.AsNoTracking();
        return query.FirstOrDefaultAsync(s => s.WorkShiftId == id);
    }

    public async Task AddAsync(WorkShift shift) => await context.WorkShifts.AddAsync(shift);

    public async Task<IReadOnlyList<WorkShift>> GetActiveShiftsAsync(DateTime localNow)
    {
        var candidates = await ActiveCandidates(localNow).Include(s => s.Assignments).ThenInclude(a => a.Employee).AsNoTracking().ToListAsync();
        return candidates.Where(s => Contains(s, localNow)).ToList();
    }

    public async Task<EmployeeShiftAssignment?> GetValidAssignmentAsync(int assignmentId, DateTime localNow)
    {
        var assignment = await context.EmployeeShiftAssignments.AsNoTracking().Include(a => a.WorkShift).Include(a => a.Employee)
            .FirstOrDefaultAsync(a => a.AssignmentId == assignmentId && a.IsActive && a.Employee.IsActive && a.WorkShift.Status == WorkShiftStatus.Open);
        return assignment != null && Contains(assignment.WorkShift, localNow) ? assignment : null;
    }

    public async Task<IReadOnlyList<EmployeeShiftAssignment>> GetValidKioskAssignmentsAsync(int kioskId, DateTime localNow)
    {
        var assignments = await context.EmployeeShiftAssignments.AsNoTracking().Include(a => a.WorkShift).Include(a => a.Employee)
            .Where(a => a.AssignedKioskId == kioskId && a.IsActive && a.Employee.IsActive && a.WorkShift.Status == WorkShiftStatus.Open &&
                (a.WorkShift.WorkDate == DateOnly.FromDateTime(localNow) || a.WorkShift.WorkDate == DateOnly.FromDateTime(localNow.AddDays(-1))))
            .ToListAsync();
        return assignments.Where(a => Contains(a.WorkShift, localNow)).ToList();
    }

    public Task<bool> EmployeeExistsAndActiveAsync(int employeeId) => context.Employees.AnyAsync(e => e.EmployeeId == employeeId && e.IsActive);
    public Task<bool> KioskExistsAsync(int kioskId) => context.Kiosks.AnyAsync(k => k.KioskId == kioskId);
    public async Task<IReadOnlyList<Kiosk>> GetKioskLookupAsync() => await context.Kiosks.AsNoTracking().Include(k => k.Area).OrderBy(k => k.KioskName).ToListAsync();

    public async Task<bool> HasOverlappingAssignmentAsync(int employeeId, DateOnly date, TimeOnly start, TimeOnly end, int excludeShiftId)
    {
        var shifts = await context.EmployeeShiftAssignments.AsNoTracking().Where(a => a.EmployeeId == employeeId && a.IsActive && a.WorkShiftId != excludeShiftId && a.WorkShift.Status == WorkShiftStatus.Open &&
                (a.WorkShift.WorkDate >= date.AddDays(-1) && a.WorkShift.WorkDate <= date.AddDays(1)))
            .Select(a => a.WorkShift).ToListAsync();
        return shifts.Any(s => Overlaps(date, start, end, s.WorkDate, s.StartTime, s.EndTime));
    }

    public async Task<bool> HasOverlappingKioskAssignmentAsync(int kioskId, DateOnly date, TimeOnly start, TimeOnly end, int excludeShiftId)
    {
        var shifts = await context.EmployeeShiftAssignments.AsNoTracking().Where(a => a.AssignedKioskId == kioskId && a.IsActive && a.WorkShiftId != excludeShiftId && a.WorkShift.Status == WorkShiftStatus.Open &&
                (a.WorkShift.WorkDate >= date.AddDays(-1) && a.WorkShift.WorkDate <= date.AddDays(1)))
            .Select(a => a.WorkShift).ToListAsync();
        return shifts.Any(s => Overlaps(date, start, end, s.WorkDate, s.StartTime, s.EndTime));
    }

    public Task<bool> AssignmentHasOrdersAsync(int assignmentId) => context.Orders.AnyAsync(o => o.EmployeeShiftAssignmentId == assignmentId);
    public Task<bool> PeriodHasPaidSalaryAsync(int employeeId, int month, int year) => context.SalaryPayments.AnyAsync(s => s.EmployeeId == employeeId && s.PayMonth == month && s.PayYear == year && s.Status == SalaryPaymentStatus.Paid);
    public async Task<bool> TryFinalizeAsync(int shiftId, int actorUserId, DateTime finalizedAtUtc) =>
        await context.WorkShifts.Where(s => s.WorkShiftId == shiftId && s.Status == WorkShiftStatus.Open)
            .ExecuteUpdateAsync(u => u.SetProperty(s => s.Status, WorkShiftStatus.Finalized).SetProperty(s => s.FinalizedByUserId, actorUserId).SetProperty(s => s.FinalizedAt, finalizedAtUtc)) == 1;

    private IQueryable<WorkShift> ActiveCandidates(DateTime localNow)
    {
        var today = DateOnly.FromDateTime(localNow);
        var yesterday = today.AddDays(-1);
        return context.WorkShifts.Where(s => s.Status == WorkShiftStatus.Open && (s.WorkDate == today || s.WorkDate == yesterday));
    }

    public static bool Contains(WorkShift shift, DateTime localNow)
    {
        var start = shift.WorkDate.ToDateTime(shift.StartTime);
        var end = shift.WorkDate.ToDateTime(shift.EndTime);
        if (shift.EndTime < shift.StartTime) end = end.AddDays(1);
        return localNow >= start && localNow < end;
    }

    public static decimal DurationHours(DateOnly date, TimeOnly start, TimeOnly end)
    {
        var from = date.ToDateTime(start);
        var to = date.ToDateTime(end);
        if (end < start) to = to.AddDays(1);
        return (decimal)(to - from).TotalHours;
    }

    private static bool Overlaps(DateOnly dateA, TimeOnly startA, TimeOnly endA, DateOnly dateB, TimeOnly startB, TimeOnly endB)
    {
        var aStart = dateA.ToDateTime(startA); var aEnd = dateA.ToDateTime(endA); if (endA < startA) aEnd = aEnd.AddDays(1);
        var bStart = dateB.ToDateTime(startB); var bEnd = dateB.ToDateTime(endB); if (endB < startB) bEnd = bEnd.AddDays(1);
        return aStart < bEnd && bStart < aEnd;
    }
}

public sealed class SalaryPaymentRepository(ApplicationDbContext context) : ISalaryPaymentRepository
{
    public async Task<(IReadOnlyList<SalaryPayment> Items, int TotalCount)> GetPagedAsync(int page, int pageSize, int? employeeId, int? month, int? year, SalaryPaymentStatus? status)
    {
        var query = context.SalaryPayments.AsNoTracking().Include(s => s.Employee).AsQueryable();
        if (employeeId.HasValue) query = query.Where(s => s.EmployeeId == employeeId);
        if (month.HasValue) query = query.Where(s => s.PayMonth == month);
        if (year.HasValue) query = query.Where(s => s.PayYear == year);
        if (status.HasValue) query = query.Where(s => s.Status == status);
        var count = await query.CountAsync();
        var items = await query.OrderByDescending(s => s.PayYear).ThenByDescending(s => s.PayMonth).ThenBy(s => s.Employee!.EmployeeCode).Skip(BookKiosk.Application.DTOs.Common.PaginationGuard.Offset(page, pageSize)).Take(pageSize).ToListAsync();
        return (items, count);
    }

    public Task<SalaryPayment?> GetByIdAsync(int id, bool tracking = true)
    {
        var query = context.SalaryPayments.Include(s => s.Employee).AsQueryable();
        if (!tracking) query = query.AsNoTracking();
        return query.FirstOrDefaultAsync(s => s.SalaryPaymentId == id);
    }
    public Task<SalaryPayment?> GetOwnPaidAsync(int id, int userId) => context.SalaryPayments.AsNoTracking().Include(s => s.Employee).FirstOrDefaultAsync(s => s.SalaryPaymentId == id && s.Status == SalaryPaymentStatus.Paid && s.Employee!.UserId == userId);
    public async Task<(IReadOnlyList<SalaryPayment> Items, int TotalCount)> GetOwnPaidPagedAsync(
        int userId, int page, int pageSize, int? month, int? year)
    {
        var query = context.SalaryPayments.AsNoTracking().Include(s => s.Employee)
            .Where(s => s.Status == SalaryPaymentStatus.Paid && s.Employee!.UserId == userId);
        if (month.HasValue) query = query.Where(s => s.PayMonth == month.Value);
        if (year.HasValue) query = query.Where(s => s.PayYear == year.Value);
        var count = await query.CountAsync();
        var items = await query.OrderByDescending(s => s.PayYear).ThenByDescending(s => s.PayMonth).ThenByDescending(s => s.SalaryPaymentId)
            .Skip(BookKiosk.Application.DTOs.Common.PaginationGuard.Offset(page, pageSize)).Take(pageSize).ToListAsync();
        return (items, count);
    }
    public Task<bool> HasEmployeeLinkAsync(int userId) => context.Employees.AnyAsync(e => e.UserId == userId);
    public Task<Employee?> GetEmployeeAsync(int employeeId) => context.Employees.AsNoTracking().FirstOrDefaultAsync(e => e.EmployeeId == employeeId);
    public async Task<decimal> SumFinalizedHoursAsync(int employeeId, int month, int year) => await context.EmployeeShiftAssignments.AsNoTracking()
        .Where(a => a.EmployeeId == employeeId && a.IsActive && a.WorkShift.Status == WorkShiftStatus.Finalized && a.WorkShift.WorkDate.Month == month && a.WorkShift.WorkDate.Year == year && a.WorkedHours.HasValue)
        .SumAsync(a => a.WorkedHours!.Value);
    public Task<bool> HasOpenAssignedShiftInPeriodAsync(int employeeId, int month, int year) => context.EmployeeShiftAssignments.AnyAsync(a => a.EmployeeId == employeeId && a.IsActive && a.WorkShift.Status == WorkShiftStatus.Open && a.WorkShift.WorkDate.Month == month && a.WorkShift.WorkDate.Year == year);
    public async Task AddAsync(SalaryPayment payment) => await context.SalaryPayments.AddAsync(payment);
    public async Task<bool> TryPayAsync(SalaryPayment expected, int actorUserId, DateTime paidAtUtc) =>
        await context.SalaryPayments.Where(s => s.SalaryPaymentId == expected.SalaryPaymentId && s.Status == SalaryPaymentStatus.Draft &&
                s.EmploymentTypeSnapshot == expected.EmploymentTypeSnapshot && s.BaseSalarySnapshot == expected.BaseSalarySnapshot &&
                s.WorkedHoursSnapshot == expected.WorkedHoursSnapshot && s.HourlyRateSnapshot == expected.HourlyRateSnapshot &&
                s.AllowanceAmount == expected.AllowanceAmount && s.DeductionAmount == expected.DeductionAmount &&
                s.NetSalary == expected.NetSalary && s.Note == expected.Note && s.UpdatedAt == expected.UpdatedAt)
            .ExecuteUpdateAsync(u => u.SetProperty(s => s.Status, SalaryPaymentStatus.Paid)
                .SetProperty(s => s.PaidByUserId, actorUserId).SetProperty(s => s.PaidAt, paidAtUtc)
                .SetProperty(s => s.UpdatedAt, paidAtUtc)) == 1;
}
