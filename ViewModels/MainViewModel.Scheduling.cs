using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace SeerRobotControlPanel.ViewModels;

// Zamanlama ekranı burada; robotu sürme mantığı MainViewModel.cs içinde kalır.
public partial class MainViewModel
{
    private const string DailyEnabledKey = "area02_daily_enabled";
    private const string DailyTimeKey = "area02_daily_time";
    private CancellationTokenSource? _delayCts;
    private CancellationTokenSource? _dailyCts;

    [ObservableProperty] private string _areaDelayMinutes = "0";
    [ObservableProperty] private TimeSpan _dailyStartTime = new(14, 30, 0);
    [ObservableProperty] private bool _dailyEnabled;
    [ObservableProperty] private string _dailyInfo = "Günlük plan kapalı.";
    [ObservableProperty] private string _delayInfo = "Gecikmeli başlatma kapalı.";

    private void InitializeAreaSchedule()
    {
        // Uygulama yeniden açılırsa günlük seçim korunur, ama arka planda servis değildir.
        try
        {
            var saved = Preferences.Default.Get(DailyTimeKey, "14:30");
            if (TimeSpan.TryParseExact(saved, @"hh\:mm", CultureInfo.InvariantCulture, out var time))
                DailyStartTime = time;
            if (Preferences.Default.Get(DailyEnabledKey, false))
            {
                DailyEnabled = true;
                StartDailyLoop();
            }
        }
        catch (Exception ex) { Log("Günlük plan okunamadı: " + ex.Message); }
    }

    [RelayCommand]
    private async Task StartAreaAfterDelayAsync()
    {
        if (!IsConnected) { DelayInfo = "Önce robota bağlan."; return; }
        if (_delayCts is not null || _areaCts is not null) { DelayInfo = "Bir bekleme veya alan turu zaten devam ediyor."; return; }
        if (!int.TryParse(AreaDelayMinutes, out int minutes) || minutes < 0 || minutes > 10080)
        {
            DelayInfo = "0 ile 10080 arasında dakika gir.";
            return;
        }
        _delayCts = new CancellationTokenSource();
        var cts = _delayCts;
        try
        {
            var target = DateTime.Now.AddMinutes(minutes);
            DelayInfo = minutes == 0 ? "Alan turu başlatılıyor..." : $"Alan turu {target:dd.MM HH:mm} için beklenecek.";
            if (minutes > 0) await Task.Delay(TimeSpan.FromMinutes(minutes), cts.Token);
            cts.Token.ThrowIfCancellationRequested();
            if (!IsConnected || _areaCts is not null) { DelayInfo = "Robot bağlı değil veya tur devam ediyor; başlatılmadı."; return; }
            DelayInfo = "Bekleme tamamlandı; alan turu başlıyor.";
            await StartAreaCleaningAsync();
        }
        catch (OperationCanceledException) { DelayInfo = "Bekleme iptal edildi."; }
        catch (Exception ex) { DelayInfo = "Bekleme hatası: " + ex.Message; Log(DelayInfo); }
        finally { if (ReferenceEquals(_delayCts, cts)) _delayCts = null; cts.Dispose(); }
    }

    private void CancelAreaDelay() => _delayCts?.Cancel();

    [RelayCommand]
    private void ToggleDailySchedule()
    {
        if (DailyEnabled)
        {
            DailyEnabled = false;
            Preferences.Default.Set(DailyEnabledKey, false);
            _dailyCts?.Cancel();
            DailyInfo = "Günlük plan kapatıldı.";
            return;
        }
        if (DailyStartTime < TimeSpan.Zero || DailyStartTime >= TimeSpan.FromDays(1))
        {
            DailyInfo = "Geçerli saat seç (00:00–23:59)."; return;
        }
        DailyEnabled = true;
        Preferences.Default.Set(DailyEnabledKey, true);
        Preferences.Default.Set(DailyTimeKey, DailyStartTime.ToString(@"hh\:mm", CultureInfo.InvariantCulture));
        StartDailyLoop();
    }

    partial void OnDailyStartTimeChanged(TimeSpan value)
    {
        if (value < TimeSpan.Zero || value >= TimeSpan.FromDays(1)) return;
        if (DailyEnabled)
        {
            Preferences.Default.Set(DailyTimeKey, value.ToString(@"hh\:mm", CultureInfo.InvariantCulture));
            _dailyCts?.Cancel();
            StartDailyLoop();
        }
    }

    private void StartDailyLoop()
    {
        _dailyCts?.Cancel();
        var cts = new CancellationTokenSource();
        _dailyCts = cts;
        _ = RunDailyLoopAsync(cts);
    }

    private async Task RunDailyLoopAsync(CancellationTokenSource cts)
    {
        try
        {
            while (!cts.IsCancellationRequested && DailyEnabled)
            {
                var now = DateTime.Now;
                var next = now.Date.Add(DailyStartTime);
                if (next <= now) next = next.AddDays(1);
                for (int day = 0; day < 7 && !IsTodayEnabled(next.DayOfWeek); day++) next = next.AddDays(1);
                if (!IsTodayEnabled(next.DayOfWeek)) { DailyInfo = "Haftalık planda hiçbir gün seçili değil."; break; }
                DailyInfo = $"Her gün {DailyStartTime.ToString(@"hh\:mm", CultureInfo.InvariantCulture)} • sıradaki: {next:dd.MM.yyyy HH:mm}";
                await Task.Delay(next - DateTime.Now, cts.Token);
                cts.Token.ThrowIfCancellationRequested();
                if (!IsConnected || _areaCts is not null || _delayCts is not null)
                {
                    DailyInfo = "Plan saati geldi; bağlantı yok veya başka tur var. Bugün atlandı.";
                    Log(DailyInfo);
                }
                else
                {
                    DailyInfo = "Plan saati geldi; alan turu başlatılıyor.";
                    await StartAreaCleaningAsync();
                }
                // Bir sonraki güne geç; aynı dakika içinde tekrar başlatma.
                await Task.Delay(TimeSpan.FromSeconds(1), cts.Token);
            }
        }
        catch (OperationCanceledException) { /* plan kapatıldı veya saat değiştirildi */ }
        catch (Exception ex) { DailyInfo = "Plan hatası: " + ex.Message; Log(DailyInfo); }
        finally { if (ReferenceEquals(_dailyCts, cts)) _dailyCts = null; cts.Dispose(); }
    }
}
