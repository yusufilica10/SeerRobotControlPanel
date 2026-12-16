using SeerRobotControlPanel.Pages;

namespace SeerRobotControlPanel;

public partial class AppShell : Shell
{
    public AppShell()
    {
        InitializeComponent();

        // Ana sayfadan Shell.Current.GoToAsync(nameof(RoutesPage)) ile açılır
        Routing.RegisterRoute(nameof(RoutesPage), typeof(RoutesPage));
        Routing.RegisterRoute(nameof(RawCommandPage), typeof(RawCommandPage));
    }
}
