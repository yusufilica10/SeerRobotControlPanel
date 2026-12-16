using System.Text.Json.Serialization;

namespace SeerRobotControlPanel.Models;

/// <summary>Haritadaki bir noktaya git (3051).</summary>
public sealed record GoToRequest(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("source_id")] string SourceId = "SELF_POSITION");

/// <summary>Açık çevrim hareket (2010). vx/vy: m/s, w: rad/s, duration: ms.</summary>
public sealed record MotionRequest(
    [property: JsonPropertyName("vx")] double Vx,
    [property: JsonPropertyName("vy")] double Vy,
    [property: JsonPropertyName("w")] double W,
    [property: JsonPropertyName("duration")] int Duration);
