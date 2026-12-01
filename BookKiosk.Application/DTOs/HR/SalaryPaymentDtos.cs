using BookKiosk.Domain.Enums;
using System.ComponentModel.DataAnnotations;

namespace BookKiosk.Application.DTOs.HR;

public sealed class SalaryPaymentFilterDto
{
    public int? EmployeeId { get; set; }
    public int? PayMonth { get; set; }
    public int? PayYear { get; set; }
    public SalaryPaymentStatus? Status { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
}

public sealed class SalaryPaymentDto
{
    public int SalaryPaymentId { get; set; }
    public int EmployeeId { get; set; }
    public string EmployeeCode { get; set; } = string.Empty;
    public string EmployeeName { get; set; } = string.Empty;
    public int PayMonth { get; set; }
    public int PayYear { get; set; }
    public EmploymentType EmploymentTypeSnapshot { get; set; }
    public decimal? WorkedHoursSnapshot { get; set; }
    public decimal? HourlyRateSnapshot { get; set; }
    public decimal BaseSalarySnapshot { get; set; }
    public decimal AllowanceAmount { get; set; }
    public decimal DeductionAmount { get; set; }
    public decimal NetSalary { get; set; }
    public SalaryPaymentStatus Status { get; set; }
    public int? PaidByUserId { get; set; }
    public DateTime? PaidAt { get; set; }
    public string? Note { get; set; }
    public string? ConfirmationRevision { get; set; }
}

public sealed class CreateSalaryPaymentDto
{
    public int EmployeeId { get; set; }
    [Range(1, 12)] public int PayMonth { get; set; }
    [Range(2000, 2100)] public int PayYear { get; set; }
    [Range(typeof(decimal), "0", "999999999999999999")] public decimal AllowanceAmount { get; set; }
    [Range(typeof(decimal), "0", "999999999999999999")] public decimal DeductionAmount { get; set; }
    [MaxLength(1000)] public string? Note { get; set; }
}

public sealed class UpdateSalaryPaymentDto
{
    [Range(typeof(decimal), "0", "999999999999999999")] public decimal AllowanceAmount { get; set; }
    [Range(typeof(decimal), "0", "999999999999999999")] public decimal DeductionAmount { get; set; }
    [MaxLength(1000)] public string? Note { get; set; }
}

public sealed class PaySalaryPaymentDto
{
    [Required, RegularExpression("^[0-9A-F]{64}$")]
    public string ConfirmationRevision { get; set; } = string.Empty;
}
