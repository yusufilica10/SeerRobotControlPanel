using System.Text.Json.Serialization;

namespace SeerRobotControlPanel.Models;

/// <summary>Batarya cevabı (1007). battery_level: 0..1</summary>
public sealed class BatteryResponse
{
    [JsonPropertyName("battery_level")] public double? BatteryLevel { get; set; }
}

/// <summary>Konum cevabı (1004). x, y: metre, angle: radyan</summary>
public sealed class PoseResponse
{
    [JsonPropertyName("x")] public double? X { get; set; }
    [JsonPropertyName("y")] public double? Y { get; set; }
    [JsonPropertyName("angle")] public double? Angle { get; set; }
}

/// <summary>Navigasyon görev durumu (1020). task_status değerleri RobotNavStatus'ta.</summary>
public sealed class NavStatusResponse
{
    [JsonPropertyName("task_status")] public int? Status { get; set; }
    [JsonPropertyName("target_id")] public string? TargetId { get; set; }
}

/// <summary>Robotun navigasyon görevi durumu (task_status).</summary>
public enum RobotNavStatus
{
    None = 0,
    Waiting = 1,
    Running = 2,
    Suspended = 3,   // duraklatıldı
    Completed = 4,
    Failed = 5,
    Canceled = 6,
}

/// <summary>
/// Temizlik durumu. Tanklar YÜZDE (0..100). Durumlar: 0 = kapalı, diğeri = açık.
/// Alan bulunamadıysa null.
/// </summary>
public sealed record CleaningStatus(
    double? CleanWater, double? DirtyWater,
    int? Brush, int? Suck, int? JetPump, int? CleanValve,
    string? ScriptOperation, string? ScriptArgs, int? ScriptStatus,
    IReadOnlyList<string> Alerts);
