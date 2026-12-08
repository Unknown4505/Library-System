using System;
using System.Linq;
using System.Windows.Input;
using BookKiosk.Kiosk.Services;
using BookKiosk.Kiosk.Services.Api;
using BookKiosk.Kiosk.Pages;
using BookKiosk.Application.DTOs.Order;

namespace BookKiosk.Kiosk.ViewModels
{
    /// <summary>
    /// [MEMBER-01] Trạng thái tra cứu thành viên. Phân biệt rõ các trường hợp để CanConfirm() không tự fallback sang MemberId = null.
    /// </summary>
    public enum MemberLookupState
    {
        /// <summary>Chưa nhập số điện thoại — khách vãng lai mặc định.</summary>
        Idle,
        /// <summary>Đang gọi API tra cứu.</summary>
        Checking,
        /// <summary>Lookup thành công, MemberId != null.</summary>
        Verified,
        /// <summary>SĐT không tịn tại trong hệ thống (NOT_FOUND).</summary>
        NotFound,
        /// <summary>Lỗi mạng hoặc server 5xx.</summary>
        Failed,
        /// <summary>User chủ động bỏ qua thành viên — cho phép tạo đơn khách.</summary>
        Skipped
    }

    public enum ContextMessageKind
    {
        None,
        Error,
        Warning,
        Success,
        Information
    }

    public class MemberViewModel : BaseViewModel
    {
        private readonly CartService _cartService;
        private readonly NavigationService _navigationService;
        private readonly IBookKioskApiClient _api;
        private CheckoutPreviewResponseDto? _acceptedQuote;
        private bool _isQuoteCurrent;
        private int _previewVersion;
        private CancellationTokenSource? _pointsPreviewDelay;

        public bool HasCurrentQuote => _isQuoteCurrent && _acceptedQuote?.CheckoutEligible == true;
        public decimal ProductDiscountAmount => HasCurrentQuote ? _acceptedQuote?.ProductDiscountAmount ?? 0m : 0m;
        public decimal OrderDiscountAmount => HasCurrentQuote ? _acceptedQuote?.OrderDiscountAmount ?? 0m : 0m;
        public decimal VoucherDiscountAmount => HasCurrentQuote ? _acceptedQuote?.VoucherDiscountAmount ?? 0m : 0m;
        public decimal PointsDiscountAmount => HasCurrentQuote ? _acceptedQuote?.PointsUsedAmount ?? 0m : 0m;
        public decimal PromotionDiscountAmount => HasCurrentQuote ? _acceptedQuote?.DiscountAmount ?? 0m : 0m;
        public decimal TotalSavings => PromotionDiscountAmount + PointsDiscountAmount;
        public int MaxPointsAllowed => _acceptedQuote?.MaxPointsAllowed ?? 0;
        public bool VoucherAllowed => _acceptedQuote?.VoucherAllowed ?? true;
        public string ProductDiscountText => HasCurrentQuote ? $"- {ProductDiscountAmount:N0} ₫" : "—";
        public string OrderDiscountText => HasCurrentQuote ? $"- {OrderDiscountAmount:N0} ₫" : "—";
        public string VoucherDiscountText => HasCurrentQuote ? $"- {VoucherDiscountAmount:N0} ₫" : "—";
        public string PointsDiscountText => HasCurrentQuote ? $"- {PointsDiscountAmount:N0} ₫" : "—";
        public string TotalSavingsText => HasCurrentQuote ? $"{TotalSavings:N0} ₫" : "—";
        public string TotalAmountText => HasCurrentQuote ? $"{_acceptedQuote!.TotalAmount:N0} ₫" : "—";

        private string _memberLookupMessage = string.Empty;
        public string MemberLookupMessage
        {
            get => _memberLookupMessage;
            private set { if (_memberLookupMessage == value) return; _memberLookupMessage = value; OnPropertyChanged(); }
        }
        private ContextMessageKind _memberLookupMessageKind;
        public ContextMessageKind MemberLookupMessageKind
        {
            get => _memberLookupMessageKind;
            private set { if (_memberLookupMessageKind == value) return; _memberLookupMessageKind = value; OnPropertyChanged(); }
        }

        private string _pointsValidationMessage = string.Empty;
        public string PointsValidationMessage
        {
            get => _pointsValidationMessage;
            private set { if (_pointsValidationMessage == value) return; _pointsValidationMessage = value; OnPropertyChanged(); }
        }
        private ContextMessageKind _pointsValidationMessageKind;
        public ContextMessageKind PointsValidationMessageKind
        {
            get => _pointsValidationMessageKind;
            private set { if (_pointsValidationMessageKind == value) return; _pointsValidationMessageKind = value; OnPropertyChanged(); }
        }

