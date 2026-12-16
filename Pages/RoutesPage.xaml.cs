using SeerRobotControlPanel.ViewModels;

namespace SeerRobotControlPanel.Pages;

public partial class RoutesPage : ContentPage
{
    private readonly RoutesViewModel _viewModel;

    public RoutesPage(RoutesViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
    }

    // Kayıtlı rotalar sayfa ilk açıldığında diskten yüklenir
    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await _viewModel.LoadAsync();
    }
}
