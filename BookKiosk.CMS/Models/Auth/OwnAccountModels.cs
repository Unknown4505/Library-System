using System.ComponentModel.DataAnnotations;
using System.Text;

namespace BookKiosk.CMS.Models.Auth;

public sealed record OwnAccountProfile(int UserId, string Username, string FullName, string Role, bool IsActive);

public sealed record OwnAccountProfilePage(OwnAccountProfile? Profile, string? Error);

public sealed class ChangeOwnPasswordForm : IValidatableObject
{
    public string? CurrentPassword { get; set; }
    public string? NewPassword { get; set; }
    public string? ConfirmPassword { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (string.IsNullOrWhiteSpace(CurrentPassword) || CurrentPassword.Length > 1024)
            yield return new ValidationResult("Nhập mật khẩu hiện tại hợp lệ.", [nameof(CurrentPassword)]);

        var next = NewPassword;
        if (string.IsNullOrWhiteSpace(next) || next.Length < 8 || Encoding.UTF8.GetByteCount(next) > 72 ||
            !next.Any(c => c is >= 'A' and <= 'Z') || !next.Any(c => c is >= 'a' and <= 'z') ||
            !next.Any(char.IsDigit) || next.Any(char.IsControl))
            yield return new ValidationResult("Mật khẩu mới cần ít nhất 8 ký tự, có chữ hoa, chữ thường và chữ số, tối đa 72 byte UTF-8 và không chứa ký tự điều khiển.", [nameof(NewPassword)]);
        else if (next == CurrentPassword)
            yield return new ValidationResult("Mật khẩu mới phải khác mật khẩu hiện tại.", [nameof(NewPassword)]);

        if (string.IsNullOrEmpty(ConfirmPassword) || ConfirmPassword != next)
            yield return new ValidationResult("Xác nhận mật khẩu phải khớp mật khẩu mới.", [nameof(ConfirmPassword)]);
    }
}
