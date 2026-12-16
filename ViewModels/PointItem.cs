using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace SeerRobotControlPanel.ViewModels;

/// <summary>Rota düzenlerken listedeki tek bir nokta satırı.</summary>
public partial class PointItem : ObservableObject
{
    private readonly RoutesViewModel _owner;

    public PointItem(RoutesViewModel owner, string id)
    {
        _owner = owner;
        Id = id;
    }

    public string Id { get; }

    [ObservableProperty] private int _number;   // 1, 2, 3... (gidiş sırası)

    [RelayCommand] private void MoveUp() => _owner.MovePoint(this, -1);
    [RelayCommand] private void MoveDown() => _owner.MovePoint(this, +1);
    [RelayCommand] private void Remove() => _owner.RemovePoint(this);
}
