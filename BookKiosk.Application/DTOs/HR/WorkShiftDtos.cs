using BookKiosk.Domain.Enums;
using System.ComponentModel.DataAnnotations;

namespace BookKiosk.Application.DTOs.HR;

public sealed class WorkShiftFilterDto
{
    public DateOnly? FromDate { get; set; }
    public DateOnly? ToDate { get; set; }
    public WorkShiftStatus? Status { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
}

public sealed class WorkShiftDto
{
    public int WorkShiftId { get; set; }
    public string ShiftName { get; set; } = string.Empty;
    public DateOnly WorkDate { get; set; }
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }
    public WorkShiftStatus Status { get; set; }
    public DateTime? FinalizedAt { get; set; }
    public int? FinalizedByUserId { get; set; }
    public List<ShiftAssignmentDto> Assignments { get; set; } = new();
}

public sealed class ShiftAssignmentDto
{
    public int AssignmentId { get; set; }
    public int EmployeeId { get; set; }
    public string EmployeeCode { get; set; } = string.Empty;
    public string EmployeeName { get; set; } = string.Empty;
    public int? AssignedKioskId { get; set; }
    public string? AssignedKioskName { get; set; }
    public decimal? WorkedHours { get; set; }
    public bool IsActive { get; set; }
    public string? Note { get; set; }
}

public class CreateWorkShiftDto
{
    [Required, MaxLength(100)] public string ShiftName { get; set; } = string.Empty;
    public DateOnly WorkDate { get; set; }
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }
}

public sealed class UpdateWorkShiftDto : CreateWorkShiftDto { }

public sealed class UpdateShiftAssignmentsDto
{
    [Required] public List<UpdateShiftAssignmentItemDto> Assignments { get; set; } = new();
}

public sealed class UpdateShiftAssignmentItemDto
{
    public int EmployeeId { get; set; }
    public int? AssignedKioskId { get; set; }
    public decimal? WorkedHours { get; set; }
    public bool IsActive { get; set; } = true;
    [MaxLength(1000)] public string? Note { get; set; }
}

public sealed class ActivePosShiftDto
{
    public int WorkShiftId { get; set; }
    public string ShiftName { get; set; } = string.Empty;
    public DateOnly WorkDate { get; set; }
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }
    public List<ActivePosEmployeeDto> Employees { get; set; } = new();
}

public sealed class ActivePosEmployeeDto
{
    public int AssignmentId { get; set; }
    public string EmployeeCode { get; set; } = string.Empty;
    public string EmployeeName { get; set; } = string.Empty;
}

public sealed class PosAssignmentPolicyDto
{
    public bool StrictAssignmentRequired { get; set; }
}

public sealed class HrKioskLookupDto
{
    public int KioskId { get; set; }
    public string KioskName { get; set; } = string.Empty;
    public KioskStatus Status { get; set; }
    public string? AreaName { get; set; }
}