        private string _voucherValidationMessage = string.Empty;
        public string VoucherValidationMessage
        {
            get => _voucherValidationMessage;
            private set { if (_voucherValidationMessage == value) return; _voucherValidationMessage = value; OnPropertyChanged(); }
        }
        private ContextMessageKind _voucherValidationMessageKind;
        public ContextMessageKind VoucherValidationMessageKind
        {
            get => _voucherValidationMessageKind;
            private set { if (_voucherValidationMessageKind == value) return; _voucherValidationMessageKind = value; OnPropertyChanged(); }
        }

        private string _checkoutErrorMessage = string.Empty;
        public string CheckoutErrorMessage
        {
            get => _checkoutErrorMessage;
            private set { if (_checkoutErrorMessage == value) return; _checkoutErrorMessage = value; OnPropertyChanged(); }
        }
        private ContextMessageKind _checkoutMessageKind;
        public ContextMessageKind CheckoutMessageKind
        {
            get => _checkoutMessageKind;
            private set { if (_checkoutMessageKind == value) return; _checkoutMessageKind = value; OnPropertyChanged(); }
        }

        public int? MemberId { get; private set; }

        private string _voucherCode = string.Empty;
        public string VoucherCode
        {
            get => _voucherCode;
            set
            {
                var normalized = (value ?? string.Empty).Trim().ToUpperInvariant();
                if (_voucherCode == normalized) return;
                _voucherCode = normalized;
                OnPropertyChanged();
                OnPropertyChanged(nameof(HasVoucherCode));
                SetVoucherMessage(string.Empty, ContextMessageKind.None);
                SetCheckoutMessage(string.Empty, ContextMessageKind.None);
                InvalidateQuoteDisplay();
                CommandManager.InvalidateRequerySuggested();
            }
        }
        public bool HasVoucherCode => !string.IsNullOrWhiteSpace(_voucherCode);

