using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SeerRobotControlPanel.Models;
using SeerRobotControlPanel.Services;
using System.Text.Json;

namespace SeerRobotControlPanel.ViewModels;

/// <summary>
/// Gelişmiş sayfa: port, API numarası ve JSON yazıp robota ham komut gönderir.
/// Doğru mesaj şeklini denemek ve robotun cevabını (err_msg dahil) görmek için.
/// </summary>
public partial class RawCommandViewModel : ObservableObject
{
    private readonly RobotService _robot;

    public RawCommandViewModel(RobotService robot)
    {
        _robot = robot;
        FillWashStart();   // açılışta örnek bir komut hazır gelsin
    }

    [ObservableProperty] private string _portText = "";
    [ObservableProperty] private string _apiText = "";
    [ObservableProperty] private string _body = "";
    [ObservableProperty] private string _response = "";
    [ObservableProperty] private string _statusText = "Hazır";

    // ---- Hazır örnekler (alanları doldurur, göndermez) ----

    [RelayCommand]
    private void FillWashStart() => Fill(CleaningConfig.RunScript.Port, CleaningConfig.RunScript.ApiNo,
        CleaningRequest.ToJson(CleaningOperation.WashStart, CleaningLevels.Standard));

    [RelayCommand]
    private void FillWashEnd() => Fill(CleaningConfig.RunScript.Port, CleaningConfig.RunScript.ApiNo,
        CleaningRequest.ToJson(CleaningOperation.WashEnd, CleaningLevels.Standard));

    [RelayCommand]
    private void FillAllStatus() => Fill(SeerEndpoints.AllStatus.Port, SeerEndpoints.AllStatus.ApiNo, "");

    private void Fill(int port, int apiNo, string json)
    {
        PortText = port.ToString();
        ApiText = apiNo.ToString();
        Body = json;
        StatusText = "Örnek dolduruldu. Göndermeden önce kontrol et.";
    }

    // ---- Gönder ----

    [RelayCommand]
    private async Task SendAsync()
    {
        if (!int.TryParse(PortText.Trim(), out int port) || port is < 1 or > 65535)
        {
            StatusText = "Port geçersiz (1-65535).";
            return;
        }

        if (!ushort.TryParse(ApiText.Trim(), out ushort apiNo))
        {
            StatusText = "API numarası geçersiz (0-65535).";
            return;
        }

        string json = Body?.Trim() ?? "";
        if (json.Length > 0)
        {
            try { using var _ = JsonDocument.Parse(json); }
            catch (JsonException ex)
            {
                StatusText = $"JSON geçersiz: {ex.Message}";
                return;
            }
        }

        try
        {
            StatusText = "Gönderiliyor...";
            Response = Pretty(await _robot.SendRawAsync(port, apiNo, json));
            StatusText = "Cevap geldi.";
        }
        catch (Exception ex)
        {
            Response = "";
            StatusText = $"HATA: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task CopyResponseAsync()
    {
        if (string.IsNullOrEmpty(Response)) return;
        await Microsoft.Maui.ApplicationModel.DataTransfer.Clipboard.Default.SetTextAsync(Response);
        StatusText = "Cevap panoya kopyalandı.";
    }

    [RelayCommand]
    private Task GoBackAsync() => Shell.Current.GoToAsync("..");

    private static string Pretty(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            return JsonSerializer.Serialize(doc.RootElement, new JsonSerializerOptions { WriteIndented = true });
        }
        catch (JsonException)
        {
            return json;
        }
    }
}
