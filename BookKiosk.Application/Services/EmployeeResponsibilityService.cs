using System.Security.Cryptography;
using System.Text;
using BookKiosk.Application.Exceptions;
using BookKiosk.Application.Interfaces.Repositories;
using Microsoft.Extensions.Configuration;

namespace BookKiosk.Application.Services;

public sealed record EmployeeResponsibility(
    int AssignmentId,
    int EmployeeId,
    string EmployeeCode,
    string EmployeeName,
    int? KioskId);

public interface IEmployeeResponsibilityService
{
    Task<EmployeeResponsibility?> ResolvePosAsync(int? assignmentId);
    Task<EmployeeResponsibility?> ResolveKioskAsync(int? kioskId, string? credential);
    bool IsStrictPosAssignmentRequired();
}

public sealed class EmployeeResponsibilityService(
    IWorkShiftRepository workShifts,
    IConfiguration configuration,
    TimeProvider timeProvider) : IEmployeeResponsibilityService
{
    public bool IsStrictPosAssignmentRequired() => IsEnabled("HrIdentity:StrictPosAssignment");

    public async Task<EmployeeResponsibility?> ResolvePosAsync(int? assignmentId)
    {
        var strict = IsStrictPosAssignmentRequired();
        if (!assignmentId.HasValue)
        {
            if (strict) throw new ConflictException("POS phải chọn nhân viên đang trực ca trước khi thanh toán.");
            return null;
        }

        var assignment = await workShifts.GetValidAssignmentAsync(assignmentId.Value, HrTimePolicy.VietnamNow(timeProvider));
        if (assignment is null)
            throw new ConflictException("Phân công nhân viên không hợp lệ hoặc không thuộc ca đang hoạt động.");

        return Map(assignment);
    }

    public async Task<EmployeeResponsibility?> ResolveKioskAsync(int? kioskId, string? credential)
    {
        var strict = IsEnabled("HrIdentity:StrictKioskIdentity");
        if (!kioskId.HasValue)
        {
            if (strict) throw new ConflictException("KioskId là bắt buộc khi chế độ định danh thiết bị được bật.");
            return null;
        }

        var configuredSecret = configuration[$"HrIdentity:KioskCredentials:{kioskId.Value}"];
        if (string.IsNullOrWhiteSpace(configuredSecret) || !FixedTimeEquals(configuredSecret, credential))
            throw new UnauthorizedAccessException("Thông tin xác thực Kiosk không hợp lệ.");

        if (!await workShifts.KioskExistsAsync(kioskId.Value))
            throw new KeyNotFoundException("Không tìm thấy Kiosk.");

        var assignments = await workShifts.GetValidKioskAssignmentsAsync(kioskId.Value, HrTimePolicy.VietnamNow(timeProvider));
        if (assignments.Count != 1)
            throw new ConflictException(assignments.Count == 0
                ? "Kiosk chưa có nhân viên phụ trách trong ca đang hoạt động."
                : "Kiosk có nhiều nhân viên phụ trách cùng lúc; cần xử lý phân công trước khi bán hàng.");

        return Map(assignments[0]);
    }

    private static EmployeeResponsibility Map(Domain.Entities.EmployeeShiftAssignment assignment) => new(
        assignment.AssignmentId,
        assignment.EmployeeId,
        assignment.Employee.EmployeeCode,
        assignment.Employee.FullName,
        assignment.AssignedKioskId);

    private static bool FixedTimeEquals(string expected, string? actual)
    {
        if (actual is null) return false;
        var expectedHash = SHA256.HashData(Encoding.UTF8.GetBytes(expected));
        var actualHash = SHA256.HashData(Encoding.UTF8.GetBytes(actual));
        return CryptographicOperations.FixedTimeEquals(expectedHash, actualHash);
    }

    private bool IsEnabled(string key) =>
        bool.TryParse(configuration[key], out var enabled) && enabled;
}
