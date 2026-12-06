using System.Windows.Controls;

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
    }
}
