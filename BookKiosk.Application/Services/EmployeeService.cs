using BookKiosk.Application.DTOs.Common;
using BookKiosk.Application.DTOs.HR;
using BookKiosk.Application.Exceptions;
using BookKiosk.Application.Interfaces.Repositories;
using BookKiosk.Domain.Entities;
using BookKiosk.Domain.Enums;

namespace BookKiosk.Application.Services;

public interface IEmployeeService
{
    Task<PaginatedResultDto<EmployeeDto>> GetAsync(EmployeeFilterDto filter);
    Task<EmployeeDto?> GetByIdAsync(int id);
    Task<EmployeeDto> CreateAsync(CreateEmployeeDto dto);
    Task<EmployeeDto> UpdateAsync(int id, UpdateEmployeeDto dto);
    Task<EmployeeDto> UpdateStatusAsync(int id, bool isActive);
    Task<PaginatedResultDto<EmployeeAccountLookupDto>> GetAccountCandidatesAsync(EmployeeAccountLookupFilterDto filter);
}

public sealed class EmployeeService(IEmployeeRepository repository, IUnitOfWork unitOfWork) : IEmployeeService
{
    public async Task<PaginatedResultDto<EmployeeDto>> GetAsync(EmployeeFilterDto filter)
    {
        if (filter.EmploymentType.HasValue && !Enum.IsDefined(filter.EmploymentType.Value)) throw new ArgumentException("Loại nhân viên không hợp lệ.");
        var (page, size) = PaginationGuard.Normalize(filter.Page, filter.PageSize, 10, 10);
        var (items, count) = await repository.GetPagedAsync(page, size, filter.Keyword, filter.EmploymentType, filter.IsActive);
        return new() { Items = items.Select(Map).ToList(), TotalCount = count, Page = page, PageSize = size };
    }

    public async Task<EmployeeDto?> GetByIdAsync(int id) => (await repository.GetByIdAsync(id, false)) is { } employee ? Map(employee) : null;

    public async Task<PaginatedResultDto<EmployeeAccountLookupDto>> GetAccountCandidatesAsync(EmployeeAccountLookupFilterDto filter)
    {
        if (filter.CurrentEmployeeId is <= 0) throw new ArgumentException("Mã nhân viên hiện tại không hợp lệ.");
        var (page, size) = PaginationGuard.Normalize(filter.Page, filter.PageSize);
        var (items, count) = await repository.GetAccountCandidatesAsync(page, size, filter.Keyword, filter.CurrentEmployeeId);
        return new()
        {
            Items = items.Select(item => new EmployeeAccountLookupDto
            {
                UserId = item.User.UserId,
                Username = item.User.Username,
                FullName = item.User.FullName,
                Role = item.User.Role,
                IsActive = item.User.IsActive,
                LinkedEmployeeId = item.LinkedEmployeeId,
                IsEligible = item.LinkedEmployeeId == filter.CurrentEmployeeId ||
                    (item.User.IsActive && item.LinkedEmployeeId == null)
            }).ToList(),
            TotalCount = count,
            Page = page,
            PageSize = size
        };
    }

    public async Task<EmployeeDto> CreateAsync(CreateEmployeeDto dto)
    {
        NormalizeAndValidate(dto);
        if (await repository.EmployeeCodeExistsAsync(dto.EmployeeCode)) throw new ConflictException("Mã nhân viên đã tồn tại.");
        await ValidateUserLink(dto.UserId, null);
        var employee = new Employee(); Apply(employee, dto);
        await repository.AddAsync(employee);
        try { await unitOfWork.SaveChangesAsync(); }
        catch (Exception ex) when (UserService.IsUniqueConstraintViolation(ex)) { throw new ConflictException("Mã nhân viên hoặc tài khoản liên kết đã tồn tại."); }
        return Map(await repository.GetByIdAsync(employee.EmployeeId, false) ?? employee);
    }

    public async Task<EmployeeDto> UpdateAsync(int id, UpdateEmployeeDto dto)
    {
        NormalizeAndValidate(dto);
        await unitOfWork.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        try
        {
            var employee = await repository.GetByIdAsync(id) ?? throw new KeyNotFoundException("Không tìm thấy nhân viên.");
            if (await repository.EmployeeCodeExistsAsync(dto.EmployeeCode, id)) throw new ConflictException("Mã nhân viên đã tồn tại.");
            await ValidateUserLink(dto.UserId, employee);
            Apply(employee, dto); employee.UpdatedAt = DateTime.UtcNow;
            try { await unitOfWork.SaveChangesAsync(); }
            catch (Exception ex) when (UserService.IsUniqueConstraintViolation(ex)) { throw new ConflictException("Mã nhân viên hoặc tài khoản liên kết đã tồn tại."); }
            await unitOfWork.CommitAsync();
            return Map(await repository.GetByIdAsync(id, false) ?? employee);
        }
        catch
        {
            await unitOfWork.RollbackAsync();
            throw;
        }
    }

