using SeerRobotControlPanel.ViewModels;

namespace SeerRobotControlPanel.Pages;

public partial class RawCommandPage : ContentPage
{
    public RawCommandPage(RawCommandViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
    }
}
