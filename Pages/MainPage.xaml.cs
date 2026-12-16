using SeerRobotControlPanel.ViewModels;

namespace SeerRobotControlPanel.Pages;

public partial class MainPage : ContentPage
{
    private readonly (ScrollView Section, Button MenuButton)[] _sections;

    public MainPage(MainViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
        _sections =
        [
            (HomeSection, HomeButton),
            (ConnectionSection, ConnectionButton),
            (CleaningSection, CleaningButton),
            (ScheduleSection, ScheduleButton),
            (MotionSection, MotionButton),
            (ServiceSection, ServiceButton)
        ];
        ShowSection(0);
        LiveMapView.Drawable = viewModel.MapDrawing;
        viewModel.MapDrawing.Changed = () =>
            Microsoft.Maui.ApplicationModel.MainThread.BeginInvokeOnMainThread(() => LiveMapView.Invalidate());
    }

    private void OnSectionClicked(object? sender, EventArgs e)
    {
        if (sender is Button { CommandParameter: string section } &&
            int.TryParse(section, out int index) && index >= 0 && index < _sections.Length)
            ShowSection(index);
    }

    private void ShowSection(int index)
    {
        for (int i = 0; i < _sections.Length; i++)
        {
            bool selected = i == index;
            var (section, menuButton) = _sections[i];
            section.IsVisible = selected;
            menuButton.BackgroundColor = selected ? Color.FromArgb("#DDEFE8") : Colors.Transparent;
        }

        if (index == 2)
            LiveMapView.Invalidate();
    }

    private void OnWorkspaceSizeChanged(object? sender, EventArgs e)
    {
        if (sender is not Grid layout || NavigationMenu is null || SectionHost is null) return;
        bool narrow = layout.Width < 680;
        if (narrow == (NavigationMenu.Direction == Microsoft.Maui.Layouts.FlexDirection.Row)) return;

        layout.ColumnDefinitions[0].Width = narrow ? 0 : 184;
        layout.RowDefinitions[0].Height = narrow ? GridLength.Auto : GridLength.Star;
        layout.RowDefinitions[1].Height = narrow ? GridLength.Star : 0;
        Grid.SetColumn(NavigationScroll, narrow ? 1 : 0);
        Grid.SetRow(SectionHost, narrow ? 1 : 0);
        NavigationMenu.Direction = narrow ? Microsoft.Maui.Layouts.FlexDirection.Row : Microsoft.Maui.Layouts.FlexDirection.Column;
        NavigationScroll.Orientation = narrow ? ScrollOrientation.Horizontal : ScrollOrientation.Vertical;
    }

    private void OnPairSizeChanged(object? sender, EventArgs e)
    {
        if (sender is not Grid grid || grid.Children.Count != 2) return;
        bool wide = grid.Width >= 820;
        var secondCard = grid.Children[1];
        if (wide == (grid.GetColumn(secondCard) == 1)) return;

        if (wide)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
        }

        grid.SetRow(secondCard, wide ? 0 : 1);
        grid.SetColumn(secondCard, wide ? 1 : 0);
        grid.RowSpacing = wide ? 0 : 14;
        if (!wide)
            grid.ColumnDefinitions.Clear();
    }
}
