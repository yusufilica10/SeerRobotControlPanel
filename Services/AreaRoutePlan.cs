using System.Text.Json;

namespace SeerRobotControlPanel.Services;

/// <summary>RoboShop haritasından çıkarılan güzergâh önizlemesini okur.</summary>
public sealed class AreaRoutePlan
{
    public string Area { get; set; } = "";
    public List<string> PointIds { get; set; } = new();
    public List<string> Unreachable { get; set; } = new();

    public static async Task<AreaRoutePlan> LoadAsync()
    {
        using var stream = await FileSystem.OpenAppPackageFileAsync("clean_area_02_route.json");
        var plan = await JsonSerializer.DeserializeAsync<AreaRoutePlan>(stream,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        if (plan is null || plan.PointIds.Count == 0)
            throw new InvalidDataException("Alan rotası bulunamadı.");
        using var graphStream = await FileSystem.OpenAppPackageFileAsync("clean_area_02.json");
        using var graph = await JsonDocument.ParseAsync(graphStream);
        var edges = new HashSet<string>(StringComparer.Ordinal);
        foreach (var edge in graph.RootElement.GetProperty("edges").EnumerateArray())
            edges.Add(edge.GetProperty("from").GetString() + "|" + edge.GetProperty("to").GetString());
        for (int i = 1; i < plan.PointIds.Count; i++)
            if (!edges.Contains(plan.PointIds[i - 1] + "|" + plan.PointIds[i]))
                throw new InvalidDataException($"Haritada yol bağlantısı yok: {plan.PointIds[i - 1]} → {plan.PointIds[i]}");
        return plan;
    }
}
