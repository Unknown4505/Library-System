using BookKiosk.Domain.Enums;
using System.ComponentModel.DataAnnotations;

namespace BookKiosk.Application.DTOs.HR;

public sealed class EmployeeFilterDto
{
    public string? Keyword { get; set; }
    public EmploymentType? EmploymentType { get; set; }
    public bool? IsActive { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
}

public sealed class EmployeeDto
{
    public int EmployeeId { get; set; }
    public string EmployeeCode { get; set; } = string.Empty;
    public int? UserId { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string? PhoneNumber { get; set; }
    public string? Email { get; set; }
    public string Position { get; set; } = string.Empty;
    public DateTime? HireDate { get; set; }
    public decimal? CurrentBaseSalary { get; set; }
    public EmploymentType EmploymentType { get; set; }
    public decimal? HourlyRate { get; set; }
    public bool IsActive { get; set; }
    public EmployeeAccountDto? Account { get; set; }
}

public class EmployeeAccountDto
{
    public int UserId { get; set; }
    public string Username { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public UserRole Role { get; set; }
    public bool IsActive { get; set; }
}

public sealed class EmployeeAccountLookupFilterDto
{
    public string? Keyword { get; set; }
    public int? CurrentEmployeeId { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 10;
}

public sealed class EmployeeAccountLookupDto : EmployeeAccountDto
{
    public int? LinkedEmployeeId { get; set; }
    public bool IsEligible { get; set; }
}

public class CreateEmployeeDto
{
    [Required, MaxLength(50)] public string EmployeeCode { get; set; } = string.Empty;
    public int? UserId { get; set; }
    [Required, MaxLength(255)] public string FullName { get; set; } = string.Empty;
    [MaxLength(20)] public string? PhoneNumber { get; set; }
    [MaxLength(255), EmailAddress] public string? Email { get; set; }
    [Required, MaxLength(100)] public string Position { get; set; } = string.Empty;
    public DateTime? HireDate { get; set; }
    public decimal? CurrentBaseSalary { get; set; }
    public EmploymentType EmploymentType { get; set; }
    public decimal? HourlyRate { get; set; }
}

public sealed class UpdateEmployeeDto : CreateEmployeeDto { }

public sealed class UpdateEmployeeStatusDto
{
    [Required] public bool? IsActive { get; set; }
}
