using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;

namespace BookKiosk.Kiosk.Pages
{
    public partial class MemberPage : Page
    {
        public MemberPage()
        {
            InitializeComponent();
        }

        public MemberPage(ViewModels.MemberViewModel viewModel)
        {
            InitializeComponent();
            DataContext = viewModel;
        }

        private void NumericTextBox_GotFocus(object sender, RoutedEventArgs e)
        {
            if (sender is not TextBox textBox) return;
            VoucherKeyboardPopup.IsOpen = false;
            NumericKeyboardPopup.PlacementTarget = textBox;
            Numpad.MaxLength = textBox == PhoneTextBox ? 10 : 3;
            Numpad.SetBinding(Controls.VirtualKeyboardControl.TargetTextProperty, new Binding(
                textBox == PhoneTextBox ? nameof(ViewModels.MemberViewModel.PhoneNumber) : nameof(ViewModels.MemberViewModel.PointsUsedText))
            {
                Source = DataContext,
                Mode = BindingMode.TwoWay,
                UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged
            });
            NumericKeyboardPopup.IsOpen = true;
        }

        private void VoucherTextBox_GotFocus(object sender, RoutedEventArgs e)
        {
            NumericKeyboardPopup.IsOpen = false;
            VoucherKeyboard.SetBinding(Controls.VirtualKeyboardQWERTYControl.TargetTextProperty, new Binding(nameof(ViewModels.MemberViewModel.VoucherCode))
            {
                Source = DataContext,
                Mode = BindingMode.TwoWay,
                UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged
            });
            VoucherKeyboardPopup.PlacementTarget = VoucherTextBox;
            VoucherKeyboardPopup.IsOpen = true;
        }

        private void VoucherSymbol_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button { Tag: string symbol } && VoucherKeyboard.TargetText.Length < VoucherKeyboard.MaxLength)
                VoucherKeyboard.SetCurrentValue(Controls.VirtualKeyboardQWERTYControl.TargetTextProperty, VoucherKeyboard.TargetText + symbol);
        }

        private void Keyboard_EnterClicked(object sender, RoutedEventArgs e)
        {
            NumericKeyboardPopup.IsOpen = false;
            VoucherKeyboardPopup.IsOpen = false;
            Keyboard.ClearFocus();
        }

        private void Page_PreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (!NumericKeyboardPopup.IsOpen && !VoucherKeyboardPopup.IsOpen) return;
            if (e.OriginalSource is not DependencyObject clicked) return;
            if (IsDescendantOf(PhoneTextBox, clicked) || IsDescendantOf(PointsTextBox, clicked) ||
                IsDescendantOf(VoucherTextBox, clicked) ||
                IsDescendantOf(NumericKeyboardPopup.Child, clicked) ||
                IsDescendantOf(VoucherKeyboardPopup.Child, clicked)) return;
            NumericKeyboardPopup.IsOpen = false;
            VoucherKeyboardPopup.IsOpen = false;
            Keyboard.ClearFocus();
        }

        private static bool IsDescendantOf(DependencyObject? parent, DependencyObject child)
        {
            if (parent is null) return false;
            for (DependencyObject? current = child; current is not null;)
            {
                if (current == parent) return true;
                current = current is Visual or System.Windows.Media.Media3D.Visual3D
                    ? VisualTreeHelper.GetParent(current)
                    : LogicalTreeHelper.GetParent(current);
            }
            return false;
        }
    }
}
