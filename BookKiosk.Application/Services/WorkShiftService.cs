using BookKiosk.Application.DTOs.Common;
using BookKiosk.Application.DTOs.HR;
using BookKiosk.Application.Exceptions;
using BookKiosk.Application.Interfaces.Repositories;
using BookKiosk.Domain.Entities;
using BookKiosk.Domain.Enums;

namespace BookKiosk.Application.Services;

public interface IWorkShiftService
{
    Task<PaginatedResultDto<WorkShiftDto>> GetAsync(WorkShiftFilterDto filter);
    Task<WorkShiftDto> CreateAsync(CreateWorkShiftDto dto);
    Task<WorkShiftDto> UpdateAsync(int id, UpdateWorkShiftDto dto);
    Task<WorkShiftDto> UpdateAssignmentsAsync(int id, UpdateShiftAssignmentsDto dto);
    Task<WorkShiftDto> FinalizeAsync(int id, int actorUserId);
    Task<IReadOnlyList<ActivePosShiftDto>> GetActivePosShiftsAsync();
    Task<IReadOnlyList<HrKioskLookupDto>> GetKioskLookupAsync();
}

public sealed class WorkShiftService(IWorkShiftRepository repository, IUserRepository users, IUnitOfWork unitOfWork, TimeProvider timeProvider) : IWorkShiftService
{
    public async Task<PaginatedResultDto<WorkShiftDto>> GetAsync(WorkShiftFilterDto filter)
    {
        if (filter.Status.HasValue && !Enum.IsDefined(filter.Status.Value)) throw new ArgumentException("Trạng thái ca không hợp lệ.");
        if (filter.FromDate > filter.ToDate) throw new ArgumentException("Khoảng ngày không hợp lệ.");
        var(page,size)=PaginationGuard.Normalize(filter.Page,filter.PageSize,10,10);
        var (items,count)=await repository.GetPagedAsync(page,size,filter.FromDate,filter.ToDate,filter.Status);
        return new(){Items=items.Select(Map).ToList(),TotalCount=count,Page=page,PageSize=size};
    }

    public async Task<WorkShiftDto> CreateAsync(CreateWorkShiftDto dto)
    {
        NormalizeValidate(dto);
        var shift=new WorkShift{ShiftName=dto.ShiftName,WorkDate=dto.WorkDate,StartTime=dto.StartTime,EndTime=dto.EndTime};
        await repository.AddAsync(shift);await unitOfWork.SaveChangesAsync();return Map(shift);
    }

    public async Task<WorkShiftDto> UpdateAsync(int id, UpdateWorkShiftDto dto)
    {
        NormalizeValidate(dto);
        await unitOfWork.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        try
        {
            var shift=await repository.GetByIdAsync(id)??throw new KeyNotFoundException("Không tìm thấy ca làm.");
            if(shift.Status!=WorkShiftStatus.Open)throw new ConflictException("Chỉ ca Open mới được sửa.");
            var scheduleChanged=shift.WorkDate!=dto.WorkDate||shift.StartTime!=dto.StartTime||shift.EndTime!=dto.EndTime;
            var duration=HrTimePolicy.DurationHours(dto.WorkDate,dto.StartTime,dto.EndTime);
            foreach(var assignment in shift.Assignments.Where(a=>a.IsActive))
            {
                ValidateWorkedHours(assignment.WorkedHours,duration,assignment.EmployeeId,false);
                if(await repository.HasOverlappingAssignmentAsync(assignment.EmployeeId,dto.WorkDate,dto.StartTime,dto.EndTime,id))throw new ConflictException($"Nhân viên {assignment.EmployeeId} sẽ bị trùng ca sau khi cập nhật thời gian.");
                if(assignment.AssignedKioskId.HasValue&&await repository.HasOverlappingKioskAssignmentAsync(assignment.AssignedKioskId.Value,dto.WorkDate,dto.StartTime,dto.EndTime,id))throw new ConflictException($"Kiosk {assignment.AssignedKioskId} sẽ có nhiều người phụ trách trong thời gian trùng nhau.");
                if(!scheduleChanged)continue;
                if(await repository.AssignmentHasOrdersAsync(assignment.AssignmentId))throw new ConflictException("Ca đã phát sinh đơn hàng nên không được đổi ngày hoặc thời gian.");
                if(await repository.PeriodHasPaidSalaryAsync(assignment.EmployeeId,shift.WorkDate.Month,shift.WorkDate.Year))throw new ConflictException("Ca thuộc kỳ lương đã Paid nên không được đổi ngày hoặc thời gian.");
                if(await repository.PeriodHasPaidSalaryAsync(assignment.EmployeeId,dto.WorkDate.Month,dto.WorkDate.Year))throw new ConflictException("Không được chuyển ca vào kỳ lương đã Paid của nhân viên.");
            }
            shift.ShiftName=dto.ShiftName;shift.WorkDate=dto.WorkDate;shift.StartTime=dto.StartTime;shift.EndTime=dto.EndTime;shift.UpdatedAt=DateTime.UtcNow;
            await unitOfWork.SaveChangesAsync();await unitOfWork.CommitAsync();return Map((await repository.GetByIdAsync(id,false))!);
        }catch{await unitOfWork.RollbackAsync();throw;}
    }

