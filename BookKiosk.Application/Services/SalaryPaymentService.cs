using BookKiosk.Application.DTOs.Common;
using BookKiosk.Application.DTOs.HR;
using BookKiosk.Application.Exceptions;
using BookKiosk.Application.Interfaces.Repositories;
using BookKiosk.Domain.Entities;
using BookKiosk.Domain.Enums;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace BookKiosk.Application.Services;

public interface ISalaryPaymentService
{
    Task<PaginatedResultDto<SalaryPaymentDto>> GetAsync(SalaryPaymentFilterDto filter);
    Task<SalaryPaymentDto> GetByIdAsync(int id, int actorUserId, bool isAdmin);
    Task<PaginatedResultDto<SalaryPaymentDto>> GetMineAsync(
        int actorUserId, int page, int pageSize, int? payMonth, int? payYear);
    Task<SalaryPaymentDto> CreateAsync(CreateSalaryPaymentDto dto);
    Task<SalaryPaymentDto> UpdateDraftAsync(int id, UpdateSalaryPaymentDto dto);
    Task<SalaryPaymentDto> PayAsync(int id, int actorUserId, string confirmationRevision);
}

public sealed class SalaryPaymentService(ISalaryPaymentRepository repository, IUserRepository users, IUnitOfWork unitOfWork, TimeProvider timeProvider) : ISalaryPaymentService
{
    public async Task<PaginatedResultDto<SalaryPaymentDto>> GetAsync(SalaryPaymentFilterDto filter)
    {
        ValidatePeriod(filter.PayMonth,filter.PayYear);if(filter.Status.HasValue&&!Enum.IsDefined(filter.Status.Value))throw new ArgumentException("Trạng thái lương không hợp lệ.");
        var(page,size)=PaginationGuard.Normalize(filter.Page,filter.PageSize,10,10);var(items,count)=await repository.GetPagedAsync(page,size,filter.EmployeeId,filter.PayMonth,filter.PayYear,filter.Status);
        return new(){Items=items.Select(Map).ToList(),TotalCount=count,Page=page,PageSize=size};
    }

    public async Task<SalaryPaymentDto> GetByIdAsync(int id,int actorUserId,bool isAdmin)
    {
        if(isAdmin)return (await repository.GetByIdAsync(id,false)) is { } adminPayment?Map(adminPayment):throw new KeyNotFoundException("Không tìm thấy phiếu lương.");
        var payment=await repository.GetOwnPaidAsync(id,actorUserId);
        if(payment is not null)return Map(payment);
        if(await repository.GetByIdAsync(id,false) is not null)throw new UnauthorizedAccessException("Không được xem phiếu lương của người khác hoặc phiếu Draft.");
        throw new KeyNotFoundException("Không tìm thấy phiếu lương.");
    }

    public async Task<PaginatedResultDto<SalaryPaymentDto>> GetMineAsync(
        int actorUserId, int page, int pageSize, int? payMonth, int? payYear)
    {
        ValidatePeriod(payMonth,payYear);
        var user=await users.GetByIdAsync(actorUserId);if(user is null||!user.IsActive)throw new UnauthorizedAccessException("Tài khoản không còn hợp lệ.");
        if(!await repository.HasEmployeeLinkAsync(actorUserId))throw new UnauthorizedAccessException("Tài khoản chưa liên kết hồ sơ nhân viên cá nhân.");
        (page,pageSize)=PaginationGuard.Normalize(page,pageSize,10,10);
        var(list,count)=await repository.GetOwnPaidPagedAsync(actorUserId,page,pageSize,payMonth,payYear);
        return new(){Items=list.Select(Map).ToList(),TotalCount=count,Page=page,PageSize=pageSize};
    }

    public async Task<SalaryPaymentDto> CreateAsync(CreateSalaryPaymentDto dto)
    {
        ValidatePeriod(dto.PayMonth,dto.PayYear);ValidateAmounts(dto.AllowanceAmount,dto.DeductionAmount);
        await unitOfWork.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        try
        {
            var calculation=await Calculate(dto.EmployeeId,dto.PayMonth,dto.PayYear,dto.AllowanceAmount,dto.DeductionAmount,false);
            var payment=new SalaryPayment{EmployeeId=dto.EmployeeId,PayMonth=dto.PayMonth,PayYear=dto.PayYear,EmploymentTypeSnapshot=calculation.Type,WorkedHoursSnapshot=calculation.Hours,HourlyRateSnapshot=calculation.Rate,BaseSalarySnapshot=calculation.Base,AllowanceAmount=dto.AllowanceAmount,DeductionAmount=dto.DeductionAmount,NetSalary=calculation.Net,Status=SalaryPaymentStatus.Draft,Note=Clean(dto.Note)};
            await repository.AddAsync(payment);await unitOfWork.SaveChangesAsync();await unitOfWork.CommitAsync();
            return Map((await repository.GetByIdAsync(payment.SalaryPaymentId,false))!);
        }
        catch(Exception ex)when(UserService.IsUniqueConstraintViolation(ex)){await unitOfWork.RollbackAsync();throw new ConflictException("Nhân viên đã có phiếu lương trong kỳ này.");}
        catch{await unitOfWork.RollbackAsync();throw;}
    }

