using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace BookKiosk.Kiosk.Models
{
    public class CartItemModel : INotifyPropertyChanged
    {
        public BookModel Book { get; set; }

        public int AvailableStock => Book.AvailableStock;
        public bool IsOverstocked => Quantity > AvailableStock;
        
        private int _quantity;
        public int Quantity 
        { 
            get => _quantity; 
            set 
            {
                if (_quantity == value) return;
                _quantity = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(TotalPrice));
                OnPropertyChanged(nameof(IsOverstocked));
            }
        }

        public decimal TotalPrice => Book.SellingPrice * Quantity;

        public bool UpdateAvailableStock(int availableStock)
        {
            var normalizedStock = Math.Max(0, availableStock);
            if (Book.AvailableStock == normalizedStock) return false;

            Book.AvailableStock = normalizedStock;
            OnPropertyChanged(nameof(AvailableStock));
            OnPropertyChanged(nameof(IsOverstocked));
            return true;
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
