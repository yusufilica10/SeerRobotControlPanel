using System.Text.Json;
using Microsoft.Maui.Storage;
using SeerRobotControlPanel.Models;

namespace SeerRobotControlPanel.Services;

/// <summary>Rotaları uygulama klasöründeki routes.json dosyasına kaydeder / okur.</summary>
public sealed class RouteStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly string _path = Path.Combine(FileSystem.AppDataDirectory, "routes.json");

    public async Task<List<RobotRoute>> LoadAsync()
    {
        try
        {
            if (!File.Exists(_path)) return new();
            await using var stream = File.OpenRead(_path);
            return await JsonSerializer.DeserializeAsync<List<RobotRoute>>(stream, JsonOptions) ?? new();
        }
        catch
        {
            // Dosya bozuksa uygulama açılmaya devam etsin
            return new();
        }
    }

    public async Task SaveAsync(IReadOnlyList<RobotRoute> routes)
    {
        await using var stream = File.Create(_path);
        await JsonSerializer.SerializeAsync(stream, routes, JsonOptions);
    }
}
