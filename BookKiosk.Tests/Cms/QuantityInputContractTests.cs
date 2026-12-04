using System;
using System.IO;
using FluentAssertions;
using Xunit;

namespace BookKiosk.Tests.Cms;

public sealed class QuantityInputContractTests
{
    private static string GetRepositoryRoot()
    {
        var candidate = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
        if (Directory.Exists(Path.Combine(candidate, "BookKiosk.CMS"))) return candidate;

        candidate = Directory.GetCurrentDirectory();
        if (Directory.Exists(Path.Combine(candidate, "BookKiosk.CMS"))) return candidate;

        throw new DirectoryNotFoundException("Không tìm thấy thư mục gốc của Library-System.");
    }

    [Fact]
    public void Pos_quantity_editor_keeps_minus_input_plus_together_and_uses_shared_validation()
    {
        var js = File.ReadAllText(Path.Combine(GetRepositoryRoot(), "BookKiosk.CMS", "wwwroot", "js", "pos.js"));

        js.Should().Contain("function setQuantity(bookId, requestedQuantity");
        js.Should().Contain("setQuantity(existing.bookId, existing.quantity + 1)");
        js.Should().Contain("existing.availableStock = latestAvailableStock");
        js.Should().Contain("setQuantity(bookId, item.quantity + delta");
        js.Should().Contain("const isRecoveryDecrease = targetQty < item.quantity");
        js.Should().Contain("targetQty > item.availableStock && !isRecoveryDecrease");
        js.Should().Contain("checkoutBtn.disabled = hasOverstockedLine");
        js.Should().Contain("function commitPendingQuantityEdits()");
        js.Should().Contain("function hasValidCheckoutState()");
        js.Should().Contain("cartItems.length > 0 && cartItems.every(item =>");
        js.Should().Contain("item.quantity <= item.availableStock");
        js.Should().Contain("if (!PosApp.CartModule.commitPendingQuantityEdits())");
        js.IndexOf("commitPendingQuantityEdits()", StringComparison.Ordinal)
            .Should().BeLessThan(js.IndexOf("const items = PosApp.CartModule.getItems()", StringComparison.Ordinal));
        js.Should().Contain("qtyInput.type = 'number'");
        js.Should().Contain("qtyInput.min = '1'");
        js.Should().Contain("qtyInput.max = item.availableStock.toString()");

        var minusIndex = js.IndexOf("qtyGroup.appendChild(btnMinus)", StringComparison.Ordinal);
        var inputIndex = js.IndexOf("qtyGroup.appendChild(qtyInput)", StringComparison.Ordinal);
        var plusIndex = js.IndexOf("qtyGroup.appendChild(btnPlus)", StringComparison.Ordinal);

        minusIndex.Should().BeGreaterThan(-1);
        inputIndex.Should().BeGreaterThan(minusIndex);
        plusIndex.Should().BeGreaterThan(inputIndex);
    }

    [Fact]
    public void Kiosk_quantity_editor_keeps_minus_input_plus_together_and_opens_numeric_keypad()
    {
        var root = GetRepositoryRoot();
        var xaml = File.ReadAllText(Path.Combine(root, "BookKiosk.Kiosk", "Controls", "CartView.xaml"));
        var service = File.ReadAllText(Path.Combine(root, "BookKiosk.Kiosk", "Services", "CartService.cs"));

        var minusIndex = xaml.IndexOf("Content=\"-\"", StringComparison.Ordinal);
        var inputIndex = xaml.IndexOf("x:Name=\"QuantityTextBox\"", StringComparison.Ordinal);
        var plusIndex = xaml.IndexOf("Content=\"+\"", StringComparison.Ordinal);

        minusIndex.Should().BeGreaterThan(-1);
        inputIndex.Should().BeGreaterThan(minusIndex);
        plusIndex.Should().BeGreaterThan(inputIndex);
        xaml.Should().Contain("x:Name=\"QuantityKeyboardPopup\"");
        xaml.Should().Contain("x:Name=\"QuantityNumpad\"");
        xaml.Should().Contain("MaxLength=\"5\"");
        xaml.Should().Contain("Click=\"CheckoutButton_Click\"");
        xaml.Should().Contain("IsEnabled=\"{Binding CanCheckout}\"");
        xaml.Should().Contain("Text=\"{Binding AvailableStock, StringFormat=Còn {0} cuốn}\"");

        var keyboard = File.ReadAllText(Path.Combine(root, "BookKiosk.Kiosk", "Controls", "VirtualKeyboardControl.xaml.cs"));
        keyboard.Should().Contain("public void ReplaceOnNextInput()");
        keyboard.Should().Contain("public int MaxLength");
        keyboard.Should().Contain("nextValue.Length > MaxLength");

        service.Should().Contain("public bool SetQuantity(int bookId, int quantity)");
        service.Should().Contain("quantity > item.AvailableStock && !isRecoveryDecrease");
        service.Should().Contain("existingItem.UpdateAvailableStock(book.AvailableStock)");
        service.Should().Contain("SetQuantity(book.BookId, existingItem.Quantity + 1)");
        service.Should().Contain("SetQuantity(bookId, existingItem.Quantity - 1)");
        service.Should().Contain("public bool CanCheckout");
        service.Should().Contain("GetFirstInvalidQuantityItem()");

        var cartItem = File.ReadAllText(Path.Combine(root, "BookKiosk.Kiosk", "Models", "CartItemModel.cs"));
        cartItem.Should().Contain("public int AvailableStock => Book.AvailableStock");
        cartItem.Should().Contain("public bool UpdateAvailableStock(int availableStock)");
        cartItem.Should().Contain("OnPropertyChanged(nameof(AvailableStock))");

        var cartView = File.ReadAllText(Path.Combine(root, "BookKiosk.Kiosk", "Controls", "CartView.xaml.cs"));
        cartView.Should().Contain("private async void CheckoutButton_Click");
        cartView.Should().Contain("await CommitTrackedQuantityAsync(_activeQuantityTextBox)");
        cartView.Should().Contain("if (_rejectedQuantityTextBox != null)");
        cartView.Should().Contain("_rejectedQuantityTextBox = null;");
        cartView.Should().Contain("_skipNextLostFocusCommit");
    }

    [Fact]
    public void Inventory_receipt_scan_and_direct_input_share_one_quantity_validator()
    {
        var view = File.ReadAllText(Path.Combine(
            GetRepositoryRoot(),
            "BookKiosk.CMS",
            "Views",
            "Inventory",
            "Create.cshtml"));

        view.Should().Contain("function setDraftItemQuantity(bookId, requestedQuantity)");
        view.Should().Contain("setDraftItemQuantity(book.bookId, existingItem.quantity + 1)");
        view.Should().Contain("onchange=\"setDraftItemQuantity(${item.bookId}, this.value)\"");
        view.Should().Contain("quantity > 99999");
        view.Should().NotContain("quantity += 1");
        view.Should().NotContain("parseInt(value)");
    }
}