    public async Task<SalaryPaymentDto> UpdateDraftAsync(int id,UpdateSalaryPaymentDto dto)
    {
        ValidateAmounts(dto.AllowanceAmount,dto.DeductionAmount);
        await unitOfWork.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        try
        {
            var payment=await repository.GetByIdAsync(id)??throw new KeyNotFoundException("Không tìm thấy phiếu lương.");
            if(payment.Status!=SalaryPaymentStatus.Draft)throw new ConflictException("Phiếu Paid không được sửa.");
            var calculation=await Calculate(payment.EmployeeId,payment.PayMonth,payment.PayYear,dto.AllowanceAmount,dto.DeductionAmount,true);
            payment.EmploymentTypeSnapshot=calculation.Type;payment.WorkedHoursSnapshot=calculation.Hours;payment.HourlyRateSnapshot=calculation.Rate;payment.BaseSalarySnapshot=calculation.Base;payment.AllowanceAmount=dto.AllowanceAmount;payment.DeductionAmount=dto.DeductionAmount;payment.NetSalary=calculation.Net;payment.Note=Clean(dto.Note);payment.PaidByUserId=null;payment.PaidAt=null;payment.UpdatedAt=timeProvider.GetUtcNow().UtcDateTime;
            await unitOfWork.SaveChangesAsync();await unitOfWork.CommitAsync();
            return Map(await repository.GetByIdAsync(id,false)??payment);
        }catch{await unitOfWork.RollbackAsync();throw;}
    }

    public async Task<SalaryPaymentDto> PayAsync(int id,int actorUserId,string confirmationRevision)
    {
        await EnsureActiveAdmin(actorUserId);
        await unitOfWork.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        try
        {
            var payment=await repository.GetByIdAsync(id,false)??throw new KeyNotFoundException("Không tìm thấy phiếu lương.");
            if(payment.Status!=SalaryPaymentStatus.Draft)throw new ConflictException("Phiếu lương đã Paid hoặc không còn ở trạng thái Draft.");
            if(!RevisionMatches(payment,confirmationRevision))throw new ConflictException("Phiếu lương đã thay đổi từ lần xác nhận gần nhất. Hãy tải lại và rà soát trước khi ghi nhận Paid.");
            var current=await Calculate(payment.EmployeeId,payment.PayMonth,payment.PayYear,payment.AllowanceAmount,payment.DeductionAmount,true);
            if(current.Type!=payment.EmploymentTypeSnapshot||current.Hours!=payment.WorkedHoursSnapshot||current.Rate!=payment.HourlyRateSnapshot||current.Base!=payment.BaseSalarySnapshot||current.Net!=payment.NetSalary)
                throw new ConflictException("Nguồn lương đã thay đổi. Hãy cập nhật Draft và rà soát trước khi xác nhận Paid.");
            if(!await repository.TryPayAsync(payment,actorUserId,timeProvider.GetUtcNow().UtcDateTime))throw new ConflictException("Phiếu lương đã thay đổi hoặc được xử lý bởi request khác. Hãy tải lại trước khi xác nhận.");
            await unitOfWork.CommitAsync();return Map((await repository.GetByIdAsync(id,false))!);
        }catch{await unitOfWork.RollbackAsync();throw;}
    }

    private async Task<SalaryCalculation> Calculate(int employeeId,int month,int year,decimal allowance,decimal deduction,bool allowInactiveExistingDraft)
    {
        var employee=await repository.GetEmployeeAsync(employeeId)??throw new KeyNotFoundException("Không tìm thấy nhân viên.");
        if(!employee.IsActive&&!allowInactiveExistingDraft)throw new ConflictException("Nhân viên inactive không thể phát sinh phiếu lương mới.");
        decimal baseAmount;decimal? hours=null;decimal? rate=null;
        if(employee.EmploymentType==EmploymentType.FullTime)
        {
            if(!employee.CurrentBaseSalary.HasValue)throw new ArgumentException("Nhân viên Full-time chưa cấu hình lương tháng.");
            baseAmount=employee.CurrentBaseSalary.Value;
        }
        else if(employee.EmploymentType==EmploymentType.PartTime)
        {
            if(!employee.HourlyRate.HasValue)throw new ArgumentException("Nhân viên Part-time chưa cấu hình đơn giá giờ.");
            if(await repository.HasOpenAssignedShiftInPeriodAsync(employeeId,month,year))throw new ConflictException("Kỳ lương còn ca Open. Hãy chốt toàn bộ ca trước khi lập hoặc trả lương.");
            hours=await repository.SumFinalizedHoursAsync(employeeId,month,year);rate=employee.HourlyRate.Value;
            try{baseAmount=decimal.Round(hours.Value*rate.Value,0,MidpointRounding.AwayFromZero);}catch(OverflowException){throw new ArgumentException("Giá trị lương vượt phạm vi hỗ trợ.");}
        }
        else throw new ArgumentException("Loại nhân viên không hợp lệ.");
        ValidateMoney(baseAmount,"Lương cơ bản");
        decimal net;try{net=baseAmount+allowance-deduction;}catch(OverflowException){throw new ArgumentException("Giá trị lương vượt phạm vi hỗ trợ.");}
        if(net<0)throw new ArgumentException("Lương thực nhận không được âm.");ValidateMoney(net,"Lương thực nhận");
        return new(employee.EmploymentType,hours,rate,baseAmount,net);
    }

