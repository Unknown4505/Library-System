using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using BookKiosk.Kiosk.Models;
using BookKiosk.Kiosk.Services;
using BookKiosk.Kiosk.Services.Api;
using BookKiosk.Application.DTOs.Order;

namespace BookKiosk.Kiosk.ViewModels
{
    public class CartViewModel : BaseViewModel
    {
        private readonly CartService _cartService;
        private readonly NavigationService _navigationService;
        private readonly IDialogService _dialogService;
        private readonly IBookKioskApiClient _api;
        private int _previewVersion;
        private CheckoutPreviewResponseDto? _preview;

        public ObservableCollection<CartItemModel> CartItems => _cartService.Items;
        public decimal SubTotal => _cartService.GetTotalAmount();
        public bool HasItems => CartItems.Count > 0;
        public bool CanCheckout => _cartService.CanCheckout;
        public decimal ProductDiscountAmount => _preview?.ProductDiscountAmount ?? 0m;
        public decimal OrderDiscountAmount => _preview?.OrderDiscountAmount ?? 0m;
        public decimal ProvisionalTotal => _preview?.TotalAmount ?? SubTotal;

        public ICommand IncreaseCommand { get; }
        public ICommand DecreaseCommand { get; }
        public ICommand RemoveCommand { get; }
        public ICommand CheckoutCommand { get; }

        public CartViewModel(
            CartService cartService, 
            NavigationService navigationService,
            IDialogService dialogService,
            IBookKioskApiClient api)
        {
            _cartService = cartService;
            _navigationService = navigationService;
            _dialogService = dialogService;
            _api = api;

            // Subscribe to Service events
            _cartService.CartChanged += OnCartChanged;

            // Initialize Commands
            IncreaseCommand = new RelayCommand(ExecuteIncrease);
            DecreaseCommand = new RelayCommand(ExecuteDecrease);
            RemoveCommand = new RelayCommand(ExecuteRemove);
            CheckoutCommand = new RelayCommand(_ => _ = CheckoutAsync());
        }

        private void OnCartChanged()
        {
            OnPropertyChanged(nameof(SubTotal));
            OnPropertyChanged(nameof(HasItems));
            OnPropertyChanged(nameof(CanCheckout));
            System.Windows.Input.CommandManager.InvalidateRequerySuggested();
            _ = RefreshPreviewAsync(++_previewVersion);
        }

        private async Task RefreshPreviewAsync(int version)
        {
            if (!HasItems) { _preview = null; RaisePreview(); return; }
            await Task.Delay(180);
            if (version != _previewVersion) return;
            try
            {
                var response = await _api.PreviewCheckoutAsync(new CheckoutPreviewRequestDto
                {
                    Items = CartItems.Select(x => new CheckoutItemDto { BookId = x.Book.BookId, Quantity = x.Quantity }).ToList()
                });
                if (version == _previewVersion && response?.Success == true) { _preview = response.Data; RaisePreview(); }
            }
            catch { /* Cart remains usable; checkout confirmation performs authoritative preview. */ }
        }

        private void RaisePreview()
        {
            OnPropertyChanged(nameof(ProductDiscountAmount));
            OnPropertyChanged(nameof(OrderDiscountAmount));
            OnPropertyChanged(nameof(ProvisionalTotal));
        }

        private void ExecuteIncrease(object parameter)
        {
            if (parameter is int bookId)
            {
                var book = CartItems.FirstOrDefault(i => i.Book.BookId == bookId)?.Book;
                if (book != null) _cartService.AddItem(book);
            }
        }

        private void ExecuteDecrease(object parameter)
        {
            if (parameter is int bookId)
            {
                _cartService.DecreaseItem(bookId);
            }
        }

        private void ExecuteRemove(object parameter)
        {
            if (parameter is int bookId)
            {
                _cartService.RemoveItem(bookId);
            }
        }

        public async Task<bool> TrySetQuantityAsync(int bookId, string? rawQuantity)
        {
            var item = CartItems.FirstOrDefault(i => i.Book.BookId == bookId);
            if (item == null)
            {
                return false;
            }

            if (!int.TryParse(rawQuantity, out var quantity) || quantity < 1)
            {
                await _dialogService.ShowDialogAsync("Số lượng phải là số nguyên lớn hơn hoặc bằng 1.", false);
                return false;
            }

            if (!_cartService.SetQuantity(bookId, quantity))
            {
                await _dialogService.ShowDialogAsync(
                    $"Số lượng tối đa của sách này là {item.AvailableStock} cuốn.",
                    false);
                return false;
            }

            return true;
        }

        public async Task CheckoutAsync()
        {
            if (!HasItems)
            {
                await _dialogService.ShowDialogAsync("Bạn chưa có sách để thanh toán!", false);
                return;
            }

            var invalidItem = _cartService.GetFirstInvalidQuantityItem();
            if (invalidItem != null)
            {
                await _dialogService.ShowDialogAsync(
                    $"Sách \"{invalidItem.Book.Title}\" chỉ còn {invalidItem.AvailableStock} cuốn. " +
                    "Vui lòng giảm số lượng trước khi thanh toán.",
                    false);
                return;
            }
            
            bool isConfirm = await _dialogService.ShowDialogAsync("Bạn có chắc chắn muốn thanh toán các cuốn sách này?", true);
            if (isConfirm)
            {
                _navigationService.Navigate<Pages.MemberPage>();
            }
        }
    }
}
