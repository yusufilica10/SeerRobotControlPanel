using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using SeerRobotControlPanel.Models;
using SeerRobotControlPanel.Services;

namespace SeerRobotControlPanel.ViewModels;

public partial class MainViewModel
{
    [ObservableProperty] private string _telemetryState = "Bağlı değil";
    [ObservableProperty] private string _lastTelemetry = "—";
    [ObservableProperty] private string _safetyStatus = "Robot verileri bekleniyor.";
    [ObservableProperty] private string _motorStatus = "Durum bilinmiyor";
    [ObservableProperty] private string _mapProgress = "0 / 0 hedef";
    [ObservableProperty] private double _mapProgressFraction;
    [ObservableProperty] private string _mapCurrentPoint = "—";
    [ObservableProperty] private bool _hasSafetyWarning;
    [ObservableProperty] private string _areaMapStatus = "Harita yükleniyor...";

    public AreaMapDrawing MapDrawing { get; } = new();

    private async Task LoadLiveMapAsync()
    {
        try
        {
            using var input = await FileSystem.OpenAppPackageFileAsync("clean_area_02.json");
            using var doc = await JsonDocument.ParseAsync(input);
            var points = doc.RootElement.GetProperty("points");
            foreach (var p in points.EnumerateObject())
            {
                var v = p.Value;
                MapDrawing.Points[p.Name] = ((float)v.GetProperty("x").GetDouble(),
                                              (float)v.GetProperty("y").GetDouble());
            }
            foreach (var e in doc.RootElement.GetProperty("edges").EnumerateArray())
                MapDrawing.Edges.Add((e.GetProperty("from").GetString()!,e.GetProperty("to").GetString()!));
            // Görselleştirme iş akışının JSON'undaki sıralı hedeflerdir.
            using var route = await FileSystem.OpenAppPackageFileAsync("clean_area_02_route.json");
            using var plan = await JsonDocument.ParseAsync(route);
            MapDrawing.OrderedRoute = plan.RootElement.GetProperty("pointIds")
                .EnumerateArray().Select(x => x.GetString()!).ToList();
            AreaMapStatus = $"{MapDrawing.Points.Count} nokta · {MapDrawing.Edges.Count} yönlü yol · {MapDrawing.OrderedRoute.Count} rota hedefi";
            MapProgress = $"0 / {MapDrawing.OrderedRoute.Count} hedef";
            MapDrawing.Changed?.Invoke();
        }
        catch (Exception ex)
        {
            AreaMapStatus = "Harita görüntülenemedi: " + ex.Message;
        }
    }

    private void SetMapRobotPose(double x, double y)
    {
        MapDrawing.Robot = ((float)x, (float)y);
        MapDrawing.Changed?.Invoke();
    }

    private void UpdateAreaMapProgress(int index, int total, string point)
    {
        MapDrawing.CompletedCount = index;
        MapCurrentPoint = point;
        MapProgress = $"{index + 1} / {total} hedef · {point}";
        MapProgressFraction = total <= 0 ? 0 : (double)index / total;
        MapDrawing.Changed?.Invoke();
    }

    private void MarkAreaMapCompleted()
    {
        MapDrawing.CompletedCount = MapDrawing.OrderedRoute.Count;
        MapProgressFraction = 1;
        MapProgress = "Alan turu tamamlandı";
        MapDrawing.Changed?.Invoke();
    }

    private void ReadSafetyTelemetry(CleaningStatus status)
    {
        MotorStatus = $"Fırça: {OnOff(status.Brush)}  |  Emiş: {OnOff(status.Suck)}  |  Jet: {OnOff(status.JetPump)}";
    }

    // Eski script iptal bildirimleri navigasyon güvenlik hatası değildir.
    // Bildirimler görünür kalır; gerçek robot emniyetleri değiştirilmez.
    private static bool IsOldScriptCancelNotice(string alert) =>
        alert.Contains("57300", StringComparison.OrdinalIgnoreCase) &&
        alert.Contains("script cancel", StringComparison.OrdinalIgnoreCase);

    private string _areaStartBlockingReason = "";

    private void UpdateSafetyStatus(CleaningStatus status)
    {
        var notices = new List<string>();
        var blockers = new List<string>();

        if (status.CleanWater is double clean && clean <= 5)
            notices.Add($"Temiz su düşük (%{clean:F0})");
        if (status.DirtyWater is double waste && waste >= 90)
        {
            string message = $"Kirli su dolu (%{waste:F0})";
            notices.Add(message);
            blockers.Add(message);
        }
        foreach (var alert in status.Alerts)
        {
            notices.Add("Robot bildirimi: " + alert);
            // 57300 script cancel raporu temizlik scriptiyle ilgilidir; rota
            // çalıştırılmasını tek başına engellemez. Başka alarmlar engeller.
            if (!IsOldScriptCancelNotice(alert)) blockers.Add("Robot alarmı: " + alert);
        }
        _areaStartBlockingReason = string.Join(" • ", blockers);
        HasSafetyWarning = notices.Count > 0;
        SafetyStatus = (notices.Count == 0 ? "Kritik bildirim yok." : string.Join(" • ", notices)) +
            (blockers.Count == 0 ? " (MAUI alan turu engeli yok)" : "");
    }

    private async Task<bool> CheckAreaStartSafetyAsync()
    {
        try
        {
            var status = await _robot.GetCleaningStatusAsync();
            UpdateSafetyStatus(status);
            if (!string.IsNullOrWhiteSpace(_areaStartBlockingReason))
            {
                AreaTaskStatus = "Alan turu engellendi: " + _areaStartBlockingReason;
                Log(AreaTaskStatus);
                return false;
            }
            return true;
        }
        catch (Exception ex)
        {
            AreaTaskStatus = "Robot durum verisi okunamadı; tur başlatılmadı: " + ex.Message;
            Log(AreaTaskStatus);
            return false;
        }
    }

}
