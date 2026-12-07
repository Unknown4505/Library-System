using BookKiosk.Kiosk.Models;
using BookKiosk.Kiosk.Services;
using BookKiosk.Kiosk.Services.Api;
using BookKiosk.Kiosk.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BookKiosk.Kiosk.Tests;

public sealed class CartServiceQuantityRecoveryTests
{
    [Fact]
    public void Stock_decrease_notifies_once_and_minus_recovers_until_checkout_is_valid()
    {
        var service = CreateCart(quantity: 5, stock: 20);
        var row = Assert.Single(service.Items);
        var cartChangedCount = 0;
        var propertyChanges = new List<string?>();
        service.CartChanged += () => cartChangedCount++;
        row.PropertyChanged += (_, args) => propertyChanges.Add(args.PropertyName);

        service.AddItem(CreateBook(stock: 3));

        Assert.Same(row, Assert.Single(service.Items));
        Assert.Equal(5, row.Quantity);
        Assert.Equal(3, row.AvailableStock);
        Assert.True(row.IsOverstocked);
        Assert.False(service.CanCheckout);
        Assert.Equal(1, cartChangedCount);
        Assert.Contains(nameof(CartItemModel.AvailableStock), propertyChanges);
        Assert.Contains(nameof(CartItemModel.IsOverstocked), propertyChanges);

        service.DecreaseItem(row.Book.BookId);
        Assert.Equal(4, row.Quantity);
        Assert.False(service.CanCheckout);
        Assert.Equal(2, cartChangedCount);

        service.DecreaseItem(row.Book.BookId);
        Assert.Equal(3, row.Quantity);
        Assert.True(service.CanCheckout);
        Assert.Equal(3, cartChangedCount);

        service.AddItem(CreateBook(stock: 3));
        Assert.Equal(3, row.Quantity);
        Assert.Equal(3, cartChangedCount);
    }

    [Fact]
    public void Stock_and_quantity_refresh_preserve_row_identity_without_double_notification()
    {
        var service = CreateCart(quantity: 2, stock: 20);
        var row = Assert.Single(service.Items);
        var cartChangedCount = 0;
        service.CartChanged += () => cartChangedCount++;

        service.AddItem(CreateBook(stock: 5));

        Assert.Same(row, Assert.Single(service.Items));
        Assert.Equal(5, row.AvailableStock);
        Assert.Equal(3, row.Quantity);
        Assert.Equal(1, cartChangedCount);
        Assert.True(service.CanCheckout);

        Assert.True(service.SetQuantity(row.Book.BookId, 5));
        cartChangedCount = 0;

        service.AddItem(CreateBook(stock: 5));

        Assert.Same(row, Assert.Single(service.Items));
        Assert.Equal(5, row.Quantity);
        Assert.Equal(0, cartChangedCount);
    }

    [Fact]
    public void Stock_zero_can_recover_by_removing_the_existing_line()
    {
        var service = CreateCart(quantity: 1, stock: 2);
        var row = Assert.Single(service.Items);
        var cartChangedCount = 0;
        service.CartChanged += () => cartChangedCount++;

        service.AddItem(CreateBook(stock: 0));

        Assert.Equal(1, row.Quantity);
        Assert.Equal(0, row.AvailableStock);
        Assert.False(service.CanCheckout);
        Assert.Equal(1, cartChangedCount);

        service.DecreaseItem(row.Book.BookId);

        Assert.Empty(service.Items);
        Assert.False(service.CanCheckout);
        Assert.Equal(2, cartChangedCount);
    }

    [Fact]
    public async Task ViewModel_blocks_overstock_checkout_and_direct_input_can_recover()
    {
        var service = CreateCart(quantity: 5, stock: 20);
        service.AddItem(CreateBook(stock: 3));
        var dialogs = new RecordingDialogService();
        var navigation = new NavigationService(new ServiceCollection().BuildServiceProvider());
        var viewModel = new CartViewModel(service, navigation, dialogs, new MockBookKioskApiClient());

        Assert.False(viewModel.CanCheckout);
        await viewModel.CheckoutAsync();

        var blockedCheckout = Assert.Single(dialogs.Calls);
        Assert.False(blockedCheckout.IsTwoButtons);
        Assert.Contains("chỉ còn 3 cuốn", blockedCheckout.Message);

        Assert.True(await viewModel.TrySetQuantityAsync(17, "4"));
        Assert.Equal(4, Assert.Single(service.Items).Quantity);
        Assert.False(viewModel.CanCheckout);

        Assert.False(await viewModel.TrySetQuantityAsync(17, "5"));
        Assert.Equal(4, Assert.Single(service.Items).Quantity);

        Assert.True(await viewModel.TrySetQuantityAsync(17, "3"));
        Assert.True(viewModel.CanCheckout);

        await viewModel.CheckoutAsync();
        Assert.True(dialogs.Calls[^1].IsTwoButtons);
    }

    private static CartService CreateCart(int quantity, int stock)
    {
        var service = new CartService();
        service.AddItem(CreateBook(stock));
        Assert.True(service.SetQuantity(17, quantity));
        return service;
    }

    private static BookModel CreateBook(int stock)
    {
        return new BookModel
        {
            BookId = 17,
            Barcode = "9780000000017",
            Title = "Runtime quantity test",
            Author = "QA",
            SellingPrice = 50_000m,
            ImageUrl = string.Empty,
            AreaName = "A1",
            AvailableStock = stock
        };
    }

    private sealed class RecordingDialogService : IDialogService
    {
        public List<(string Message, bool IsTwoButtons)> Calls { get; } = [];

        public Task<bool> ShowDialogAsync(string message, bool isTwoButtons)
        {
            Calls.Add((message, isTwoButtons));
            return Task.FromResult(false);
        }

        public void RegisterDialogHandler(Func<string, bool, Task<bool>> handler)
        {
        }
    }
}
