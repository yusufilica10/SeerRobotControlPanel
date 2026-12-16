using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SeerRobotControlPanel.Models;
using SeerRobotControlPanel.Services;

namespace SeerRobotControlPanel.ViewModels;

public partial class RoutesViewModel : ObservableObject
{
    private readonly RobotService _robot;
    private readonly RouteStore _store;
    private readonly RouteRunner _runner;

    private CancellationTokenSource? _runCts;
    private Task? _runTask;
    private RouteItem? _editing;   // null = yeni rota oluşturuluyor
    private bool _loaded;

    private readonly CleaningService _cleaning;
    private readonly CleaningViewModel _cleaningSettings;

    public RoutesViewModel(RobotService robot, RouteStore store, RouteRunner runner,
                           CleaningService cleaning, CleaningViewModel cleaningSettings)
    {
        _robot = robot;
        _store = store;
        _runner = runner;
        _cleaning = cleaning;
        _cleaningSettings = cleaningSettings;
    }

    // =====================  Liste  =====================

    public ObservableCollection<RouteItem> Routes { get; } = new();

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartCommand))]
    private RouteItem? _selectedRoute;

    public async Task LoadAsync()
    {
        if (_loaded) return;
        _loaded = true;

        foreach (var route in await _store.LoadAsync())
            Routes.Add(new RouteItem(this, route));

        if (Routes.Count == 0) StatusText = "Henüz rota yok. Rota oluştur ile başla.";
    }

    internal void Select(RouteItem item)
    {
        if (IsRunning) return;   // rota çalışırken seçim değişmesin

        if (SelectedRoute is { } old)
        {
            old.IsSelected = false;
            old.ConfirmingDelete = false;
        }

        SelectedRoute = item;
        item.IsSelected = true;
        StatusText = $"Seçili: {item.Name} ({item.Route.Points.Count} nokta)";
    }

    internal async Task DeleteAsync(RouteItem item)
    {
        if (IsRunning) { StatusText = "Rota çalışırken silinemez."; return; }

        Routes.Remove(item);
        if (SelectedRoute == item) SelectedRoute = null;
        if (_editing == item) { _editing = null; IsEditing = false; }

        await PersistAsync();
        StatusText = $"{item.Name} silindi.";
    }

    private async Task PersistAsync()
    {
        try { await _store.SaveAsync(Routes.Select(r => r.Route).ToList()); }
        catch (Exception ex) { StatusText = $"HATA: rotalar kaydedilemedi, {ex.Message}"; }
    }

    // =====================  Rota oluştur / düzenle  =====================

    public ObservableCollection<PointItem> EditPoints { get; } = new();

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartCommand))]
    private bool _isEditing;

    [ObservableProperty] private string _editName = "";
    [ObservableProperty] private string _newPointText = "";

    public string EditorTitle => _editing is null ? "Rota oluştur" : "Rotayı düzenle";

    [RelayCommand]
    private void NewRoute()
    {
        _editing = null;
        EditName = $"Rota {Routes.Count + 1}";
        EditPoints.Clear();
        NewPointText = "";
        OnPropertyChanged(nameof(EditorTitle));
        IsEditing = true;
    }

    internal void BeginEdit(RouteItem item)
    {
        if (IsRunning) { StatusText = "Rota çalışırken düzenlenemez."; return; }

        _editing = item;
        EditName = item.Route.Name;
        EditPoints.Clear();
        foreach (var id in item.Route.Points) EditPoints.Add(new PointItem(this, id));
        Renumber();
        NewPointText = "";
        OnPropertyChanged(nameof(EditorTitle));
        IsEditing = true;
    }

    [RelayCommand]
    private void CancelEdit()
    {
        _editing = null;
        IsEditing = false;
    }

    /// <summary>"LM1" veya "LM1, LM2, LM3" yazılabilir; hepsi sırayla eklenir.</summary>
    [RelayCommand]
    private void AddPoints()
    {
        var ids = NewPointText.Split(new[] { ',', ';', ' ', '\t', '\r', '\n' },
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        foreach (var id in ids) EditPoints.Add(new PointItem(this, id));
        NewPointText = "";
        Renumber();
    }

    internal void MovePoint(PointItem item, int delta)
    {
        int from = EditPoints.IndexOf(item);
        int to = from + delta;
        if (from < 0 || to < 0 || to >= EditPoints.Count) return;
        EditPoints.Move(from, to);
        Renumber();
    }

    internal void RemovePoint(PointItem item)
    {
        EditPoints.Remove(item);
        Renumber();
    }

    private void Renumber()
    {
        for (int i = 0; i < EditPoints.Count; i++) EditPoints[i].Number = i + 1;
    }

    [RelayCommand]
    private async Task SaveRouteAsync()
    {
        var points = EditPoints.Select(p => p.Id).ToList();
        if (points.Count == 0) { StatusText = "Rotaya en az bir nokta ekle."; return; }

        string name = string.IsNullOrWhiteSpace(EditName) ? $"Rota {Routes.Count + 1}" : EditName.Trim();

        RouteItem target;
        if (_editing is null)
        {
            target = new RouteItem(this, new RobotRoute { Name = name, Points = points });
            Routes.Add(target);
        }
        else
        {
            target = _editing;
            target.Route.Name = name;
            target.Route.Points = points;
            target.Refresh();
        }

        _editing = null;
        IsEditing = false;

        await PersistAsync();
        Select(target);
        StatusText = $"{name} kaydedildi.";
    }

    // =====================  Çalıştırma  =====================

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartCommand))]
    private bool _isRunning;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PauseButtonText))]
    private bool _isPaused;

    [ObservableProperty] private bool _loopRoute;

    // Açıksa rota başlamadan WashStart, bitince (veya durdurulunca) WashEnd gönderilir.
    // Güç ayarları ana sayfadaki Temizlik kartından alınır.
    [ObservableProperty] private bool _cleanWhileRunning;
    [ObservableProperty] private double _progress;           // 0..1
    [ObservableProperty] private string _statusText = "Bir rota seç.";

    public string PauseButtonText => IsPaused ? "Devam" : "Duraklat";

    private bool CanStart() => !IsRunning && !IsEditing && SelectedRoute != null;

    [RelayCommand(CanExecute = nameof(CanStart))]
    private async Task StartAsync()
    {
        if (SelectedRoute is not { } item) return;

        if (item.Route.Points.Count == 0) { StatusText = "Bu rotada nokta yok."; return; }

        _runCts = new CancellationTokenSource();
        IsRunning = true;
        IsPaused = false;
        Progress = 0;

        _runTask = ExecuteRouteAsync(item.Route, _runCts.Token);
        await _runTask;

        _runCts.Dispose();
        _runCts = null;
        _runTask = null;
    }

    // Hataları kendi içinde yakalar, dışarı fırlatmaz
    private async Task ExecuteRouteAsync(RobotRoute route, CancellationToken ct)
    {
        bool washStarted = false;
        var levels = _cleaningSettings.CurrentLevels;   // rota boyunca başlangıçtaki ayarlar geçerli

        try
        {
            if (CleanWhileRunning)
            {
                StatusText = "Temizlik başlatılıyor...";
                washStarted = true;   // başlatma yarıda kesilse bile sonunda bitirme göndereceğiz
                await _cleaning.StartWashAsync(levels, msg => StatusText = msg, ct);
            }

            await _runner.RunAsync(route, () => LoopRoute, p => ReportProgress(route.Name, p), ct);
            Progress = 1;
            StatusText = $"{route.Name} tamamlandı.";
        }
        catch (OperationCanceledException) { StatusText = $"{route.Name} durduruldu."; }
        catch (Exception ex) { StatusText = $"HATA: {ex.Message}"; }
        finally
        {
            if (washStarted) await TryEndWashAsync(levels);
            IsRunning = false;
            IsPaused = false;
        }
    }

    // Rota nasıl biterse bitsin (tamam, hata, durdurma) fırça ve su kapatılır
    private async Task TryEndWashAsync(CleaningLevels levels)
    {
        try
        {
            await _cleaning.EndWashAsync(levels, _ => { }, verify: false);
        }
        catch (Exception ex)
        {
            StatusText = $"HATA: temizlik bitirilemedi, {ex.Message}";
        }
    }

    private void ReportProgress(string routeName, RouteProgress p)
    {
        Progress = (double)p.Index / p.Total;
        string lap = LoopRoute ? $" (tur {p.Lap})" : "";
        StatusText = $"{routeName}: {p.Index + 1}/{p.Total}, {p.PointId} noktasına gidiliyor{lap}";
    }

    [RelayCommand]
    private async Task TogglePauseAsync()
    {
        try
        {
            if (IsPaused)
            {
                await _robot.ResumeAsync();
                IsPaused = false;
            }
            else
            {
                await _robot.PauseAsync();
                IsPaused = true;
                StatusText = "Duraklatıldı.";
            }
        }
        catch (Exception ex) { StatusText = $"HATA: {ex.Message}"; }
    }

    // Önce rota döngüsünü durdur (yeni nokta gönderilmesin), sonra robota iptal gönder
    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task StopAsync()
    {
        bool wasRunning = IsRunning;

        _runCts?.Cancel();
        if (_runTask is { } task) await task;

        try
        {
            await _robot.CancelAsync();
            if (!wasRunning) StatusText = "Robot görevi iptal edildi.";
        }
        catch (Exception ex) { StatusText = $"HATA: robot durdurulamadı, {ex.Message}"; }
    }

    [RelayCommand]
    private Task GoBackAsync() => Shell.Current.GoToAsync("..");
}
