using System.Reflection;
using System.Threading;
using System.Windows.Controls;
using BookKiosk.Kiosk.Controls;
using BookKiosk.Kiosk.Models;
using BookKiosk.Kiosk.Services;
using BookKiosk.Kiosk.Services.Api;
using BookKiosk.Kiosk.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BookKiosk.Kiosk.Tests;

public sealed class CartViewQuantityCheckoutTests
{
    [Fact]
    public Task Invalid_quantity_lost_focus_blocks_checkout_once_then_allows_deliberate_retry()
    {
        return RunStaAsync(() =>
        {
            var cart = new CartService();
            cart.AddItem(new BookModel
            {
                BookId = 17,
                Barcode = "9780000000017",
                Title = "Runtime quantity test",
                Author = "QA",
                SellingPrice = 50_000m,
                ImageUrl = string.Empty,
                AreaName = "A1",
                AvailableStock = 10
            });
            Assert.True(cart.SetQuantity(17, 2));

            var dialogs = new RecordingDialogService();
            var viewModel = new CartViewModel(
                cart,
                new NavigationService(new ServiceCollection().BuildServiceProvider()),
                dialogs,
                new MockBookKioskApiClient());
            var view = new CartView { DataContext = viewModel };
            var editor = new TextBox
            {
                DataContext = Assert.Single(cart.Items),
                Text = string.Empty
            };
            SetPrivateField(view, "_activeQuantityTextBox", editor);

            InvokePrivate(view, "QuantityTextBox_LostKeyboardFocus", editor, null);

            var validation = Assert.Single(dialogs.Calls);
            Assert.False(validation.IsTwoButtons);
            Assert.Equal("2", editor.Text);

            InvokePrivate(view, "CheckoutButton_Click", view, null);
            Assert.Single(dialogs.Calls);

            InvokePrivate(view, "CheckoutButton_Click", view, null);
            Assert.Equal(2, dialogs.Calls.Count);
            Assert.True(dialogs.Calls[^1].IsTwoButtons);
        });
    }

    private static void InvokePrivate(object target, string methodName, params object?[] arguments)
    {
        var method = target.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(method);
        method.Invoke(target, arguments);
    }

    private static void SetPrivateField(object target, string fieldName, object value)
    {
        var field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(field);
        field.SetValue(target, value);
    }

    private static Task RunStaAsync(Action action)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                action();
                completion.SetResult();
            }
            catch (Exception exception)
            {
                completion.SetException(exception);
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return completion.Task;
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
