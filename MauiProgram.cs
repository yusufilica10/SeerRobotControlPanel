using Microsoft.Extensions.Logging;
using SeerRobotControlPanel.Services;
using SeerRobotControlPanel.ViewModels;
using SeerRobotControlPanel.Pages;

namespace SeerRobotControlPanel;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
            });

        // Servis, ViewModel ve sayfa: tek örnek, yapıcıdan otomatik enjekte edilir
        builder.Services.AddSingleton<RobotService>();
        builder.Services.AddSingleton<RouteStore>();
        builder.Services.AddSingleton<RouteRunner>();
        builder.Services.AddSingleton<CleaningService>();

        builder.Services.AddSingleton<MainViewModel>();
        builder.Services.AddSingleton<RoutesViewModel>();
        builder.Services.AddSingleton<CleaningViewModel>();
        builder.Services.AddSingleton<RawCommandViewModel>();

        builder.Services.AddTransient<MainPage>();
        builder.Services.AddTransient<RoutesPage>();
        builder.Services.AddTransient<RawCommandPage>();

#if DEBUG
        builder.Logging.AddDebug();
#endif

        return builder.Build();
    }
}
