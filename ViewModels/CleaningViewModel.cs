using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SeerRobotControlPanel.Models;
using SeerRobotControlPanel.Services;

namespace SeerRobotControlPanel.ViewModels;

/// <summary>Temizlik ayarları (güç seviyeleri) ve temizlik komutları.</summary>
public partial class CleaningViewModel : ObservableObject
{
    private readonly CleaningService _cleaning;

    public CleaningViewModel(CleaningService cleaning) => _cleaning = cleaning;

    /// <summary>Ana sayfa, mesajları Kayıt kartına yazmak için bunu bağlar.</summary>
    public Action<string>? Logger { get; set; }

    // =====================  Seviyeler  =====================

    [ObservableProperty] private double _brushPower = 67;      // fırça gücü, 0-100
    [ObservableProperty] private double _suckPower = 50;       // emme gücü, 0-100
    [ObservableProperty] private double _jetPower = 20;        // su (jet) gücü, 0-100
    [ObservableProperty] private double _pushRodLength = 67;   // fırça yüksekliği, 44-80
    [ObservableProperty] private bool _autoAdjust = true;      // hıza göre otomatik güç

    [ObservableProperty] private string _statusText = "Hazır";

    public CleaningLevels CurrentLevels => new(
        (int)Math.Round(BrushPower),
        (int)Math.Round(SuckPower),
        (int)Math.Round(JetPower),
        (int)Math.Round(PushRodLength),
        AutoAdjust);

    // Hazır ayarlar: scriptin hıza göre kullandığı üç kademe (yavaş / normal / hızlı)
    [RelayCommand] private void PresetLight() => ApplyPreset(brush: 50, suck: 40, jet: 10);
    [RelayCommand] private void PresetStandard() => ApplyPreset(brush: 67, suck: 50, jet: 20);
    [RelayCommand] private void PresetHeavy() => ApplyPreset(brush: 67, suck: 70, jet: 50);

    private void ApplyPreset(int brush, int suck, int jet)
    {
        BrushPower = brush;
        SuckPower = suck;
        JetPower = jet;
    }

    // Sadece motorların kapalı olduğu telemetriden doğrulandıktan sonra çağrılır.
    public void ZeroPowersAfterConfirmedStop()
    {
        BrushPower = 0;
        JetPower = 0;
        SuckPower = 0;
    }

    // =====================  Komutlar  =====================

    [RelayCommand]
    private Task StartWashAsync() => RunAsync(() => _cleaning.StartWashAsync(CurrentLevels, Report));

    // Bitirme her zaman basılabilsin (önceki komut takılsa bile)
    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task EndWashAsync() => RunAsync(() => _cleaning.EndWashAsync(CurrentLevels, Report));

    [RelayCommand]
    private Task DustStartAsync() => RunAsync(() => _cleaning.DustStartAsync(CurrentLevels, Report));

    [RelayCommand]
    private Task DustEndAsync() => RunAsync(() => _cleaning.DustEndAsync(CurrentLevels, Report));

    [RelayCommand]
    private Task AddWaterAsync() => RunAsync(() => _cleaning.AddWaterAsync(CurrentLevels, Report));

    private async Task RunAsync(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            Report($"HATA: {ex.Message}");
        }
    }

    private void Report(string message)
    {
        StatusText = message;
        Logger?.Invoke(message);
    }
}