    public async Task<WorkShiftDto> UpdateAssignmentsAsync(int id, UpdateShiftAssignmentsDto dto)
    {
        if(dto.Assignments==null)throw new ArgumentException("Danh sách phân công là bắt buộc.");
        if(dto.Assignments.Any(item=>item is null))throw new ArgumentException("Danh sách phân công chứa phần tử null không hợp lệ.");
        if(dto.Assignments.Select(a=>a.EmployeeId).Distinct().Count()!=dto.Assignments.Count)throw new ArgumentException("Một nhân viên không được lặp trong cùng ca.");
        if(dto.Assignments.Where(a=>a.IsActive&&a.AssignedKioskId.HasValue).Select(a=>a.AssignedKioskId).Distinct().Count()!=dto.Assignments.Count(a=>a.IsActive&&a.AssignedKioskId.HasValue))throw new ConflictException("Một Kiosk chỉ có một người phụ trách chính trong cùng ca.");
        await unitOfWork.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        try
        {
            var shift=await repository.GetByIdAsync(id)??throw new KeyNotFoundException("Không tìm thấy ca làm.");
            if(shift.Status!=WorkShiftStatus.Open)throw new ConflictException("Chỉ ca Open mới được sửa phân công.");
            var duration=HrTimePolicy.DurationHours(shift.WorkDate,shift.StartTime,shift.EndTime);
            var requested=dto.Assignments.ToDictionary(a=>a.EmployeeId);
            foreach(var existing in shift.Assignments)
            {
                if(!requested.TryGetValue(existing.EmployeeId,out var item))
                {
                    if(!existing.IsActive)continue;
                    if(await repository.AssignmentHasOrdersAsync(existing.AssignmentId))throw new ConflictException("Không được vô hiệu hóa phân công đã phát sinh Order.");
                    if(await repository.PeriodHasPaidSalaryAsync(existing.EmployeeId,shift.WorkDate.Month,shift.WorkDate.Year))throw new ConflictException("Không được xóa phân công thuộc kỳ lương đã Paid.");
                    existing.IsActive=false;existing.UpdatedAt=DateTime.UtcNow;continue;
                }
                var historicalUnchanged=HistoricalAssignmentUnchanged(existing,item);
                if(!existing.IsActive&&!item.IsActive)
                {
                    if(!historicalUnchanged)throw new ConflictException("Phân công lịch sử đã inactive chỉ được giữ nguyên, không được sửa Kiosk, giờ làm hoặc ghi chú.");
                    continue;
                }
                if(!await repository.EmployeeExistsAndActiveAsync(item.EmployeeId))throw new ConflictException($"Nhân viên {item.EmployeeId} đã inactive nên không thể được phân công hoặc kích hoạt lại.");
                ValidateWorkedHours(item.WorkedHours,duration,item.EmployeeId,false);
                if(item.AssignedKioskId.HasValue&&!await repository.KioskExistsAsync(item.AssignedKioskId.Value))throw new ArgumentException($"Kiosk {item.AssignedKioskId} không tồn tại.");
                var statusChanged=existing.IsActive!=item.IsActive;
                if((existing.AssignedKioskId!=item.AssignedKioskId||statusChanged)&&await repository.AssignmentHasOrdersAsync(existing.AssignmentId))throw new ConflictException("Không được đổi Kiosk hoặc trạng thái của phân công đã phát sinh Order.");
                if((existing.WorkedHours!=item.WorkedHours||statusChanged)&&await repository.PeriodHasPaidSalaryAsync(existing.EmployeeId,shift.WorkDate.Month,shift.WorkDate.Year))throw new ConflictException("Giờ làm hoặc trạng thái phân công thuộc kỳ lương Paid không được sửa.");
                if(!existing.IsActive&&!historicalUnchanged)throw new ConflictException("Không được sửa dữ liệu lịch sử khi kích hoạt lại phân công.");
                if(item.IsActive&&await repository.HasOverlappingAssignmentAsync(item.EmployeeId,shift.WorkDate,shift.StartTime,shift.EndTime,id))throw new ConflictException($"Nhân viên {item.EmployeeId} đã được phân vào ca trùng thời gian.");
                if(item.IsActive&&item.AssignedKioskId.HasValue&&await repository.HasOverlappingKioskAssignmentAsync(item.AssignedKioskId.Value,shift.WorkDate,shift.StartTime,shift.EndTime,id))throw new ConflictException($"Kiosk {item.AssignedKioskId} đã có người phụ trách ở ca trùng thời gian.");
                if(!AssignmentUnchanged(existing,item))Apply(existing,item);
            }
            foreach(var item in dto.Assignments.Where(i=>shift.Assignments.All(a=>a.EmployeeId!=i.EmployeeId)))
            {
                if(!await repository.EmployeeExistsAndActiveAsync(item.EmployeeId))throw new ConflictException($"Nhân viên {item.EmployeeId} không tồn tại hoặc đã inactive.");
                ValidateWorkedHours(item.WorkedHours,duration,item.EmployeeId,false);
                if(item.AssignedKioskId.HasValue&&!await repository.KioskExistsAsync(item.AssignedKioskId.Value))throw new ArgumentException($"Kiosk {item.AssignedKioskId} không tồn tại.");
                if(item.IsActive&&await repository.HasOverlappingAssignmentAsync(item.EmployeeId,shift.WorkDate,shift.StartTime,shift.EndTime,id))throw new ConflictException($"Nhân viên {item.EmployeeId} đã được phân vào ca trùng thời gian.");
                if(item.IsActive&&item.AssignedKioskId.HasValue&&await repository.HasOverlappingKioskAssignmentAsync(item.AssignedKioskId.Value,shift.WorkDate,shift.StartTime,shift.EndTime,id))throw new ConflictException($"Kiosk {item.AssignedKioskId} đã có người phụ trách ở ca trùng thời gian.");
                if(item.IsActive&&await repository.PeriodHasPaidSalaryAsync(item.EmployeeId,shift.WorkDate.Month,shift.WorkDate.Year))throw new ConflictException("Không được thêm phân công active vào kỳ lương đã Paid.");
                shift.Assignments.Add(new EmployeeShiftAssignment{EmployeeId=item.EmployeeId,AssignedKioskId=item.AssignedKioskId,WorkedHours=item.WorkedHours,IsActive=item.IsActive,Note=Clean(item.Note)});
            }
            await unitOfWork.SaveChangesAsync();await unitOfWork.CommitAsync();return Map((await repository.GetByIdAsync(id,false))!);
        }
        catch(Exception ex)when(UserService.IsUniqueConstraintViolation(ex)){await unitOfWork.RollbackAsync();throw new ConflictException("Phân công nhân viên hoặc Kiosk bị trùng.");}
        catch{await unitOfWork.RollbackAsync();throw;}
    }

