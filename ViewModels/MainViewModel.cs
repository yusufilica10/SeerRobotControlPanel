using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SeerRobotControlPanel.Models;
using SeerRobotControlPanel.Pages;
using SeerRobotControlPanel.Services;

namespace SeerRobotControlPanel.ViewModels;

public partial class MainViewModel : ObservableObject
{
    private const int MaxLogEntries = 100;
    private const int MaxPollFailures = 5;   // üst üste kaç başarısız okumadan sonra bağlantı kopmuş sayılsın
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(1);

    private readonly RobotService _robot;
    private CancellationTokenSource? _pollCts;

    public MainViewModel(RobotService robot, CleaningViewModel cleaning)
    {
        _robot = robot;
        Cleaning = cleaning;
        Cleaning.Logger = Log;   // temizlik mesajları Kayıt kartına da düşsün
        InitializeAreaSchedule();
        InitializeEnhancedControls();
        _ = LoadLiveMapAsync();
    }

    /// <summary>Temizlik ayarları ve komutları (sayfada Cleaning.XXX diye bağlanır).</summary>
    public CleaningViewModel Cleaning { get; }

    // =====================  Bağlantı  =====================

    [ObservableProperty] private string _ipAddress = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ConnectButtonText), nameof(StatusText))]
    private bool _isConnected;

    public string ConnectButtonText => IsConnected ? "Bağlantıyı kes" : "Bağlan";
    public string StatusText => IsConnected ? "Bağlı" : "Bağlı değil";
    [ObservableProperty] private string _connectionHint = "Başlamak için robotun IP adresini kontrol edip Bağlan düğmesine basın.";

    // =====================  Robot durumu  =====================

    [ObservableProperty] private string _batteryText = "–";
    [ObservableProperty] private double _batteryLevel;          // 0..1 (ProgressBar için)
    [ObservableProperty] private bool _isBatteryLow;
    [ObservableProperty] private string _poseX = "–";
    [ObservableProperty] private string _poseY = "–";
    [ObservableProperty] private string _poseAngle = "–";

    // Su tankları
    [ObservableProperty] private double _cleanWaterLevel;     // 0..1
    [ObservableProperty] private string _cleanWaterText = "–";
    [ObservableProperty] private bool _isCleanWaterLow;
    [ObservableProperty] private double _dirtyWaterLevel;     // 0..1
    [ObservableProperty] private string _dirtyWaterText = "–";
    [ObservableProperty] private bool _isDirtyWaterFull;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTankHint))]
    private string _tankHint = "";

    public bool HasTankHint => !string.IsNullOrEmpty(TankHint);

    private bool _tankSupported = true;

    // Script izleyici: son çalışan script ve değişiklikler
    [ObservableProperty] private string _scriptText = "–";
    private string _lastScriptSnapshot = "";
    private string _lastAlerts = "";

    // Süpürge / su (komutla son gönderilen durum)
    [ObservableProperty] private string _vacuumStateText = "Bilinmiyor";
    [ObservableProperty] private string _waterStateText = "Bilinmiyor";

    // =====================  Navigasyon  =====================

    [ObservableProperty] private string _targetId = "LM2";

    // ===================== Alanı gez (temizlik mekanizmasından bağımsız) =====================
    private CancellationTokenSource? _areaCts;
    [ObservableProperty] private string _areaTaskStatus = "Clean_Area_02 rotası kontrol edilmeyi bekliyor.";

    [RelayCommand]
    private async Task StartAreaCleaningAsync()
    {
        if (!IsConnected) { AreaTaskStatus = "Önce robota bağlan."; return; }
        if (_areaCts is not null) { AreaTaskStatus = "Alan turu zaten devam ediyor."; return; }
        if (!IsAreaReady()) return;
        AreaTaskStatus = "Alan turu doğrudan başlatılıyor (zamanlayıcı kullanılmıyor)...";
        if (!await CheckAreaStartSafetyAsync()) return;

        // Kaydedilen yol ağının tamamı bağlı değilse eksik rotayı asla çalıştırma.
        var plan = await GetSelectedAreaPlanAsync();
        if (plan.Unreachable.Count > 0)
        {
            AreaTaskStatus = $"Rota eksik: {string.Join(", ", plan.Unreachable)} ana ağa bağlı değil. RoboShop'ta yolları birleştirip harita/rota verisini güncelle.";
            Log(AreaTaskStatus);
            return;
        }

        _areaCts = new CancellationTokenSource();
        IsAreaTourRunning = true;
        IsAreaTourPaused = false;
        NavigationPauseText = $"{SelectedArea}: tur çalışıyor.";
        _tourPaused = false;
        var runStartedAt = DateTime.Now;
        string runResult = "Tamamlandı";
        bool started = false;
        try
        {
            AreaTaskStatus = $"{plan.PointIds.Count} hedef ile alan turu başlatılıyor.";
            var runner = new RouteRunner(_robot);
            started = true;
            int lapCounter = 0;
            await runner.RunAsync(new RobotRoute { Name = plan.Area, Points = plan.PointIds },
                () => ++lapCounter < LapCount,
                p => Microsoft.Maui.ApplicationModel.MainThread.BeginInvokeOnMainThread(() =>
                {
                    AreaTaskStatus = $"Tur {p.Lap}/{LapCount}: {p.Index + 1}/{p.Total} — {p.PointId}";
                    UpdateAreaMapProgress(p.Index, p.Total, p.PointId);
                }), _areaCts.Token);
            AreaTaskStatus = "Alan turu tamamlandı; temizlik güvenli şekilde sonlandırılıyor.";
            MarkAreaMapCompleted();
        }
        catch (OperationCanceledException) { runResult = "İptal"; AreaTaskStatus = "Alan turu iptal edildi."; }
        catch (Exception ex) { runResult = "Hata: " + ex.Message; AreaTaskStatus = $"Alan turu hatası: {ex.Message}"; Log(AreaTaskStatus); }
        finally
        {
            if (started) await FinishCleaningAfterAreaAsync();
            await SaveTourReportAsync(runStartedAt, DateTime.Now, plan.Area, LapCount, runResult);
            _tourPaused = false;
            IsAreaTourPaused = false;
            IsAreaTourRunning = false;
            NavigationPauseText = $"{SelectedArea} seçili — aktif tur yok. Son durum: {runResult}.";
            _areaCts.Dispose();
            _areaCts = null;
        }
    }

    [RelayCommand]
    private async Task StopAreaCleaningAsync()
    {
        CancelAreaDelay();
        if (_areaCts is null)
        {
            AreaTaskStatus = "Bekleme iptal edildi; çalışan alan turu yok.";
            return;
        }
        _areaCts.Cancel();
        _tourPaused = false;
        IsAreaTourPaused = false;
        NavigationPauseText = "Alan turu durduruluyor...";
        await ExecuteAsync("Alan turunu durdur", _robot.CancelAsync);
    }

    private async Task FinishCleaningAfterAreaAsync()
    {
        try
        {
            // Güç parametrelerini sıfırlamak tek başına motorları durdurmaz: WashEnd gönder.
            await _robot.RunCleaningScriptAsync("WashEnd", Cleaning.CurrentLevels);
            for (int i = 0; i < 20; i++)
            {
                await Task.Delay(500);
                var state = await _robot.GetCleaningStatusAsync();
                if (state.Brush == 0 && state.Suck == 0 && state.JetPump == 0)
                {
                    Cleaning.ZeroPowersAfterConfirmedStop();
                    Log("WashEnd doğrulandı; motor güç göstergeleri sıfırlandı.");
                    return;
                }
            }
            AreaTaskStatus = "UYARI: WashEnd gönderildi fakat motorların kapandığı doğrulanamadı!";
            Log(AreaTaskStatus);
        }
        catch (Exception ex)
        {
            AreaTaskStatus = "UYARI: Temizlik durdurma doğrulanamadı: " + ex.Message;
            Log(AreaTaskStatus);
        }
    }

    // =====================  Elle hareket  =====================

    [ObservableProperty] private double _distance = 0.5;   // metre
    [ObservableProperty] private double _speed = 0.2;      // m/s

    // =====================  Log  =====================

    public ObservableCollection<string> LogEntries { get; } = new();

    private void Log(string message)
    {
        LogEntries.Insert(0, $"{DateTime.Now:HH:mm:ss}  {message}");   // en yeni üstte
        while (LogEntries.Count > MaxLogEntries) LogEntries.RemoveAt(LogEntries.Count - 1);
    }

    [RelayCommand]
    private void ClearLog() => LogEntries.Clear();

    // =====================  Komutlar: bağlantı  =====================

    [RelayCommand]
    private async Task ToggleConnectionAsync()
    {
        if (IsConnected)
        {
            StopPolling();
            _robot.Disconnect();
            IsConnected = false;
            TelemetryState = "Bağlı değil";
            Log("Bağlantı kesildi.");
            ConnectionHint = "Yeniden başlamak için robota bağlanın.";
            return;
        }

        StopPolling();
        try
        {
            ConnectionHint = "Robota bağlanılıyor…";
            await _robot.ConnectAsync(IpAddress);
            IsConnected = true;
            ConnectionHint = "Alanı ve tur sayısını seçip turu başlatabilirsiniz.";
            TelemetryState = "Bağlı · veriler okunuyor";
            _tankSupported = true;
            _lastScriptSnapshot = "";
            _lastAlerts = "";
            TankHint = "";
            Log("Bağlantı başarılı.");
            StartPolling();
        }
        catch (Exception ex)
        {
            Log($"HATA (bağlantı): {ex.Message}");
            ConnectionHint = "Robotla bağlantı kurulamadı. IP adresini ve ağ bağlantısını kontrol edin.";
        }
    }

    // =====================  Rotalar sayfası  =====================

    [RelayCommand]
    private Task OpenRoutesAsync() => Shell.Current.GoToAsync(nameof(RoutesPage));

    // =====================  Gelişmiş: ham komut sayfası  =====================

    [RelayCommand]
    private Task OpenRawCommandAsync() => Shell.Current.GoToAsync(nameof(RawCommandPage));

    /// <summary>Tank alan adlarını bulmak için: ham durumu panoya kopyalar, kısaca log'a yazar.</summary>
    [RelayCommand]
    private async Task DumpRawStatusAsync()
    {
        try
        {
            string raw = await _robot.GetRawStatusAsync();
            await Microsoft.Maui.ApplicationModel.DataTransfer.Clipboard.Default.SetTextAsync(raw);
            Log($"Ham durum panoya kopyalandı ({raw.Length} karakter). Başı: {(raw.Length > 400 ? raw[..400] + "…" : raw)}");
        }
        catch (Exception ex)
        {
            Log($"HATA (ham durum): {ex.Message}");
        }
    }

    // =====================  Komutlar: navigasyon  =====================

    [RelayCommand] private Task GoToAsync() => ExecuteAsync("Noktaya git", () => _robot.GoToAsync(TargetId));
    [RelayCommand] private Task PauseAsync() => ExecuteAsync("Duraklat", _robot.PauseAsync);
    [RelayCommand] private Task ResumeAsync() => ExecuteAsync("Devam", _robot.ResumeAsync);
    [RelayCommand] private Task CancelAsync() => ExecuteAsync("Görevi iptal", _robot.CancelAsync);

    // =====================  Komutlar: elle hareket  =====================

    [RelayCommand] private Task MoveForwardAsync() => ExecuteAsync("İleri", () => _robot.MoveAsync(+1, Distance, Speed));
    [RelayCommand] private Task MoveBackwardAsync() => ExecuteAsync("Geri", () => _robot.MoveAsync(-1, Distance, Speed));
    [RelayCommand] private Task RotateLeftAsync() => ExecuteAsync("Sola dön", () => _robot.RotateAsync(+1));
    [RelayCommand] private Task RotateRightAsync() => ExecuteAsync("Sağa dön", () => _robot.RotateAsync(-1));

    // Önceki istek bitmeden tekrar basılabilsin diye eşzamanlı çalışmaya izin var
    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task EmergencyStopAsync() => ExecuteAsync("ACİL DUR", _robot.EmergencyStopAsync);

    /// <summary>Komutu çalıştırır, sonucu veya hatayı log'a yazar.</summary>
    private async Task<bool> ExecuteAsync(string title, Func<Task<string>> action)
    {
        try
        {
            string reply = await action();
            Log($"{title} → {reply}");
            return true;
        }
        catch (Exception ex)
        {
            Log($"HATA ({title}): {ex.Message}");
            return false;
        }
    }

    // =====================  Durum okuma (1 sn'de bir)  =====================

    private void StartPolling()
    {
        StopPolling();
        _pollCts = new CancellationTokenSource();
        _ = PollLoopAsync(_pollCts.Token);
    }

    private void StopPolling()
    {
        _pollCts?.Cancel();
        _pollCts?.Dispose();
        _pollCts = null;
    }

    private async Task PollLoopAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(PollInterval);
        int failures = 0;

        try
        {
            do
            {
                try
                {
                    await RefreshStatusAsync(ct);

                    if (failures > 0)
                    {
                        Log("Bağlantı geri geldi.");
                        failures = 0;
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // Tek bir kopma (ağ dalgalanması vb.) bağlantıyı düşürmesin:
                    // SeerClient hatada bağlantıyı sıfırlar, sonraki denemede kendisi yeniden bağlanır.
                    failures++;
                    Log($"Durum okunamadı ({failures}/{MaxPollFailures}): {ex.Message}");

                    if (failures >= MaxPollFailures)
                    {
                        Log("Bağlantı koptu. Bağlan'a basarak yeniden bağlan.");
                        TelemetryState = "Bağlantı koptu";
                        SafetyStatus = "UYARI: Telemetri bağlantısı kesildi. Robot tarafındaki emniyetleri kontrol et.";
                        IsConnected = false;
                        ConnectionHint = "Bağlantı koptu. Ağı kontrol edip yeniden bağlanın.";
                        return;
                    }
                }
            }
            while (await timer.WaitForNextTickAsync(ct));
        }
        catch (OperationCanceledException)
        {
            // normal: bağlantı kesildi / yeniden bağlanıldı
        }
    }

    private async Task RefreshStatusAsync(CancellationToken ct)
    {
        var battery = await _robot.GetBatteryAsync(ct);
        if (battery.BatteryLevel is double level)
        {
            BatteryLevel = Math.Clamp(level, 0, 1);
            BatteryText = $"%{level * 100:F0}";
            IsBatteryLow = level < 0.2;
        }

        var pose = await _robot.GetPoseAsync(ct);
        if (pose is { X: double x, Y: double y, Angle: double a })
        {
            PoseX = $"{x:F2}";
            PoseY = $"{y:F2}";
            PoseAngle = $"{a * 180 / Math.PI:F0}";
            SetMapRobotPose(x, y);
        }

        await RefreshTanksAsync(ct);
        LastTelemetry = DateTime.Now.ToString("HH:mm:ss");
        TelemetryState = "Canlı · 1 sn";
    }

    private async Task RefreshTanksAsync(CancellationToken ct)
    {
        if (!_tankSupported) return;

        try
        {
            var status = await _robot.GetCleaningStatusAsync(ct);

            ReadSafetyTelemetry(status);

            if (status.CleanWater is double clean)
            {
                double pct = Math.Clamp(clean, 0, 100);
                CleanWaterLevel = pct / 100;
                CleanWaterText = $"%{pct:F0}";
                IsCleanWaterLow = pct < 20;
            }

            if (status.DirtyWater is double dirty)
            {
                double pct = Math.Clamp(dirty, 0, 100);
                DirtyWaterLevel = pct / 100;
                DirtyWaterText = $"%{pct:F0}";
                IsDirtyWaterFull = pct > 80;
            }

            TankHint = status.CleanWater is null && status.DirtyWater is null
                ? "Tank verisi bulunamadı. Temizlik kartından ham durumu kopyalayıp alan adlarını CleaningConfig.cs'e yaz."
                : "";

            // Fırça / pompa gerçekte çalışıyor mu? (komut gönderildi değil, robotun söylediği)
            VacuumStateText = $"Fırça {OnOff(status.Brush)}, emme {OnOff(status.Suck)}";
            WaterStateText = $"Pompa {OnOff(status.JetPump)}, temiz su vanası {OnOff(status.CleanValve)}";

            ScriptText = status.ScriptOperation is null
                ? "–"
                : $"{status.ScriptOperation} (durum {status.ScriptStatus?.ToString() ?? "?"})";

            // Script veya fırça/pompa durumu değişince Kayıt'a yaz (sadece okuma, komut göndermez)
            string snapshot = $"script={status.ScriptOperation}, args={status.ScriptArgs}, " +
                              $"durum={status.ScriptStatus}, fırça={status.Brush}, emme={status.Suck}, " +
                              $"pompa={status.JetPump}, vana={status.CleanValve}";
            if (snapshot != _lastScriptSnapshot)
            {
                Log((_lastScriptSnapshot == "" ? "Başlangıç: " : "Değişim: ") + snapshot);
                _lastScriptSnapshot = snapshot;
            }

            // Robotun kendi uyarıları (Roboshop'taki "Robot alert"), değişince Kayıt'a düşer
            string alerts = string.Join(" | ", status.Alerts);
            if (alerts != _lastAlerts)
            {
                _lastAlerts = alerts;
                if (alerts.Length > 0) Log("Robot uyarısı: " + alerts);
            }
            UpdateSafetyStatus(status);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Tank okuma hatası bağlantıyı düşürmesin (batarya/konum zaten ayrı kontrol ediliyor)
            _tankSupported = false;
            TankHint = $"Tank verisi okunamadı: {ex.Message}";
        }
    }

    private static string OnOff(int? state) => state is null ? "?" : state == 0 ? "kapalı" : "açık";
}
