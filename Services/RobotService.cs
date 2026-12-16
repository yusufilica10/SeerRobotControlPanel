using System.Text.Json;
using SeerRobotControlPanel.Models;

namespace SeerRobotControlPanel.Services;

/// <summary>
/// Robotla konuşmanın tek kapısı. ViewModel port/API numarası bilmez,
/// sadece "noktaya git", "ileri git" gibi komutları çağırır.
/// Numaralar <see cref="SeerEndpoints"/> içinden gelir.
/// </summary>
public sealed class RobotService : IDisposable
{
    // Elle hareket ayarları
    private const double RotateStepDegrees = 15;
    private const double RotateSpeed = 0.5; // rad/s

    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    private SeerClient? _client;

    /// <summary>Son API işlemlerini izlemek için; kontrol mantığını değiştirmez.</summary>
    public event Action<string>? ApiTrace;

    public bool HasClient => _client != null;

    // ---- Bağlantı ----

    /// <summary>Robota bağlanır; batarya isteğiyle bağlantıyı test eder.</summary>
    public async Task ConnectAsync(string host, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(host))
            throw new SeerException("IP adresi boş.");

        Disconnect();
        var client = new SeerClient(host.Trim());
        try
        {
            await client.SendAsync(SeerEndpoints.Battery, ct: ct);
        }
        catch
        {
            client.Dispose();
            throw;
        }
        _client = client;
    }

    public void Disconnect()
    {
        _client?.Dispose();
        _client = null;
    }

    // ---- Durum ----

    public async Task<BatteryResponse> GetBatteryAsync(CancellationToken ct = default)
        => Parse<BatteryResponse>(await CallAsync(SeerEndpoints.Battery, ct: ct));

    public async Task<PoseResponse> GetPoseAsync(CancellationToken ct = default)
        => Parse<PoseResponse>(await CallAsync(SeerEndpoints.Pose, ct: ct));

    /// <summary>1100 cevabından tank seviyelerini ve fırça/pompa durumlarını çıkarır.</summary>
    public async Task<CleaningStatus> GetCleaningStatusAsync(CancellationToken ct = default)
    {
        string raw = await CallAsync(SeerEndpoints.AllStatus, ct: ct);
        using var doc = JsonDocument.Parse(raw);
        var root = doc.RootElement;
        var script = ReadScriptInfo(root);

        return new CleaningStatus(
            ToPercent(FindNumber(root, CleaningConfig.CleanWaterField)),
            ToPercent(FindNumber(root, CleaningConfig.DirtyWaterField)),
            ToInt(FindNumber(root, CleaningConfig.BrushStateField)),
            ToInt(FindNumber(root, CleaningConfig.SuckStateField)),
            ToInt(FindNumber(root, CleaningConfig.JetPumpStateField)),
            ToInt(FindNumber(root, CleaningConfig.CleanValveStateField)),
            script.Operation, script.Args, script.Status,
            ReadAlerts(root));
    }

    /// <summary>
    /// move_status_info (metin içinde JSON) içinden son çalışan script'in adını,
    /// argümanlarını ve durumunu okur.
    /// </summary>
    private static (string? Operation, string? Args, int? Status) ReadScriptInfo(JsonElement root)
    {
        if (!root.TryGetProperty("move_status_info", out var info) || info.ValueKind != JsonValueKind.String)
            return default;

        try
        {
            using var inner = JsonDocument.Parse(info.GetString()!);
            var r = inner.RootElement;

            string? operation = r.TryGetProperty("operation", out var o) && o.ValueKind == JsonValueKind.String
                ? o.GetString() : null;
            string? args = r.TryGetProperty("args", out var a) ? a.GetRawText() : null;
            int? status = r.TryGetProperty("script_status", out var s) && s.ValueKind == JsonValueKind.Number
                ? s.GetInt32() : null;

            return (operation, args, status);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            return default;
        }
    }

    /// <summary>Robotun fatals/errors/warnings/notices listelerini (Roboshop'taki "Robot alert") okur.</summary>
    private static List<string> ReadAlerts(JsonElement root)
    {
        var list = new List<string>();
        foreach (var name in new[] { "fatals", "errors", "warnings", "notices" })
        {
            if (!root.TryGetProperty(name, out var array) || array.ValueKind != JsonValueKind.Array)
                continue;

            foreach (var item in array.EnumerateArray())
                list.Add($"{name}: {DescribeAlert(item)}");
        }
        return list;
    }

    private static string DescribeAlert(JsonElement item)
    {
        if (item.ValueKind != JsonValueKind.Object) return item.ToString();

        string? desc = item.TryGetProperty("desc", out var d) && d.ValueKind == JsonValueKind.String
            ? d.GetString() : null;
        if (desc is null) return item.GetRawText();

        return item.TryGetProperty("code", out var c) ? $"{c} {desc}" : desc;
    }

    /// <summary>Alan adlarını bulmak için ham durum cevabı.</summary>
    public Task<string> GetRawStatusAsync() => CallAsync(SeerEndpoints.AllStatus);

    // ---- Temizlik scripti ----

    /// <summary>Temizlik scriptine bir işlem gönderir (WashStart, WashEnd...).</summary>
    public Task<string> RunCleaningScriptAsync(string operation, CleaningLevels levels,
                                               CancellationToken ct = default)
        => CallAsync(CleaningConfig.RunScript, CleaningRequest.Build(operation, levels), ct);

    /// <summary>
    /// Ham komut: port, API numarası ve JSON'u olduğu gibi gönderir, cevabı olduğu gibi döndürür
    /// (ret_code hatasında bile fırlatmaz). Doğru mesaj şeklini bulmak için.
    /// </summary>
    public async Task<string> SendRawAsync(int port, ushort apiNo, string json, CancellationToken ct = default)
    {
        var client = _client ?? throw new SeerException("Önce robota bağlanın.");
        return await client.SendAsync(new SeerEndpoint("Ham komut", port, apiNo), json, ct);
    }

    // ---- Navigasyon ----

    /// <summary>Roboshop'ta tanımladığın haritadaki bir noktaya git.</summary>
    public Task<string> GoToAsync(string targetId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(targetId))
            throw new SeerException("Hedef nokta ID boş.");
        return CallAsync(SeerEndpoints.GoTo, new GoToRequest(targetId.Trim()), ct);
    }

    /// <summary>Navigasyon görevi çalışıyor mu, bitti mi, hata mı verdi?</summary>
    public async Task<NavStatusResponse> GetNavStatusAsync(CancellationToken ct = default)
        => Parse<NavStatusResponse>(await CallAsync(SeerEndpoints.NavStatus, ct: ct));

    public Task<string> PauseAsync() => CallAsync(SeerEndpoints.Pause);
    public Task<string> ResumeAsync() => CallAsync(SeerEndpoints.Resume);
    public Task<string> CancelAsync() => CallAsync(SeerEndpoints.Cancel);

    // ---- Elle hareket (açık çevrim) ----

    /// <summary>direction: +1 ileri, -1 geri. Mesafe / hız = süre.</summary>
    public Task<string> MoveAsync(int direction, double distanceMeters, double speed)
    {
        if (speed <= 0) throw new SeerException("Hız 0'dan büyük olmalı.");
        int ms = (int)(distanceMeters / speed * 1000);
        return CallAsync(SeerEndpoints.Motion, new MotionRequest(direction * speed, 0, 0, ms));
    }

    /// <summary>direction: +1 sola, -1 sağa. Süre = açı / açısal hız.</summary>
    public Task<string> RotateAsync(int direction)
    {
        double angle = RotateStepDegrees * Math.PI / 180;
        int ms = (int)(angle / RotateSpeed * 1000);
        return CallAsync(SeerEndpoints.Motion, new MotionRequest(0, 0, direction * RotateSpeed, ms));
    }

    /// <summary>
    /// Acil durdurma: hareketi keser ve görevi iptal eder.
    /// İki istek farklı portlara AYNI ANDA gider; biri hata verse de diğeri denenir.
    /// </summary>
    public async Task<string> EmergencyStopAsync()
    {
        var tasks = new[]
        {
            CallAsync(SeerEndpoints.StopOpenLoop),
            CallAsync(SeerEndpoints.Cancel),
        };

        try { await Task.WhenAll(tasks); }
        catch { /* hataları aşağıda topluyoruz */ }

        var errors = tasks.Where(t => t.IsFaulted)
                          .Select(t => t.Exception!.GetBaseException().Message)
                          .ToList();
        if (errors.Count > 0)
            throw new SeerException(string.Join(" | ", errors));

        return string.Join(" | ", tasks.Select(t => t.Result));
    }

    // ---- İç yardımcılar ----

    /// <summary>İstek yollar, robot hata kodu (ret_code) döndürdüyse fırlatır, ham cevabı verir.</summary>
    private async Task<string> CallAsync(SeerEndpoint endpoint, object? body = null, CancellationToken ct = default)
    {
        var client = _client ?? throw new SeerException("Önce robota bağlanın.");
        string json = body is null ? "" : JsonSerializer.Serialize(body);

        var started = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            string reply = await client.SendAsync(endpoint, json, ct);
            EnsureSuccess(endpoint, reply);
            if (endpoint.ApiNo != 1100 && endpoint.ApiNo != 1007)
                ApiTrace?.Invoke($"{DateTime.Now:HH:mm:ss} API {endpoint.ApiNo} ({endpoint.Name}) OK {started.ElapsedMilliseconds} ms | {Short(reply)}");
            return reply;
        }
        catch (Exception ex)
        {
            ApiTrace?.Invoke($"{DateTime.Now:HH:mm:ss} API {endpoint.ApiNo} ({endpoint.Name}) HATA {started.ElapsedMilliseconds} ms | {ex.Message}");
            throw;
        }
    }

    private static string Short(string s) => s.Length <= 180 ? s : s[..180] + "…";

    private static void EnsureSuccess(SeerEndpoint endpoint, string reply)
    {
        try
        {
            using var doc = JsonDocument.Parse(reply);
            var root = doc.RootElement;
            if (root.ValueKind == JsonValueKind.Object
                && root.TryGetProperty("ret_code", out var rc)
                && rc.ValueKind == JsonValueKind.Number
                && rc.GetInt32() != 0)
            {
                string msg = root.TryGetProperty("err_msg", out var m) ? m.GetString() ?? "" : "";
                throw new SeerException($"{endpoint.Name}: ret_code={rc.GetInt32()} {msg}".Trim());
            }
        }
        catch (JsonException)
        {
            // JSON değilse olduğu gibi bırak
        }
    }

    private static double? ToPercent(double? value)
        => value is double v ? (CleaningConfig.TankLevelIsFraction ? v * 100 : v) : null;

    private static int? ToInt(double? value) => value is double v ? (int)Math.Round(v) : null;

    /// <summary>
    /// JSON içinde (iç içe de olsa) verilen adlı ilk sayıyı bulur.
    /// Metin içine gömülü JSON'lara da bakar (ör. move_status_info).
    /// </summary>
    private static double? FindNumber(JsonElement element, string name)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var prop in element.EnumerateObject())
                {
                    if (prop.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                    {
                        if (prop.Value.ValueKind == JsonValueKind.Number)
                            return prop.Value.GetDouble();

                        if (prop.Value.ValueKind == JsonValueKind.String
                            && double.TryParse(prop.Value.GetString(),
                                   System.Globalization.NumberStyles.Float,
                                   System.Globalization.CultureInfo.InvariantCulture, out var parsed))
                            return parsed;
                    }

                    if (prop.Value.ValueKind == JsonValueKind.String)
                    {
                        string? text = prop.Value.GetString();
                        if (text is { Length: > 1 } && text[0] == '{')
                        {
                            try
                            {
                                using var inner = JsonDocument.Parse(text);
                                if (FindNumber(inner.RootElement, name) is double fromText) return fromText;
                            }
                            catch (JsonException) { /* JSON değilmiş, geç */ }
                        }
                    }
                    else if (FindNumber(prop.Value, name) is double nested)
                    {
                        return nested;
                    }
                }
                break;

            case JsonValueKind.Array:
                foreach (var item in element.EnumerateArray())
                    if (FindNumber(item, name) is double found) return found;
                break;
        }
        return null;
    }

    private static T Parse<T>(string json) where T : new()
        => JsonSerializer.Deserialize<T>(json, JsonOptions) ?? new T();

    public void Dispose() => Disconnect();
}