        // [MEMBER-01] Trạng thái lookup chính xác
        private MemberLookupState _lookupState = MemberLookupState.Idle;
        public MemberLookupState LookupState
        {
            get => _lookupState;
            private set
            {
                _lookupState = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsCheckingMember));
                OnPropertyChanged(nameof(ShowSkipButton));
                System.Windows.Input.CommandManager.InvalidateRequerySuggested();
            }
        }

        /// <summary>Backward-compat: true khi đang gọi API.</summary>
        public bool IsCheckingMember => _lookupState == MemberLookupState.Checking;

        /// <summary>[MEMBER-01] Nút Bỏ qua chỉ hiện khi lookup thất bại (NotFound hoặc Failed).</summary>
        public bool ShowSkipButton => _lookupState == MemberLookupState.NotFound || _lookupState == MemberLookupState.Failed;

        private int _phoneCheckVersion = 0;
        private string _phoneNumber = "";
        public string PhoneNumber
        {
            get => _phoneNumber;
            set 
            { 
                if (_phoneNumber == value) return;

                _phoneNumber = value; 
                OnPropertyChanged();
                
                // FE-14: Luôn hủy tra cứu cũ và reset ngay lập tức MemberId, điểm về trạng thái ban đầu
                _phoneCheckVersion++;
                MemberId = null;
                AvailablePoints = 0;
                PointsUsed = 0;
                SetMemberMessage(string.Empty, ContextMessageKind.None);
                SetPointsMessage(string.Empty, ContextMessageKind.None);
                SetCheckoutMessage(string.Empty, ContextMessageKind.None);
                InvalidateQuoteDisplay();

                if (string.IsNullOrWhiteSpace(_phoneNumber))
                {
                    // Không nhập số điện thoại vẫn là luồng khách vãng lai hợp lệ.
                    LookupState = MemberLookupState.Idle;
                }
                else if (_phoneNumber.Any(character => !char.IsDigit(character)))
                {
                    LookupState = MemberLookupState.Idle;
                    SetMemberMessage("Số điện thoại chỉ được gồm chữ số.", ContextMessageKind.Error);
                }
                else if (_phoneNumber.Length != 10)
                {
                    LookupState = MemberLookupState.Idle;
                    SetMemberMessage("Số điện thoại phải có đúng 10 chữ số.", ContextMessageKind.Error);
                }
                else if (!IsVietnamMobilePhone(_phoneNumber))
                {
                    LookupState = MemberLookupState.Idle;
                    SetMemberMessage(
                        "Số điện thoại phải bắt đầu bằng 03, 05, 07, 08 hoặc 09.",
                        ContextMessageKind.Error);
                }
                else
                {
                    // [MEMBER-01] Chuyển sang Checking trước khi gọi API
                    LookupState = MemberLookupState.Checking;
                    SetMemberMessage("Đang kiểm tra thông tin thành viên...", ContextMessageKind.Information);
                    CheckMemberPhoneAsync(_phoneNumber);
                }
            }
        }

        private static bool IsVietnamMobilePhone(string phone) =>
            phone.StartsWith("03", StringComparison.Ordinal)
            || phone.StartsWith("05", StringComparison.Ordinal)
            || phone.StartsWith("07", StringComparison.Ordinal)
            || phone.StartsWith("08", StringComparison.Ordinal)
            || phone.StartsWith("09", StringComparison.Ordinal);

        private async void CheckMemberPhoneAsync(string phone)
        {
            int currentVersion = _phoneCheckVersion;
            try
            {
                var response = await _api.GetMemberByPhoneAsync(phone);
                
                // FE-14: Chỉ chấp nhận kết quả tương ứng SĐT hiện tại và version mới nhất
                if (currentVersion != _phoneCheckVersion || phone != _phoneNumber)
                {
                    return;
                }

                if (response != null && response.Success && response.Data != null)
                {
                    AvailablePoints = response.Data.Points;
                    MemberId = response.Data.MemberId;
                    SetMemberMessage($"Đã xác nhận thành viên. Số dư hiện tại: {AvailablePoints:N0} điểm.", ContextMessageKind.Success);

                    // [MEMBER-01] Lookup thành công
                    LookupState = MemberLookupState.Verified;
                    await RefreshPreviewAsync(includeDraftVoucher: false);
                }
                else
                {
                    AvailablePoints = 0;
                    MemberId = null;
                    PointsUsed = 0;
                    SetMemberMessage(
                        response?.Message ?? "Số điện thoại chưa được đăng ký thành viên. Vui lòng đăng ký ở quầy.",
                        ContextMessageKind.Error);

                    // [MEMBER-01] NOT_FOUND — hiện nút Bỏ qua, khóa Confirm
                    LookupState = MemberLookupState.NotFound;
                }
            }
            catch
            {
                if (currentVersion != _phoneCheckVersion || phone != _phoneNumber) return;
                AvailablePoints = 0;
                MemberId = null;
                PointsUsed = 0;
                SetMemberMessage(
                    "Không thể kết nối máy chủ để kiểm tra thành viên. Vui lòng thử lại hoặc bỏ qua.",
                    ContextMessageKind.Error);

                // [MEMBER-01] Lỗi mạng/500 — hiện nút Bỏ qua, khóa Confirm
                LookupState = MemberLookupState.Failed;
            }
            // Không có finally reset IsCheckingMember — LookupState đã thay thế.
        }

        private int _availablePoints = 0;
        public int AvailablePoints
        {
            get => _availablePoints;
            set 
            { 
                _availablePoints = value; 
                OnPropertyChanged(); 
            }
        }

        /// <summary>
        /// FE-12: Tính số điểm tối đa được phép dùng cho đơn hiện tại:
        /// - Giới hạn trần 0..100 điểm/đơn
        /// - Không vượt số dư khả dụng (AvailablePoints)
        /// - Không vượt giá trị thanh toán của đơn (SubTotal / 1000m)
        /// </summary>
        public int GetMaxPointsAllowed()
        {
            return _acceptedQuote?.MaxPointsAllowed ?? 0;
        }

        private int _pointsUsed = 0;
        public int PointsUsed
        {
            get => _pointsUsed;
            set => SetPointsInputValue(value, showZero: false);
        }

        private void SetPointsInputValue(int value, bool showZero)
        {
            _pointsUsed = Math.Max(0, value);
            OnPropertyChanged(nameof(PointsUsed));
            OnPropertyChanged(nameof(Discount));
            OnPropertyChanged(nameof(TotalAmount));

            string newText = _pointsUsed > 0 || showZero ? _pointsUsed.ToString() : string.Empty;
            if (_pointsUsedText != newText)
            {
                _pointsUsedText = newText;
                OnPropertyChanged(nameof(PointsUsedText));
            }
        }

        private int GetConfirmedMaxPoints(CheckoutPreviewResponseDto quote) =>
            Math.Max(0, Math.Min(100, Math.Min(AvailablePoints, quote.MaxPointsAllowed)));

        private bool TryAutoClampPoints(CheckoutPreviewResponseDto quote)
        {
            if (!int.TryParse(PointsUsedText, out int requestedPoints)) return false;

            int confirmedMax = GetConfirmedMaxPoints(quote);
            if (requestedPoints <= confirmedMax) return false;

            SetPointsInputValue(confirmedMax, showZero: true);
            SetPointsMessage(
                $"Đã điều chỉnh về tối đa {confirmedMax:N0} điểm.",
                ContextMessageKind.Information);
            InvalidateQuoteDisplay();
            SchedulePointsPreviewRefresh();
            return true;
        }

        private string _pointsUsedText = "";
        public string PointsUsedText
        {
            get => _pointsUsedText;
            set
            {
                if (_pointsUsedText == value) return;
                int? confirmedMax = HasCurrentQuote && _acceptedQuote != null
                    ? GetConfirmedMaxPoints(_acceptedQuote)
                    : null;
                _pointsUsedText = value ?? string.Empty;
                OnPropertyChanged();
                _pointsPreviewDelay?.Cancel();
                SetCheckoutMessage(string.Empty, ContextMessageKind.None);
                InvalidateQuoteDisplay();

                if (string.IsNullOrWhiteSpace(_pointsUsedText))
                {
                    SetPointsInputValue(0, showZero: false);
                    SetPointsMessage(string.Empty, ContextMessageKind.None);
                    SchedulePointsPreviewRefresh();
                    return;
                }

                if (!int.TryParse(_pointsUsedText, out int parsed))
                {
                    SetPointsMessage("Điểm sử dụng phải là số nguyên.", ContextMessageKind.Error);
                    return;
                }

                if (parsed < 0)
                {
                    SetPointsInputValue(0, showZero: true);
                    SetPointsMessage("Đã điều chỉnh số điểm về 0.", ContextMessageKind.Information);
                    SchedulePointsPreviewRefresh();
                    return;
                }

                if (confirmedMax.HasValue && parsed > confirmedMax.Value)
                {
                    SetPointsInputValue(confirmedMax.Value, showZero: true);
                    SetPointsMessage(
                        $"Đã điều chỉnh về tối đa {confirmedMax.Value:N0} điểm.",
                        ContextMessageKind.Information);
                    SchedulePointsPreviewRefresh();
                    return;
                }

                SetPointsInputValue(parsed, showZero: true);
                SetPointsMessage(string.Empty, ContextMessageKind.None);
                SchedulePointsPreviewRefresh();
            }
        }

        public decimal SubTotal => _cartService.GetTotalAmount();
        
        public decimal Discount => PointsDiscountAmount;

        public decimal TotalAmount
        {
            get
            {
                return HasCurrentQuote ? _acceptedQuote?.TotalAmount ?? SubTotal : SubTotal;
            }
        }

        public ICommand ConfirmCommand { get; }
        public ICommand PreviewPromotionCommand { get; }
        public ICommand RemoveVoucherCommand { get; }
        public ICommand UseMaxPointsCommand { get; }

        /// <summary>[MEMBER-01] Cho phép user chủ động bỏ qua thành viên và tạo đơn khách.</summary>
        public ICommand SkipMemberCommand { get; }

        /// <summary>Quay lại trang trước (SearchPage / Giỏ hàng).</summary>
        public ICommand BackCommand { get; }

        public MemberViewModel(CartService cartService, NavigationService navigationService, IBookKioskApiClient api)
        {
            _cartService = cartService;
            _navigationService = navigationService;
            _api = api;

            // FE-14 & FE-19: Chặn re-entry / double-click và chặn confirm khi đang tra cứu SĐT
            ConfirmCommand = new RelayCommand(_ => ExecuteConfirm(), _ => CanConfirm());
            PreviewPromotionCommand = new RelayCommand(_ => ExecutePreviewPromotion(), _ => !IsLoading && _cartService.Items.Any());
            RemoveVoucherCommand = new RelayCommand(_ => ExecuteRemoveVoucher(), _ => !IsLoading && HasVoucherCode);
            UseMaxPointsCommand = new RelayCommand(_ => ExecuteUseMaxPoints());

            // [MEMBER-01] Nút Bỏ qua chỉ active khi lookup thất bại
            SkipMemberCommand = new RelayCommand(_ => ExecuteSkipMember(), _ => CanSkip());

            // Nút quay lại trang trước
            BackCommand = new RelayCommand(_ => ExecuteBack(), _ => !IsLoading);
        }

        private static bool IsBlocking(ContextMessageKind kind) =>
            kind == ContextMessageKind.Error || kind == ContextMessageKind.Warning;

        private void SetMemberMessage(string message, ContextMessageKind kind)
        {
            MemberLookupMessage = message;
            MemberLookupMessageKind = string.IsNullOrWhiteSpace(message) ? ContextMessageKind.None : kind;
            CommandManager.InvalidateRequerySuggested();
        }

        private void SetPointsMessage(string message, ContextMessageKind kind)
        {
            PointsValidationMessage = message;
            PointsValidationMessageKind = string.IsNullOrWhiteSpace(message) ? ContextMessageKind.None : kind;
            CommandManager.InvalidateRequerySuggested();
        }

        private void SetVoucherMessage(string message, ContextMessageKind kind)
        {
            VoucherValidationMessage = message;
            VoucherValidationMessageKind = string.IsNullOrWhiteSpace(message) ? ContextMessageKind.None : kind;
            CommandManager.InvalidateRequerySuggested();
        }

        private void SetCheckoutMessage(string message, ContextMessageKind kind)
        {
            CheckoutErrorMessage = message;
            CheckoutMessageKind = string.IsNullOrWhiteSpace(message) ? ContextMessageKind.None : kind;
            CommandManager.InvalidateRequerySuggested();
        }

        private void InvalidateQuoteDisplay()
        {
            _previewVersion++;
            _isQuoteCurrent = false;
            RaiseQuoteProperties();
        }

        private void SchedulePointsPreviewRefresh()
        {
            _pointsPreviewDelay?.Cancel();
            var delay = new CancellationTokenSource();
            _pointsPreviewDelay = delay;
            _ = RefreshPointsPreviewAfterInputAsync(delay);
        }

        private async Task RefreshPointsPreviewAfterInputAsync(CancellationTokenSource delay)
        {
            try
            {
                await Task.Delay(TimeSpan.FromMilliseconds(250), delay.Token);
                while (IsLoading)
                    await Task.Delay(TimeSpan.FromMilliseconds(50), delay.Token);

                if (ReferenceEquals(_pointsPreviewDelay, delay))
                    await RefreshPreviewAsync(includeDraftVoucher: false);
            }
            catch (OperationCanceledException)
            {
                // Một giá trị điểm mới hơn đã thay thế lần refresh này.
            }
            finally
            {
                if (ReferenceEquals(_pointsPreviewDelay, delay))
                    _pointsPreviewDelay = null;
                delay.Dispose();
            }
        }

        private static bool IsPointsMessage(string message) =>
            message.Contains("điểm", StringComparison.OrdinalIgnoreCase)
            || message.Contains("point", StringComparison.OrdinalIgnoreCase);

        private static bool IsVoucherMessage(string message) =>
            message.Contains("voucher", StringComparison.OrdinalIgnoreCase)
            || message.Contains("mã ưu đãi", StringComparison.OrdinalIgnoreCase);

        private static ContextMessageKind GetValidationKind(IEnumerable<string> messages) =>
            messages.All(message =>
                message.Contains("tối đa", StringComparison.OrdinalIgnoreCase)
                || message.Contains("giới hạn", StringComparison.OrdinalIgnoreCase)
                || message.Contains("không vượt", StringComparison.OrdinalIgnoreCase)
                || message.Contains("chỉ có thể", StringComparison.OrdinalIgnoreCase))
                ? ContextMessageKind.Warning
                : ContextMessageKind.Error;

        private bool CanConfirm()
        {
            return !IsLoading && !IsCheckingMember && _cartService.Items.Any();
        }

        private bool ValidateMemberForConfirm()
        {
            if (_lookupState == MemberLookupState.Verified && MemberId.HasValue) return true;
            if (_lookupState == MemberLookupState.Skipped) return true;
            if (string.IsNullOrWhiteSpace(PhoneNumber) && _lookupState == MemberLookupState.Idle) return true;

            if (_lookupState == MemberLookupState.Checking)
                SetMemberMessage("Đang kiểm tra thông tin thành viên, vui lòng đợi...", ContextMessageKind.Information);
            else if (PhoneNumber.Any(character => !char.IsDigit(character)))
                SetMemberMessage("Số điện thoại chỉ được gồm chữ số.", ContextMessageKind.Error);
            else if (PhoneNumber.Length != 10)
                SetMemberMessage("Số điện thoại phải có đúng 10 chữ số.", ContextMessageKind.Error);
            else if (!IsVietnamMobilePhone(PhoneNumber))
                SetMemberMessage("Số điện thoại phải bắt đầu bằng 03, 05, 07, 08 hoặc 09.", ContextMessageKind.Error);
            else if (_lookupState == MemberLookupState.NotFound)
                SetMemberMessage(
                    "Số điện thoại không tìm thấy. Vui lòng nhập lại hoặc nhấn 'Bỏ qua tích điểm' để tiếp tục.",
                    ContextMessageKind.Error);
            else if (_lookupState == MemberLookupState.Failed)
                SetMemberMessage(
                    "Lỗi kết nối. Vui lòng thử lại hoặc nhấn 'Bỏ qua tích điểm' để tiếp tục.",
                    ContextMessageKind.Error);
            else
                SetMemberMessage("Số điện thoại chưa được xác nhận. Vui lòng kiểm tra lại.", ContextMessageKind.Error);

            return false;
        }

        private bool ValidatePointsForConfirm()
        {
            if (string.IsNullOrWhiteSpace(PointsUsedText)) return true;
            if (!int.TryParse(PointsUsedText, out int parsed))
            {
                SetPointsMessage("Điểm sử dụng phải là số nguyên.", ContextMessageKind.Error);
                return false;
            }
            if (parsed < 0)
            {
                SetPointsMessage("Số điểm sử dụng không được là số âm.", ContextMessageKind.Error);
                return false;
            }
            if (parsed > 100)
            {
                SetPointsMessage("Mỗi đơn hàng chỉ được sử dụng tối đa 100 điểm.", ContextMessageKind.Warning);
                return false;
            }
            if (MemberId == null && parsed > 0)
            {
                SetPointsMessage("Chỉ thành viên hợp lệ mới được sử dụng điểm.", ContextMessageKind.Error);
                return false;
            }
            if (parsed > AvailablePoints)
            {
                SetPointsMessage($"Số dư hiện tại chỉ có {AvailablePoints:N0} điểm.", ContextMessageKind.Warning);
                return false;
            }

            int maxAllowed = GetMaxPointsAllowed();
            if (HasCurrentQuote && parsed > maxAllowed)
            {
                SetPointsMessage(
                    $"Đơn hàng này chỉ có thể sử dụng tối đa {maxAllowed:N0} điểm để đảm bảo số tiền thanh toán lớn hơn 0 đ.",
                    ContextMessageKind.Warning);
                return false;
            }

            _pointsUsed = parsed;
            SetPointsMessage(string.Empty, ContextMessageKind.None);
            return true;
        }

        /// <summary>[MEMBER-01] Nút Bỏ qua chỉ khả dụng khi lookup thất bại.</summary>
        private bool CanSkip()
        {
            return !IsLoading && (_lookupState == MemberLookupState.NotFound || _lookupState == MemberLookupState.Failed);
        }

        /// <summary>[MEMBER-01] User chủ động chọn bỏ qua — set Skipped để mở khóa Confirm với MemberId = null.</summary>
        private void ExecuteSkipMember()
        {
            if (!CanSkip()) return;
            MemberId = null;
            AvailablePoints = 0;
            PointsUsed = 0;
            LookupState = MemberLookupState.Skipped;
            SetMemberMessage(
                "Đã bỏ qua thành viên. Đơn hàng sẽ được xử lý với tài khoản khách.",
                ContextMessageKind.Information);
            SetPointsMessage(string.Empty, ContextMessageKind.None);
            InvalidateQuoteDisplay();
        }

        private void ExecuteBack()
        {
            if (IsLoading) return;
            _navigationService.GoBack();
        }

        public override void Initialize(object parameter)
        {
            base.Initialize(parameter);
            _pointsPreviewDelay?.Cancel();
            _pointsPreviewDelay = null;
            _phoneCheckVersion++;
            // [MEMBER-01] Reset về Idle khi vào trang mới
            LookupState = MemberLookupState.Idle;
            PhoneNumber = "";
            VoucherCode = "";
            PointsUsed = 0;
            _acceptedQuote = null;
            _isQuoteCurrent = false;
            SetMemberMessage(string.Empty, ContextMessageKind.None);
            SetPointsMessage(string.Empty, ContextMessageKind.None);
            SetVoucherMessage(string.Empty, ContextMessageKind.None);
            SetCheckoutMessage(string.Empty, ContextMessageKind.None);
            OnPropertyChanged(nameof(SubTotal));
            OnPropertyChanged(nameof(Discount));
            OnPropertyChanged(nameof(TotalAmount));
            System.Windows.Input.CommandManager.InvalidateRequerySuggested();
            _ = RefreshPreviewAsync(includeDraftVoucher: false);
        }

        private async void ExecuteConfirm()
        {
            // FE-14 & FE-19: Guard clause chặn khi đang tạo đơn hoặc đang tra cứu SĐT
            if (IsLoading || !_cartService.Items.Any()) return;
            bool memberIsValid = ValidateMemberForConfirm();
            bool pointsAreValid = ValidatePointsForConfirm();
            if (!memberIsValid || !pointsAreValid) return;

            int confirmVersion = _previewVersion;
            var confirmCart = _cartService.Items
                .Select(item => (item.Book.BookId, item.Quantity))
                .ToArray();

            await RefreshPreviewAsync(includeDraftVoucher: true);
            bool cartUnchanged = confirmCart.SequenceEqual(
                _cartService.Items.Select(item => (item.Book.BookId, item.Quantity)));
            if (confirmVersion != _previewVersion || !cartUnchanged || !HasCurrentQuote || _acceptedQuote == null)
            {
                if (string.IsNullOrWhiteSpace(PointsValidationMessage)
                    && string.IsNullOrWhiteSpace(VoucherValidationMessage)
                    && string.IsNullOrWhiteSpace(CheckoutErrorMessage))
                {
                    SetCheckoutMessage(
                        "Báo giá chưa hợp lệ. Vui lòng kiểm tra lại voucher và điểm sử dụng.",
                        ContextMessageKind.Error);
                }
                return;
            }

            IsLoading = true;
            System.Windows.Input.CommandManager.InvalidateRequerySuggested();

            try
            {
                var request = new CheckoutRequestDto
                {
                    MemberId = this.MemberId,
                    PointsToUse = this.PointsUsed,
                    VoucherCode = string.IsNullOrWhiteSpace(VoucherCode) ? null : VoucherCode,
                    AcceptedQuoteToken = _acceptedQuote?.QuoteToken,
                    Items = _cartService.Items.Select(x => new CheckoutItemDto 
                    { 
                        BookId = x.Book.BookId, 
                        Quantity = x.Quantity 
                    }).ToList()
                };

                var response = await _api.CheckoutAsync(request);

                if (response != null && response.Success && response.Data != null)
                {
                    if (response.Data.TotalAmount <= 0)
                    {
                        SetCheckoutMessage(
                            "Số tiền thanh toán không hợp lệ. Vui lòng kiểm tra lại giỏ hàng hoặc liên hệ nhân viên.",
                            ContextMessageKind.Error);
                        System.Diagnostics.Debug.WriteLine($"[Checkout Zero-Payable Guard] Blocked navigation. OrderId={response.Data.OrderId}, TotalAmount={response.Data.TotalAmount}");
                        return;
                    }

                    _navigationService.Navigate<CheckoutPage>(new CheckoutParameter 
                    { 
                        TotalAmount = response.Data.TotalAmount,
                        DiscountAmount = response.Data.DiscountAmount,
                        PointsUsedAmount = response.Data.PointsUsedAmount,
                        PointsUsed = PointsUsed,
                        MemberId = this.MemberId,
                        OrderId = response.Data.OrderId,
                        OrderCode = response.Data.OrderCode,
                        SepayQrCodeUrl = response.Data.SepayQrCodeUrl,
                        SubTotal = response.Data.SubTotal,
                        PromotionId = response.Data.PromotionId,
                        PromotionName = response.Data.PromotionName,
                        PromotionType = response.Data.PromotionType,
                        AppliedPromotions = response.Data.AppliedPromotions,
                        Items = response.Data.Items ?? new()
                    });
                }
                else
                {
                    SetCheckoutMessage(
                        response?.Message ?? "Thanh toán thất bại. Vui lòng thử lại.",
                        ContextMessageKind.Error);
                }
            }
            catch (Exception ex)
            {
                SetCheckoutMessage(
                    "Không thể kết nối đến máy chủ thanh toán. Vui lòng thử lại sau giây lát.",
                    ContextMessageKind.Error);
                System.Diagnostics.Debug.WriteLine($"[Checkout Error] {ex}");
            }
            finally
            {
                IsLoading = false;
                System.Windows.Input.CommandManager.InvalidateRequerySuggested();
            }
        }

        private async void ExecutePreviewPromotion()
        {
            await RefreshPreviewAsync(includeDraftVoucher: true);
        }

        private async void ExecuteRemoveVoucher()
        {
            if (IsLoading || !HasVoucherCode) return;
            VoucherCode = string.Empty;
            await RefreshPreviewAsync(includeDraftVoucher: false);
        }

        private async Task RefreshPreviewAsync(bool includeDraftVoucher)
        {
            if (IsLoading || !_cartService.Items.Any()) return;
            int previewVersion = _previewVersion;
            IsLoading = true;
            SetCheckoutMessage(string.Empty, ContextMessageKind.None);
            try
            {
                var response = await _api.PreviewCheckoutAsync(new CheckoutPreviewRequestDto
                {
                    MemberId = MemberId,
                    PointsToUse = PointsUsed,
                    VoucherCode = includeDraftVoucher && !string.IsNullOrWhiteSpace(VoucherCode) ? VoucherCode : null,
                    Items = _cartService.Items.Select(x => new CheckoutItemDto { BookId = x.Book.BookId, Quantity = x.Quantity }).ToList()
                });
                if (previewVersion != _previewVersion) return;

                if (response?.Success == true && response.Data != null)
                {
                    if (TryAutoClampPoints(response.Data)) return;

                    _acceptedQuote = response.Data;
                    _isQuoteCurrent = _acceptedQuote.CheckoutEligible;

                    if (_acceptedQuote.VoucherValidation.Requested)
                    {
                        if (_acceptedQuote.VoucherValidation.IsValid)
                        {
                            SetVoucherMessage(
                                _acceptedQuote.VoucherValidation.Message ?? "Voucher hợp lệ.",
                                ContextMessageKind.Success);
                        }
                        else
                        {
                            SetVoucherMessage(
                                _acceptedQuote.VoucherValidation.Message ?? "Voucher không hợp lệ.",
                                ContextMessageKind.Error);
                        }
                    }
                    else if (!_acceptedQuote.VoucherAllowed)
                    {
                        SetVoucherMessage(
                            _acceptedQuote.VoucherBlockReason ?? "Voucher hiện không thể kết hợp với ưu đãi của đơn hàng.",
                            ContextMessageKind.Warning);
                    }
                    else if (string.IsNullOrWhiteSpace(VoucherCode))
                    {
                        SetVoucherMessage(string.Empty, ContextMessageKind.None);
                    }

                    var pointsMessages = _acceptedQuote.ValidationMessages.Where(IsPointsMessage).ToList();
                    var voucherMessages = _acceptedQuote.ValidationMessages.Where(IsVoucherMessage).ToList();
                    var checkoutMessages = _acceptedQuote.ValidationMessages
                        .Where(message => !IsPointsMessage(message) && !IsVoucherMessage(message))
                        .ToList();

                    if (pointsMessages.Count > 0)
                        SetPointsMessage(string.Join(" ", pointsMessages), GetValidationKind(pointsMessages));
                    else if (_acceptedQuote.CheckoutEligible)
                        SetPointsMessage(string.Empty, ContextMessageKind.None);

                    if (voucherMessages.Count > 0 && !_acceptedQuote.VoucherValidation.Requested)
                        SetVoucherMessage(string.Join(" ", voucherMessages), ContextMessageKind.Error);

                    if (checkoutMessages.Count > 0)
                        SetCheckoutMessage(string.Join(" ", checkoutMessages), ContextMessageKind.Error);
                    else if (!_acceptedQuote.CheckoutEligible
                             && pointsMessages.Count == 0
                             && voucherMessages.Count == 0)
                        SetCheckoutMessage("Báo giá hiện tại chưa hợp lệ.", ContextMessageKind.Error);

                    RaiseQuoteProperties();
                }
                else
                {
                    _isQuoteCurrent = false;
                    var message = response?.Message ?? "Không thể cập nhật tổng thanh toán.";
                    if (IsPointsMessage(message))
                        SetPointsMessage(message, ContextMessageKind.Error);
                    else if (IsVoucherMessage(message))
                        SetVoucherMessage(message, ContextMessageKind.Error);
                    else
                        SetCheckoutMessage(message, ContextMessageKind.Error);
                    RaiseQuoteProperties();
                }
            }
            catch
            {
                _isQuoteCurrent = false;
                SetCheckoutMessage(
                    "Không thể kết nối máy chủ để cập nhật tổng thanh toán.",
                    ContextMessageKind.Error);
                RaiseQuoteProperties();
            }
            finally { IsLoading = false; CommandManager.InvalidateRequerySuggested(); }
        }

        private void RaiseQuoteProperties()
        {
            OnPropertyChanged(nameof(HasCurrentQuote));
            OnPropertyChanged(nameof(ProductDiscountAmount)); OnPropertyChanged(nameof(OrderDiscountAmount));
            OnPropertyChanged(nameof(VoucherDiscountAmount)); OnPropertyChanged(nameof(PointsDiscountAmount));
            OnPropertyChanged(nameof(PromotionDiscountAmount)); OnPropertyChanged(nameof(TotalSavings));
            OnPropertyChanged(nameof(MaxPointsAllowed)); OnPropertyChanged(nameof(VoucherAllowed));
            OnPropertyChanged(nameof(ProductDiscountText)); OnPropertyChanged(nameof(OrderDiscountText));
            OnPropertyChanged(nameof(VoucherDiscountText)); OnPropertyChanged(nameof(PointsDiscountText));
            OnPropertyChanged(nameof(TotalSavingsText)); OnPropertyChanged(nameof(TotalAmountText));
            OnPropertyChanged(nameof(Discount)); OnPropertyChanged(nameof(TotalAmount));
        }

        private async void ExecuteUseMaxPoints()
        {
            if (IsLoading) return;

            if (IsCheckingMember)
            {
                SetMemberMessage(
                    "Đang kiểm tra thông tin thành viên, vui lòng đợi trong giây lát...",
                    ContextMessageKind.Information);
                return;
            }

            if (MemberId == null)
            {
                if (IsBlocking(PointsValidationMessageKind)) return;
                SetPointsMessage(
                    "Khách vãng lai không có điểm thành viên để sử dụng.",
                    ContextMessageKind.Information);
                return;
            }

            if (AvailablePoints <= 0)
            {
                if (IsBlocking(PointsValidationMessageKind)) return;
                SetPointsMessage("Số dư điểm khả dụng hiện tại là 0.", ContextMessageKind.Information);
                return;
            }

            if (!HasCurrentQuote)
            {
                await RefreshPreviewAsync(includeDraftVoucher: false);
                if (!HasCurrentQuote) return;
            }

            // FE-12: Chỉ dùng giới hạn đã được Backend xác nhận cho quote hiện tại.
            int maxPointsAllowed = GetConfirmedMaxPoints(_acceptedQuote!);
            
            SetPointsInputValue(maxPointsAllowed, showZero: true);
            SetPointsMessage($"Đã chọn tối đa {PointsUsed:N0} điểm.", ContextMessageKind.Success);
            SetCheckoutMessage(string.Empty, ContextMessageKind.None);
            InvalidateQuoteDisplay();
            SchedulePointsPreviewRefresh();
        }
    }

    public class CheckoutParameter
    {
        public decimal TotalAmount { get; set; }
        public decimal DiscountAmount { get; set; }
        public decimal PointsUsedAmount { get; set; }
        public int PointsUsed { get; set; }
        public int? MemberId { get; set; }
        public int OrderId { get; set; }
        public string OrderCode { get; set; } = string.Empty;
        public string SepayQrCodeUrl { get; set; } = string.Empty;
        public decimal SubTotal { get; set; }
        public int? PromotionId { get; set; }
        public string? PromotionName { get; set; }
        public BookKiosk.Domain.Enums.PromotionType? PromotionType { get; set; }
        public List<CheckoutItemDiscountDto> Items { get; set; } = new();
        public List<AppliedPromotionDto> AppliedPromotions { get; set; } = new();
    }
}
