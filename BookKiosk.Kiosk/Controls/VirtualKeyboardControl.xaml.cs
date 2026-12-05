using System.Windows;
using System.Windows.Controls;

namespace BookKiosk.Kiosk.Controls
{
    public partial class VirtualKeyboardControl : UserControl
    {
        private bool _replaceOnNextInput;

        // Dependency Property for TargetText allowing two-way binding with ViewModels
        public static readonly DependencyProperty TargetTextProperty =
            DependencyProperty.Register(
                nameof(TargetText),
                typeof(string),
                typeof(VirtualKeyboardControl),
                new FrameworkPropertyMetadata(string.Empty, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));

        public string TargetText
        {
            get => (string)GetValue(TargetTextProperty);
            set => SetValue(TargetTextProperty, value);
        }

        public static readonly DependencyProperty MaxLengthProperty =
            DependencyProperty.Register(
                nameof(MaxLength),
                typeof(int),
                typeof(VirtualKeyboardControl),
                new PropertyMetadata(0));

        /// <summary>Maximum target length. Zero keeps the keypad unlimited.</summary>
        public int MaxLength
        {
            get => (int)GetValue(MaxLengthProperty);
            set => SetValue(MaxLengthProperty, value);
        }

        // Event for when Enter is clicked
        public static readonly RoutedEvent EnterClickedEvent = EventManager.RegisterRoutedEvent(
            nameof(EnterClicked), RoutingStrategy.Bubble, typeof(RoutedEventHandler), typeof(VirtualKeyboardControl));

        public event RoutedEventHandler EnterClicked
        {
            add { AddHandler(EnterClickedEvent, value); }
            remove { RemoveHandler(EnterClickedEvent, value); }
        }

        public VirtualKeyboardControl()
        {
            InitializeComponent();
        }

        public void ReplaceOnNextInput()
        {
            _replaceOnNextInput = true;
        }

        private void Number_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Content != null)
            {
                var digit = btn.Content.ToString() ?? string.Empty;
                var nextValue = _replaceOnNextInput ? digit : (TargetText ?? string.Empty) + digit;
                if (MaxLength > 0 && nextValue.Length > MaxLength)
                {
                    return;
                }

                SetCurrentValue(
                    TargetTextProperty,
                    nextValue);
                _replaceOnNextInput = false;
            }
        }

        private void Backspace_Click(object sender, RoutedEventArgs e)
        {
            if (_replaceOnNextInput)
            {
                SetCurrentValue(TargetTextProperty, string.Empty);
                _replaceOnNextInput = false;
                return;
            }

            if (!string.IsNullOrEmpty(TargetText))
            {
                SetCurrentValue(TargetTextProperty, TargetText.Substring(0, TargetText.Length - 1));
            }
        }

        private void Enter_Click(object sender, RoutedEventArgs e)
        {
            RaiseEvent(new RoutedEventArgs(EnterClickedEvent));
        }
    }
}