    public async Task<EmployeeDto> UpdateStatusAsync(int id, bool isActive)
    {
        await unitOfWork.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        try
        {
            var employee = await repository.GetByIdAsync(id) ?? throw new KeyNotFoundException("Không tìm thấy nhân viên.");
            if (!isActive && employee.IsActive)
            {
                if (await repository.HasActiveAssignmentsAsync(id))
                    throw new ConflictException("Nhân viên đang có phân công active thuộc ca Open. Hãy chốt ca hoặc gỡ phân công trước khi vô hiệu hóa.");
                if (await repository.HasDraftSalaryPaymentAsync(id))
                    throw new ConflictException("Nhân viên còn phiếu lương Draft chưa thanh toán. Hãy hoàn tất phiếu lương trước khi vô hiệu hóa.");
            }
            employee.IsActive = isActive; employee.UpdatedAt = DateTime.UtcNow;
            await unitOfWork.SaveChangesAsync();
            await unitOfWork.CommitAsync();
            return Map(employee);
        }
        catch
        {
            await unitOfWork.RollbackAsync();
            throw;
        }
    }

    private async Task ValidateUserLink(int? userId, Employee? employee)
    {
        if (employee?.UserId == userId) return;
        if (employee != null && await repository.HasPaidSalaryPaymentAsync(employee.EmployeeId))
            throw new ConflictException("Không thể thay đổi tài khoản liên kết vì nhân viên đã có lịch sử lương Paid. Cần chính sách chuyển quyền truy cập lương được phê duyệt trước.");
        if (!userId.HasValue) return;
        if (!await repository.UserExistsAsync(userId.Value)) throw new ArgumentException("Tài khoản liên kết không tồn tại.");
        if (!await repository.UserExistsAndActiveAsync(userId.Value)) throw new ConflictException("Chỉ tài khoản đang hoạt động mới được liên kết mới.");
        if (await repository.UserAlreadyLinkedAsync(userId.Value, employee?.EmployeeId)) throw new ConflictException("Tài khoản đã liên kết với nhân viên khác.");
    }

    private static void NormalizeAndValidate(CreateEmployeeDto dto)
    {
        dto.EmployeeCode = (dto.EmployeeCode ?? string.Empty).Trim().ToUpperInvariant();
        dto.FullName = (dto.FullName ?? string.Empty).Trim(); dto.Position = (dto.Position ?? string.Empty).Trim();
        dto.PhoneNumber = NullIfBlank(dto.PhoneNumber); dto.Email = NullIfBlank(dto.Email)?.ToLowerInvariant();
        if (dto.EmployeeCode.Length is < 1 or > 50) throw new ArgumentException("Mã nhân viên bắt buộc và tối đa 50 ký tự.");
        if (dto.FullName.Length is < 1 or > 255) throw new ArgumentException("Họ tên bắt buộc và tối đa 255 ký tự.");
        if (dto.Position.Length is < 1 or > 100) throw new ArgumentException("Vị trí công việc bắt buộc và tối đa 100 ký tự.");
        if (!Enum.IsDefined(dto.EmploymentType)) throw new ArgumentException("Loại nhân viên không hợp lệ.");
        ValidateMoney(dto.CurrentBaseSalary, "Lương tháng"); ValidateMoney(dto.HourlyRate, "Đơn giá giờ");
        if (dto.EmploymentType == EmploymentType.FullTime && dto.HourlyRate.HasValue) throw new ArgumentException("Nhân viên Full-time không sử dụng đơn giá giờ.");
        if (dto.EmploymentType == EmploymentType.PartTime && dto.CurrentBaseSalary.HasValue) throw new ArgumentException("Nhân viên Part-time không sử dụng lương tháng cố định.");
    }

    private static void ValidateMoney(decimal? value, string name)
    {
        if (!value.HasValue) return;
        if (value < 0 || decimal.Truncate(value.Value) != value || value > 999999999999999999m) throw new ArgumentException($"{name} phải là số nguyên VNĐ không âm trong phạm vi decimal(18,0).");
    }
    private static string? NullIfBlank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private static void Apply(Employee e, CreateEmployeeDto d) { e.EmployeeCode=d.EmployeeCode;e.UserId=d.UserId;e.FullName=d.FullName;e.PhoneNumber=d.PhoneNumber;e.Email=d.Email;e.Position=d.Position;e.HireDate=d.HireDate;e.CurrentBaseSalary=d.CurrentBaseSalary;e.EmploymentType=d.EmploymentType;e.HourlyRate=d.HourlyRate; }
    private static EmployeeDto Map(Employee e) => new() { EmployeeId=e.EmployeeId,EmployeeCode=e.EmployeeCode,UserId=e.UserId,FullName=e.FullName,PhoneNumber=e.PhoneNumber,Email=e.Email,Position=e.Position,HireDate=e.HireDate,CurrentBaseSalary=e.CurrentBaseSalary,EmploymentType=e.EmploymentType,HourlyRate=e.HourlyRate,IsActive=e.IsActive,
        Account=e.User is null?null:new EmployeeAccountDto{UserId=e.User.UserId,Username=e.User.Username,FullName=e.User.FullName,Role=e.User.Role,IsActive=e.User.IsActive} };
}
