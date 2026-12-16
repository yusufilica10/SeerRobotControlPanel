using System.Text.Json;

namespace SeerRobotControlPanel.Models;

/// <summary>Temizlik scriptinin (clean robot modülü) bildiği işlemler.</summary>
public static class CleaningOperation
{
    public const string WashStart = "WashStart";   // fırça, emme, su çalışsın
    public const string WashEnd = "WashEnd";     // hepsini kapat, boruyu boşalt
    public const string DustStart = "DustStart";   // su kazıyıcı + emme
    public const string DustEnd = "DustEnd";
    public const string AddWater = "AddWater";    // su doldur, kirli suyu boşalt (şarjda)
}

/// <summary>Scriptin argümanları. Güçler 0-100, fırça yüksekliği 44-80.</summary>
public sealed record CleaningLevels(
    int BrushPower, int SuckPower, int JetPower, int PushRodLength, bool AutoAdjust)
{
    public static CleaningLevels Standard => new(67, 50, 20, 67, true);
}

/// <summary>Robota gidecek script isteğini kurar. Tek yer: şekli değiştirmek gerekirse burası.</summary>
public static class CleaningRequest
{
    public static Dictionary<string, object?> Build(string operation, CleaningLevels levels)
    {
        var args = new Dictionary<string, object?>
        {
            ["operation"] = operation,
            ["auto_adjust"] = levels.AutoAdjust ? 1 : 0,
            ["brush_power"] = levels.BrushPower,
            ["suck_power"] = levels.SuckPower,
            ["jet_power"] = levels.JetPower,
            ["push_rod_length"] = levels.PushRodLength,
        };

        var body = new Dictionary<string, object?>
        {
            ["id"] = "SELF_POSITION",   // işlemi bulunduğu yerde yap, yürüme
            ["source_id"] = "SELF_POSITION",
            ["operation"] = CleaningConfig.ScriptOperation,
        };

        if (!string.IsNullOrWhiteSpace(CleaningConfig.ScriptName))
            body["script_name"] = CleaningConfig.ScriptName;

        foreach (var key in CleaningConfig.ScriptArgsKeys)
            body[key] = args;

        return body;
    }

    public static string ToJson(string operation, CleaningLevels levels)
        => JsonSerializer.Serialize(Build(operation, levels), new JsonSerializerOptions { WriteIndented = true });
}
