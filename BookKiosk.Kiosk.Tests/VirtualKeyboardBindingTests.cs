using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using BookKiosk.Kiosk.Controls;
using BookKiosk.Kiosk.Pages;
using BookKiosk.Kiosk.Services;
using BookKiosk.Kiosk.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BookKiosk.Kiosk.Tests;

public sealed class VirtualKeyboardBindingTests
{
    [Fact]
    public Task Qwerty_keys_keep_two_way_binding_after_multiple_edits()
    {
        return RunStaAsync(() =>
        {
            var source = new TextSource();
            var keyboard = new VirtualKeyboardQWERTYControl();
            BindingOperations.SetBinding(keyboard, VirtualKeyboardQWERTYControl.TargetTextProperty,
                new Binding(nameof(TextSource.Text))
                {
                    Source = source,
                    Mode = BindingMode.TwoWay,
                    UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged
                });

            Press(keyboard, "A");
            Press(keyboard, "B");
            Assert.Equal("ab", source.Text);
            Assert.NotNull(BindingOperations.GetBindingExpression(keyboard, VirtualKeyboardQWERTYControl.TargetTextProperty));

            var backspace = typeof(VirtualKeyboardQWERTYControl).GetMethod("Backspace_Click", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(backspace);
            backspace.Invoke(keyboard, [new Button(), new RoutedEventArgs()]);
            Assert.Equal("a", source.Text);

            keyboard.MaxLength = 1;
            Press(keyboard, "C");
            Assert.Equal("a", source.Text);
        });
    }

    [Fact]
    public Task Member_page_touch_keyboards_update_the_bound_fields()
    {
        return RunStaAsync(() =>
        {
            var member = new MemberViewModel(new CartService(),
                new NavigationService(new ServiceCollection().BuildServiceProvider()), null!);
            var page = new MemberPage(member);
            var phone = Assert.IsType<TextBox>(page.FindName("PhoneTextBox"));
            var points = Assert.IsType<TextBox>(page.FindName("PointsTextBox"));
            var voucher = Assert.IsType<TextBox>(page.FindName("VoucherTextBox"));
            var numpad = Assert.IsType<VirtualKeyboardControl>(page.FindName("Numpad"));
            var qwerty = Assert.IsType<VirtualKeyboardQWERTYControl>(page.FindName("VoucherKeyboard"));

            Focus(page, "NumericTextBox_GotFocus", phone);
            numpad.SetCurrentValue(VirtualKeyboardControl.TargetTextProperty, "0912345678");
            Assert.Equal("0912345678", member.PhoneNumber);
            Assert.Equal(10, numpad.MaxLength);

            Focus(page, "NumericTextBox_GotFocus", points);
            numpad.SetCurrentValue(VirtualKeyboardControl.TargetTextProperty, "0");
            Assert.Equal("0", member.PointsUsedText);
            Assert.Equal(3, numpad.MaxLength);

            Focus(page, "VoucherTextBox_GotFocus", voucher);
            Press(qwerty, "A");
            Press(qwerty, "B");
            Assert.Equal("AB", member.VoucherCode);
            var symbolClick = typeof(MemberPage).GetMethod("VoucherSymbol_Click", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(symbolClick);
            symbolClick.Invoke(page, [new Button { Tag = "-" }, new RoutedEventArgs()]);
            Assert.Equal("AB-", member.VoucherCode);
            Assert.Equal(32, qwerty.MaxLength);
        });
    }

    private static void Focus(MemberPage page, string handler, TextBox input)
    {
        var method = typeof(MemberPage).GetMethod(handler, BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(method);
        method.Invoke(page, [input, new RoutedEventArgs()]);
    }

    private static void Press(VirtualKeyboardQWERTYControl keyboard, string character)
    {
        var click = typeof(VirtualKeyboardQWERTYControl).GetMethod("Char_Click", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(click);
        click.Invoke(keyboard, [new Button { Content = character }, new RoutedEventArgs()]);
    }

    private static Task RunStaAsync(Action action)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try { action(); completion.SetResult(); }
            catch (Exception exception) { completion.SetException(exception); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return completion.Task;
    }

    private sealed class TextSource
    {
        public string Text { get; set; } = string.Empty;
    }
}
