using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SeerRobotControlPanel.Services;

namespace SeerRobotControlPanel.ViewModels;

public partial class MainViewModel
{
    [ObservableProperty] private int _lapCount = 1;
    [ObservableProperty] private string _selectedArea = "Clean_Area_02";
    [ObservableProperty] private string _enhancedInfo = "Alan 02 hazır. Ek alanlar yalnızca kayıtlı rotayla kullanılabilir.";
    [ObservableProperty] private string _reportInfo = "Henüz rapor alınmadı.";
    [ObservableProperty] private bool _monday = true;
    [ObservableProperty] private bool _tuesday = true;
    [ObservableProperty] private bool _wednesday = true;
    [ObservableProperty] private bool _thursday = true;
    [ObservableProperty] private bool _friday = true;
    [ObservableProperty] private bool _saturday = true;
    [ObservableProperty] private bool _sunday = true;
    [ObservableProperty] private string _navigationPauseText = "Clean_Area_02 seçili — henüz tur başlatılmadı.";
    [ObservableProperty] private bool _isAreaTourRunning;
    [ObservableProperty] private bool _isAreaTourPaused;

    private bool _tourPaused;

    partial void OnSelectedAreaChanged(string value)
    {
        NavigationPauseText = $"{value} seçildi — tur henüz başlatılmadı.";
        _ = VerifySelectedAreaAsync();
    }

    private async Task VerifySelectedAreaAsync()
    {
        try
        {
            var area = SelectedArea;
            var plan = await GetSelectedAreaPlanAsync();
            if (area == SelectedArea && !IsAreaTourRunning)
                NavigationPauseText = $"{area} rotasında {plan.PointIds.Count} hedef var.";
        }
        catch (Exception ex)
        {
            if (!IsAreaTourRunning)
                NavigationPauseText = "Seçili alan rotası yüklenemedi: " + ex.Message;
        }
    }

    public ObservableCollection<string> ApiDiagnostics { get; } = new();
    public ObservableCollection<string> AvailableAreas { get; } = new() { "Clean_Area_02" };

    private void InitializeEnhancedControls()
    {
        _robot.ApiTrace += message => Microsoft.Maui.ApplicationModel.MainThread.BeginInvokeOnMainThread(() =>
        {
            ApiDiagnostics.Insert(0, message);
            while (ApiDiagnostics.Count > 80) ApiDiagnostics.RemoveAt(ApiDiagnostics.Count - 1);
        });
        _ = VerifySelectedAreaAsync();
        LapCount = Math.Clamp(Preferences.Default.Get("tour_laps", 1), 1, 20);
        string[] names = { "monday", "tuesday", "wednesday", "thursday", "friday", "saturday", "sunday" };
        bool[] days = names.Select(n => Preferences.Default.Get("weekly_" + n, true)).ToArray();
        (Monday, Tuesday, Wednesday, Thursday, Friday, Saturday, Sunday) =
            (days[0], days[1], days[2], days[3], days[4], days[5], days[6]);
    }

    partial void OnLapCountChanged(int value)
    {
        if (value >= 1 && value <= 20) Preferences.Default.Set("tour_laps", value);
    }

    private bool IsAreaReady()
    {
        if (LapCount < 1 || LapCount > 20)
        { AreaTaskStatus = "Tur sayısı 1–20 arasında olmalı."; return false; }
        if (SelectedArea != "Clean_Area_02" && !AvailableAreas.Contains(SelectedArea))
        { AreaTaskStatus = "Seçilen alan için kayıtlı güzergâh bulunamadı."; return false; }
        return true;
    }

    private async Task<AreaRoutePlan> GetSelectedAreaPlanAsync()
    {
        if (SelectedArea == "Clean_Area_02") return await AreaRoutePlan.LoadAsync();
        throw new InvalidOperationException("Bu alan için doğrulanmış rota yüklenmedi.");
    }

    [RelayCommand]
    private async Task PauseAreaTourAsync()
    {
        if (_areaCts is null || _tourPaused) { NavigationPauseText = "Duraklatılabilecek aktif tur yok."; return; }
        try { await _robot.PauseAsync(); _tourPaused = true; IsAreaTourPaused = true; NavigationPauseText = "Alan turu duraklatıldı."; }
        catch (Exception ex) { NavigationPauseText = "Duraklatma hatası: " + ex.Message; }
    }

    [RelayCommand]
    private async Task ResumeAreaTourAsync()
    {
        if (_areaCts is null || !_tourPaused) { NavigationPauseText = "Devam ettirilecek duraklatılmış tur yok."; return; }
        try { await _robot.ResumeAsync(); _tourPaused = false; IsAreaTourPaused = false; NavigationPauseText = "Alan turu devam ediyor."; }
        catch (Exception ex) { NavigationPauseText = "Devam hatası: " + ex.Message; }
    }

    [RelayCommand]
    private void SaveWeekDays()
    {
        string[] names = { "monday", "tuesday", "wednesday", "thursday", "friday", "saturday", "sunday" };
        bool[] days = { Monday, Tuesday, Wednesday, Thursday, Friday, Saturday, Sunday };
        for (int i=0; i<names.Length; i++) Preferences.Default.Set("weekly_" + names[i], days[i]);
        EnhancedInfo = "Haftalık günler kaydedildi. Günlük saat planı açıksa seçilen günlerde çalışır.";
        _dailyCts?.Cancel();
        if (DailyEnabled) StartDailyLoop();
    }

    private bool IsTodayEnabled(DayOfWeek day) => day switch
    {
        DayOfWeek.Monday => Monday, DayOfWeek.Tuesday => Tuesday,
        DayOfWeek.Wednesday => Wednesday, DayOfWeek.Thursday => Thursday,
        DayOfWeek.Friday => Friday, DayOfWeek.Saturday => Saturday,
        _ => Sunday
    };

    private async Task SaveTourReportAsync(DateTime start, DateTime end, string area, int laps, string result)
    {
        try
        {
            var path = Path.Combine(FileSystem.AppDataDirectory, "tour_history.csv");
            if (!File.Exists(path)) await File.WriteAllTextAsync(path, "Baslangic,Bitis,Alan,PlanlananTur,Sonuc\n");
            string Safe(string v) => "\"" + v.Replace("\"", "\"\"") + "\"";
            var line = string.Join(",", Safe(start.ToString("O")), Safe(end.ToString("O")), Safe(area), laps.ToString(CultureInfo.InvariantCulture), Safe(result)) + "\n";
            await File.AppendAllTextAsync(path, line);
            ReportInfo = "Tur geçmişi kaydedildi: " + path;
        }
        catch (Exception ex) { ReportInfo = "Rapor kaydedilemedi: " + ex.Message; }
    }

    [RelayCommand]
    private async Task ExportTourReportsAsync()
    {
        var source = Path.Combine(FileSystem.AppDataDirectory, "tour_history.csv");
        if (!File.Exists(source)) { ReportInfo = "Henüz kayıtlı tur yok."; return; }
        // Kullanıcının uygulama veri klasöründe erişebileceği dışa aktarım kopyası.
        var target = Path.Combine(FileSystem.AppDataDirectory, "Seer_Temizlik_Raporu.csv");
        File.Copy(source, target, true);
        ReportInfo = "CSV hazır: " + target;
        await Share.Default.RequestAsync(new ShareFileRequest
        {
            Title = "SEER Temizlik Raporu",
            File = new ShareFile(target)
        });
    }

    [RelayCommand]
    private void ClearApiDiagnostics() => ApiDiagnostics.Clear();
}