    public async Task<WorkShiftDto> FinalizeAsync(int id,int actorUserId)
    {
        await EnsureActiveAdmin(actorUserId);
        await unitOfWork.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        try
        {
            var shift=await repository.GetByIdAsync(id)??throw new KeyNotFoundException("Không tìm thấy ca làm.");
            if(shift.Status!=WorkShiftStatus.Open)throw new ConflictException("Ca không còn ở trạng thái Open.");
            var active=shift.Assignments.Where(a=>a.IsActive).ToList();
            if(active.Count==0||active.Any(a=>!a.WorkedHours.HasValue))throw new ConflictException("Mọi phân công active phải có giờ làm trước khi chốt ca.");
            var duration=HrTimePolicy.DurationHours(shift.WorkDate,shift.StartTime,shift.EndTime);
            foreach(var assignment in active)
            {
                ValidateWorkedHours(assignment.WorkedHours,duration,assignment.EmployeeId,true);
                if(await repository.PeriodHasPaidSalaryAsync(assignment.EmployeeId,shift.WorkDate.Month,shift.WorkDate.Year))throw new ConflictException("Không được chốt thêm giờ công vào kỳ lương đã Paid.");
                if(await repository.HasOverlappingAssignmentAsync(assignment.EmployeeId,shift.WorkDate,shift.StartTime,shift.EndTime,id))throw new ConflictException($"Nhân viên {assignment.EmployeeId} đang có ca trùng thời gian.");
                if(assignment.AssignedKioskId.HasValue&&await repository.HasOverlappingKioskAssignmentAsync(assignment.AssignedKioskId.Value,shift.WorkDate,shift.StartTime,shift.EndTime,id))throw new ConflictException($"Kiosk {assignment.AssignedKioskId} đang có phân công trùng thời gian.");
            }
            var finalizedAt=timeProvider.GetUtcNow().UtcDateTime;
            if(!await repository.TryFinalizeAsync(id,actorUserId,finalizedAt))throw new ConflictException("Ca đã được chốt hoặc thay đổi bởi request khác.");
            // ExecuteUpdate bypasses EF's change tracker. Keep the already-loaded aggregate in sync so
            // the response cannot report Open after SQL has atomically persisted Finalized.
            shift.Status=WorkShiftStatus.Finalized;shift.FinalizedByUserId=actorUserId;shift.FinalizedAt=finalizedAt;
            await unitOfWork.CommitAsync();return Map(shift);
        }catch{await unitOfWork.RollbackAsync();throw;}
    }

