using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SeerRobotControlPanel.Models;

namespace SeerRobotControlPanel.ViewModels;

/// <summary>Rota ekranındaki tek bir rota kartı.</summary>
public partial class RouteItem : ObservableObject
{
    private readonly RoutesViewModel _owner;

    public RouteItem(RoutesViewModel owner, RobotRoute route)
    {
        _owner = owner;
        Route = route;
    }

    public RobotRoute Route { get; }

    public string Name => Route.Name;
    public string PointsText => Route.Points.Count == 0 ? "Nokta yok" : string.Join("  →  ", Route.Points);
    public string CountText => $"{Route.Points.Count} nokta";

    [ObservableProperty] private bool _isSelected;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DeleteButtonText))]
    private bool _confirmingDelete;

    public string DeleteButtonText => ConfirmingDelete ? "Silmeyi onayla" : "Sil";

    /// <summary>Rota düzenlenince kartın yazılarını tazele.</summary>
    public void Refresh()
    {
        OnPropertyChanged(nameof(Name));
        OnPropertyChanged(nameof(PointsText));
        OnPropertyChanged(nameof(CountText));
    }

    [RelayCommand] private void Select() => _owner.Select(this);
    [RelayCommand] private void Edit() => _owner.BeginEdit(this);

    // İlk dokunuş onay ister, ikinci dokunuş siler
    [RelayCommand]
    private async Task DeleteAsync()
    {
        if (!ConfirmingDelete) { ConfirmingDelete = true; return; }
        await _owner.DeleteAsync(this);
    }
}
