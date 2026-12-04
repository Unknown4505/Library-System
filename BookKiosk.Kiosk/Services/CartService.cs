using System;
using System.Collections.ObjectModel;
using System.Linq;
using BookKiosk.Kiosk.Models;

namespace BookKiosk.Kiosk.Services
{
    public class CartService
    {
        public ObservableCollection<CartItemModel> Items { get; } = new ObservableCollection<CartItemModel>();

        public event Action CartChanged;

        public void AddItem(BookModel book)
        {
            var existingItem = Items.FirstOrDefault(i => i.Book.BookId == book.BookId);
            if (existingItem != null)
            {
                // A repeated scan/add carries the newest stock snapshot. Preserve the
                // existing cart row and quantity while refreshing its validation limit.
                existingItem.Book.AvailableStock = Math.Max(0, book.AvailableStock);
                SetQuantity(book.BookId, existingItem.Quantity + 1);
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
            if (item == null || quantity < 1 || quantity > item.Book.AvailableStock)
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
    }
}
