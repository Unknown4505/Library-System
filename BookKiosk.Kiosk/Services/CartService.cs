using System;
using System.Collections.ObjectModel;
using System.Linq;
using BookKiosk.Kiosk.Models;

namespace BookKiosk.Kiosk.Services
{
    public class CartService
    {
        public ObservableCollection<CartItemModel> Items { get; } = new ObservableCollection<CartItemModel>();

        public event Action? CartChanged;

        public bool CanCheckout => Items.Count > 0 && Items.All(IsQuantityWithinStock);

        public void AddItem(BookModel book)
        {
            var existingItem = Items.FirstOrDefault(i => i.Book.BookId == book.BookId);
            if (existingItem != null)
            {
                // A repeated scan/add carries the newest stock snapshot. Preserve the
                // existing cart row and quantity while refreshing its validation limit.
                var stockChanged = existingItem.UpdateAvailableStock(book.AvailableStock);
                var quantityAccepted = SetQuantity(book.BookId, existingItem.Quantity + 1);

                // SetQuantity raises CartChanged when quantity changes. A rejected
                // increment still needs exactly one notification when stock changed.
                if (stockChanged && !quantityAccepted)
                {
                    CartChanged?.Invoke();
                }
                return;
            }

            if (book.AvailableStock > 0)
            {
                Items.Add(new CartItemModel { Book = book, Quantity = 1 });
                CartChanged?.Invoke();
            }
        }

        public void DecreaseItem(int bookId)
        {
            var existingItem = Items.FirstOrDefault(i => i.Book.BookId == bookId);
            if (existingItem != null)
            {
                if (existingItem.Quantity > 1)
                {
                    SetQuantity(bookId, existingItem.Quantity - 1);
                }
                else
                {
                    RemoveItem(bookId);
                }
            }
        }

        public bool SetQuantity(int bookId, int quantity)
        {
            var item = Items.FirstOrDefault(i => i.Book.BookId == bookId);
            if (item == null || quantity < 1)
            {
                return false;
            }

            // If a stock refresh leaves a cart line overstocked, users must be able
            // to recover one step at a time. Unchanged or increased overstock values
            // remain invalid so checkout cannot silently accept stale quantities.
            var isRecoveryDecrease = quantity < item.Quantity;
            if (quantity > item.AvailableStock && !isRecoveryDecrease)
            {
                return false;
            }

            if (item.Quantity != quantity)
            {
                item.Quantity = quantity;
                CartChanged?.Invoke();
            }

            return true;
        }

        public CartItemModel? GetFirstInvalidQuantityItem()
        {
            return Items.FirstOrDefault(item => !IsQuantityWithinStock(item));
        }

        public void RemoveItem(int bookId)
        {
            var item = Items.FirstOrDefault(i => i.Book.BookId == bookId);
            if (item != null)
            {
                Items.Remove(item);
                CartChanged?.Invoke();
            }
        }

        public void ClearCart()
        {
            Items.Clear();
            CartChanged?.Invoke();
        }

        public decimal GetTotalAmount()
        {
            return Items.Sum(i => i.TotalPrice);
        }

        private static bool IsQuantityWithinStock(CartItemModel item)
        {
            return item.Quantity >= 1 && item.Quantity <= item.AvailableStock;
        }
    }
}