    private async Task EnsureActiveAdmin(int id){var user=await users.GetByIdAsync(id);if(user is null||!user.IsActive||user.Role!=UserRole.Admin)throw new UnauthorizedAccessException("Tài khoản Admin không còn hợp lệ.");}
    private static void ValidatePeriod(int? month,int? year){if(month.HasValue&&(month<1||month>12))throw new ArgumentException("PayMonth phải từ 1 đến 12.");if(year.HasValue&&(year<2000||year>2100))throw new ArgumentException("PayYear phải từ 2000 đến 2100.");}
    private static void ValidateAmounts(decimal allowance,decimal deduction){ValidateMoney(allowance,"Phụ cấp");ValidateMoney(deduction,"Khấu trừ");}
    private static void ValidateMoney(decimal value,string name){if(value<0||decimal.Truncate(value)!=value||value>999999999999999999m)throw new ArgumentException($"{name} phải là số nguyên VNĐ không âm trong phạm vi decimal(18,0).");}
    private static string? Clean(string? v)=>string.IsNullOrWhiteSpace(v)?null:v.Trim();
    private static SalaryPaymentDto Map(SalaryPayment s)=>new(){SalaryPaymentId=s.SalaryPaymentId,EmployeeId=s.EmployeeId,EmployeeCode=s.Employee?.EmployeeCode??string.Empty,EmployeeName=s.Employee?.FullName??string.Empty,PayMonth=s.PayMonth,PayYear=s.PayYear,EmploymentTypeSnapshot=s.EmploymentTypeSnapshot,WorkedHoursSnapshot=s.WorkedHoursSnapshot,HourlyRateSnapshot=s.HourlyRateSnapshot,BaseSalarySnapshot=s.BaseSalarySnapshot,AllowanceAmount=s.AllowanceAmount,DeductionAmount=s.DeductionAmount,NetSalary=s.NetSalary,Status=s.Status,PaidByUserId=s.PaidByUserId,PaidAt=s.PaidAt,Note=s.Note,ConfirmationRevision=s.Status==SalaryPaymentStatus.Draft?CreateRevision(s):null};
    private static string CreateRevision(SalaryPayment s)
    {
        static string Decimal(decimal? value)=>value?.ToString("G29",CultureInfo.InvariantCulture)??"";
        // SQL datetime2 does not preserve DateTime.Kind. Persisted timestamps
        // are UTC by contract, so an Unspecified value must be interpreted as
        // UTC rather than converted from the server's local timezone.
        static long UtcTicks(DateTime value)=>value.Kind switch
        {
            DateTimeKind.Utc=>value.Ticks,
            DateTimeKind.Local=>value.ToUniversalTime().Ticks,
            _=>DateTime.SpecifyKind(value,DateTimeKind.Utc).Ticks
        };
        var canonical=string.Join('\u001f',s.SalaryPaymentId,UtcTicks(s.CreatedAt),s.UpdatedAt is { } updated?UtcTicks(updated):0,
            (int)s.EmploymentTypeSnapshot,Decimal(s.WorkedHoursSnapshot),Decimal(s.HourlyRateSnapshot),Decimal(s.BaseSalarySnapshot),
            Decimal(s.AllowanceAmount),Decimal(s.DeductionAmount),Decimal(s.NetSalary),s.Note??"");
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }
    private static bool RevisionMatches(SalaryPayment payment,string supplied)
    {
        if(string.IsNullOrWhiteSpace(supplied)||supplied.Length!=64)return false;
        try{return CryptographicOperations.FixedTimeEquals(Convert.FromHexString(CreateRevision(payment)),Convert.FromHexString(supplied));}
        catch(FormatException){return false;}
    }
    private sealed record SalaryCalculation(EmploymentType Type,decimal? Hours,decimal? Rate,decimal Base,decimal Net);
}