    public async Task<IReadOnlyList<ActivePosShiftDto>> GetActivePosShiftsAsync()
    {
        var shifts=await repository.GetActiveShiftsAsync(HrTimePolicy.VietnamNow(timeProvider));
        return shifts.Select(s=>new ActivePosShiftDto{WorkShiftId=s.WorkShiftId,ShiftName=s.ShiftName,WorkDate=s.WorkDate,StartTime=s.StartTime,EndTime=s.EndTime,
            Employees=s.Assignments.Where(a=>a.IsActive&&a.Employee.IsActive).OrderBy(a=>a.Employee.EmployeeCode).Select(a=>new ActivePosEmployeeDto{AssignmentId=a.AssignmentId,EmployeeCode=a.Employee.EmployeeCode,EmployeeName=a.Employee.FullName}).ToList()}).Where(s=>s.Employees.Count>0).ToList();
    }

    public async Task<IReadOnlyList<HrKioskLookupDto>> GetKioskLookupAsync() =>
        (await repository.GetKioskLookupAsync()).Select(k=>new HrKioskLookupDto{KioskId=k.KioskId,KioskName=k.KioskName,Status=k.Status,AreaName=k.Area?.Name}).ToList();

    private async Task EnsureActiveAdmin(int id){var user=await users.GetByIdAsync(id);if(user is null||!user.IsActive||user.Role!=UserRole.Admin)throw new UnauthorizedAccessException("Tài khoản Admin không còn hợp lệ.");}
    private static void ValidateWorkedHours(decimal? hours,decimal duration,int employeeId,bool required){if(required&&!hours.HasValue)throw new ConflictException($"Nhân viên {employeeId} chưa có giờ làm thực tế.");if(hours is <0||hours>duration||(hours.HasValue&&decimal.Round(hours.Value,2)!=hours.Value))throw new ArgumentException($"Giờ làm của nhân viên {employeeId} phải từ 0 đến {duration:0.##} và tối đa hai số lẻ.");}
    private static void NormalizeValidate(CreateWorkShiftDto dto){dto.ShiftName=(dto.ShiftName??string.Empty).Trim();if(dto.ShiftName.Length is <1 or >100)throw new ArgumentException("Tên ca bắt buộc và tối đa 100 ký tự.");if(dto.StartTime==dto.EndTime)throw new ArgumentException("StartTime và EndTime không được bằng nhau; ca 24 giờ chưa được phê duyệt.");}
    private static void Apply(EmployeeShiftAssignment a,UpdateShiftAssignmentItemDto i){a.AssignedKioskId=i.AssignedKioskId;a.WorkedHours=i.WorkedHours;a.IsActive=i.IsActive;a.Note=Clean(i.Note);a.UpdatedAt=DateTime.UtcNow;}
    private static bool AssignmentUnchanged(EmployeeShiftAssignment a,UpdateShiftAssignmentItemDto i)=>a.AssignedKioskId==i.AssignedKioskId&&a.WorkedHours==i.WorkedHours&&a.IsActive==i.IsActive&&a.Note==Clean(i.Note);
    private static bool HistoricalAssignmentUnchanged(EmployeeShiftAssignment a,UpdateShiftAssignmentItemDto i)=>a.AssignedKioskId==i.AssignedKioskId&&a.WorkedHours==i.WorkedHours&&a.Note==Clean(i.Note);
    private static string? Clean(string? v)=>string.IsNullOrWhiteSpace(v)?null:v.Trim();
    private static WorkShiftDto Map(WorkShift s)=>new(){WorkShiftId=s.WorkShiftId,ShiftName=s.ShiftName,WorkDate=s.WorkDate,StartTime=s.StartTime,EndTime=s.EndTime,Status=s.Status,FinalizedAt=s.FinalizedAt,FinalizedByUserId=s.FinalizedByUserId,Assignments=s.Assignments.Select(a=>new ShiftAssignmentDto{AssignmentId=a.AssignmentId,EmployeeId=a.EmployeeId,EmployeeCode=a.Employee?.EmployeeCode??string.Empty,EmployeeName=a.Employee?.FullName??string.Empty,AssignedKioskId=a.AssignedKioskId,AssignedKioskName=a.AssignedKiosk?.KioskName,WorkedHours=a.WorkedHours,IsActive=a.IsActive,Note=a.Note}).ToList()};
}
