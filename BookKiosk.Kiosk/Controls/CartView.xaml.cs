using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using Microsoft.Extensions.DependencyInjection;
using BookKiosk.Kiosk.Models;
using BookKiosk.Kiosk.ViewModels;

namespace BookKiosk.Kiosk.Controls
{
    public partial class CartView : UserControl
    {
        private TextBox? _activeQuantityTextBox;
        private TextBox? _rejectedQuantityTextBox;
        private bool _isCommittingQuantity;
        private bool _skipNextLostFocusCommit;
        private bool _isCheckoutRunning;

        public CartView()
        {
            InitializeComponent();
            
            // Phân giải CartViewModel từ Service Provider để bind vào View
            if (App.AppHost != null)
            {
                DataContext = App.AppHost.Services.GetRequiredService<CartViewModel>();
            }
        }

        private void QuantityTextBox_GotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            if (sender is not TextBox textBox) return;

            _activeQuantityTextBox = textBox;
            textBox.SelectAll();
            QuantityKeyboardPopup.PlacementTarget = textBox;

            QuantityNumpad.SetBinding(
                VirtualKeyboardControl.TargetTextProperty,
                new Binding(nameof(TextBox.Text))
                {
                    Source = textBox,
                    Mode = BindingMode.TwoWay,
                    UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged
                });
            QuantityNumpad.ReplaceOnNextInput();

            QuantityKeyboardPopup.IsOpen = true;
        }

        private void QuantityTextBox_PreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            if (sender is not TextBox textBox)
            {
                e.Handled = true;
                return;
            }

            var resultingLength = textBox.Text.Length - textBox.SelectionLength + e.Text.Length;
            e.Handled = e.Text.Any(character => !char.IsDigit(character))
                || (textBox.MaxLength > 0 && resultingLength > textBox.MaxLength);
        }

        private void QuantityTextBox_Pasting(object sender, DataObjectPastingEventArgs e)
        {
            if (!e.DataObject.GetDataPresent(DataFormats.Text))
            {
                e.CancelCommand();
                return;
            }

            var pastedText = e.DataObject.GetData(DataFormats.Text) as string;
            if (string.IsNullOrWhiteSpace(pastedText) || pastedText.Any(character => !char.IsDigit(character)))
            {
                e.CancelCommand();
                return;
            }

            if (sender is TextBox textBox)
            {
                var resultingLength = textBox.Text.Length - textBox.SelectionLength + pastedText.Length;
                if (textBox.MaxLength > 0 && resultingLength > textBox.MaxLength)
                {
                    e.CancelCommand();
                }
            }
        }

        private async void QuantityTextBox_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter || sender is not TextBox textBox) return;

            e.Handled = true;
            if (await CommitTrackedQuantityAsync(textBox))
            {
                CloseQuantityEditor();
            }
        }

        private async void QuantityTextBox_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            if (_skipNextLostFocusCommit)
            {
                _skipNextLostFocusCommit = false;
                return;
            }

            if (sender is TextBox textBox)
            {
                await CommitTrackedQuantityAsync(textBox);
            }
        }

        private async void QuantityNumpad_EnterClicked(object sender, RoutedEventArgs e)
        {
            if (_activeQuantityTextBox == null) return;

            if (await CommitTrackedQuantityAsync(_activeQuantityTextBox))
            {
                CloseQuantityEditor();
            }
        }

        private void CloseQuantityEditor()
        {
            _skipNextLostFocusCommit = _activeQuantityTextBox?.IsKeyboardFocusWithin == true;
            QuantityKeyboardPopup.IsOpen = false;
            Keyboard.ClearFocus();
        }

        private async void CheckoutButton_Click(object sender, RoutedEventArgs e)
        {
            if (_isCheckoutRunning || DataContext is not CartViewModel viewModel) return;

            _isCheckoutRunning = true;
            try
            {
                // LostFocus restores the last valid quantity after a rejected
                // edit. Do not immediately confirm that older value: consume
                // this checkout attempt so the customer can review it first.
                if (_rejectedQuantityTextBox != null)
                {
                    _rejectedQuantityTextBox = null;
                    return;
                }

                if (_activeQuantityTextBox != null
                    && (QuantityKeyboardPopup.IsOpen || _activeQuantityTextBox.IsKeyboardFocusWithin))
                {
                    if (!await CommitTrackedQuantityAsync(_activeQuantityTextBox))
                    {
                        // The checkout action itself surfaced the validation
                        // error and restored the valid value. A later explicit
                        // checkout is allowed to confirm that restored value.
                        _rejectedQuantityTextBox = null;
                        return;
                    }
                    CloseQuantityEditor();
                }

                await viewModel.CheckoutAsync();
            }
            finally
            {
                _isCheckoutRunning = false;
            }
        }

        private async Task<bool> CommitTrackedQuantityAsync(TextBox textBox)
        {
            var accepted = await CommitQuantityAsync(textBox);
            if (!accepted)
            {
                _rejectedQuantityTextBox = textBox;
            }
            else if (ReferenceEquals(_rejectedQuantityTextBox, textBox))
            {
                _rejectedQuantityTextBox = null;
            }
            return accepted;
        }

        private async Task<bool> CommitQuantityAsync(TextBox textBox)
        {
            if (_isCommittingQuantity) return false;
            if (textBox.DataContext is not CartItemModel item || DataContext is not CartViewModel viewModel)
            {
                return false;
            }

            _isCommittingQuantity = true;
            try
            {
                var accepted = await viewModel.TrySetQuantityAsync(item.Book.BookId, textBox.Text);
                textBox.SetCurrentValue(TextBox.TextProperty, item.Quantity.ToString());
                textBox.SelectAll();
                return accepted;
            }
            finally
            {
                _isCommittingQuantity = false;
            }
        }
    }
}
