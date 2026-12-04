using BookKiosk.Domain.Entities;
using BookKiosk.Domain.Enums;

namespace BookKiosk.Application.Interfaces.Repositories;

public interface IEmployeeRepository
{
    Task<(IReadOnlyList<Employee> Items, int TotalCount)> GetPagedAsync(int page, int pageSize, string? keyword, EmploymentType? type, bool? isActive);
    Task<Employee?> GetByIdAsync(int id, bool tracking = true);
    Task AddAsync(Employee employee);
    Task<bool> EmployeeCodeExistsAsync(string normalizedCode, int? excludeId = null);
    Task<bool> UserExistsAsync(int userId);
    Task<bool> UserExistsAndActiveAsync(int userId);
    Task<bool> UserAlreadyLinkedAsync(int userId, int? excludeEmployeeId = null);
    Task<(IReadOnlyList<EmployeeAccountCandidate> Items, int TotalCount)> GetAccountCandidatesAsync(
        int page, int pageSize, string? keyword, int? currentEmployeeId);
    Task<bool> HasActiveAssignmentsAsync(int employeeId);
    Task<bool> HasDraftSalaryPaymentAsync(int employeeId);
    Task<bool> HasPaidSalaryPaymentAsync(int employeeId);
}

public sealed record EmployeeAccountCandidate(User User, int? LinkedEmployeeId);

public interface IWorkShiftRepository
{
    Task<(IReadOnlyList<WorkShift> Items, int TotalCount)> GetPagedAsync(int page, int pageSize, DateOnly? fromDate, DateOnly? toDate, WorkShiftStatus? status);
    Task<WorkShift?> GetByIdAsync(int id, bool tracking = true);
    Task AddAsync(WorkShift shift);
    Task<IReadOnlyList<WorkShift>> GetActiveShiftsAsync(DateTime localNow);
    Task<EmployeeShiftAssignment?> GetValidAssignmentAsync(int assignmentId, DateTime localNow);
    Task<IReadOnlyList<EmployeeShiftAssignment>> GetValidKioskAssignmentsAsync(int kioskId, DateTime localNow);
    Task<bool> EmployeeExistsAndActiveAsync(int employeeId);
    Task<bool> KioskExistsAsync(int kioskId);
    Task<IReadOnlyList<Kiosk>> GetKioskLookupAsync();
    Task<bool> HasOverlappingAssignmentAsync(int employeeId, DateOnly date, TimeOnly start, TimeOnly end, int excludeShiftId);
    Task<bool> HasOverlappingKioskAssignmentAsync(int kioskId, DateOnly date, TimeOnly start, TimeOnly end, int excludeShiftId);
    Task<bool> AssignmentHasOrdersAsync(int assignmentId);
    Task<bool> PeriodHasPaidSalaryAsync(int employeeId, int month, int year);
    Task<bool> TryFinalizeAsync(int shiftId, int actorUserId, DateTime finalizedAtUtc);
}

public interface ISalaryPaymentRepository
{
    Task<(IReadOnlyList<SalaryPayment> Items, int TotalCount)> GetPagedAsync(int page, int pageSize, int? employeeId, int? month, int? year, SalaryPaymentStatus? status);
    Task<SalaryPayment?> GetByIdAsync(int id, bool tracking = true);
    Task<SalaryPayment?> GetOwnPaidAsync(int id, int userId);
    Task<(IReadOnlyList<SalaryPayment> Items, int TotalCount)> GetOwnPaidPagedAsync(
        int userId, int page, int pageSize, int? month, int? year);
    Task<bool> HasEmployeeLinkAsync(int userId);
    Task<Employee?> GetEmployeeAsync(int employeeId);
    Task<decimal> SumFinalizedHoursAsync(int employeeId, int month, int year);
    Task<bool> HasOpenAssignedShiftInPeriodAsync(int employeeId, int month, int year);
    Task AddAsync(SalaryPayment payment);
    Task<bool> TryPayAsync(SalaryPayment expected, int actorUserId, DateTime paidAtUtc);
}
