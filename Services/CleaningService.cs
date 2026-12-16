using SeerRobotControlPanel.Models;

namespace SeerRobotControlPanel.Services;

/// <summary>
/// Temizlik scriptini yönetir: komutu gönderir, scriptin gerçekten o işleme geçtiğini doğrular.
/// </summary>
public sealed class CleaningService
{
    private static readonly TimeSpan VerifyTimeout = TimeSpan.FromSeconds(4);
    private static readonly TimeSpan VerifyPoll = TimeSpan.FromMilliseconds(500);

    private readonly RobotService _robot;

    public CleaningService(RobotService robot) => _robot = robot;

    public Task StartWashAsync(CleaningLevels levels, Action<string> report, CancellationToken ct = default)
        => RunOperationAsync(CleaningOperation.WashStart, levels, report, verify: true, ct);

    public Task EndWashAsync(CleaningLevels levels, Action<string> report, bool verify = true,
                             CancellationToken ct = default)
        => RunOperationAsync(CleaningOperation.WashEnd, levels, report, verify, ct);

    public Task DustStartAsync(CleaningLevels levels, Action<string> report, CancellationToken ct = default)
        => RunOperationAsync(CleaningOperation.DustStart, levels, report, verify: true, ct);

    public Task DustEndAsync(CleaningLevels levels, Action<string> report, CancellationToken ct = default)
        => RunOperationAsync(CleaningOperation.DustEnd, levels, report, verify: true, ct);

    public Task AddWaterAsync(CleaningLevels levels, Action<string> report, CancellationToken ct = default)
        => RunOperationAsync(CleaningOperation.AddWater, levels, report, verify: true, ct);

    private async Task RunOperationAsync(string operation, CleaningLevels levels, Action<string> report,
                                         bool verify, CancellationToken ct)
    {
        Validate(levels);

        report($"{operation} gönderiliyor...");
        string reply = await _robot.RunCleaningScriptAsync(operation, levels, ct);

        if (!verify)
        {
            report($"{operation} gönderildi: {reply}");
            return;
        }

        if (await WaitForOperationAsync(operation, ct))
        {
            report($"{operation} çalışıyor.");
            return;
        }

        // Bilinen hata: script eski işlemde (WashEnd) takılı kalıp yeni komutu yok sayabiliyor.
        // Elle yaptığın "start, stop, tekrar start" işini otomatik yapıyoruz (bir kez).
        report("Script yeni işlemi almadı. Görev iptal edilip komut yeniden gönderiliyor...");
        await _robot.CancelAsync();
        await Task.Delay(1000, ct);
        await _robot.RunCleaningScriptAsync(operation, levels, ct);

        if (await WaitForOperationAsync(operation, ct))
        {
            report($"{operation} ikinci denemede çalıştı.");
            return;
        }

        throw new SeerException(
            $"{operation} komutu robotta uygulanmadı (script işlemi almadı)." +
            await DescribeAlertsAsync(ct) +
            " Gerekirse Roboshop'tan elle start-stop-start yapıp tekrar dene.");
    }

    /// <summary>Robotun o anki uyarıları (örn. "Doesn't support key: ...") hata mesajına eklenir.</summary>
    private async Task<string> DescribeAlertsAsync(CancellationToken ct)
    {
        try
        {
            var status = await _robot.GetCleaningStatusAsync(ct);
            return status.Alerts.Count == 0 ? "" : " Robot uyarısı: " + string.Join(" | ", status.Alerts) + ".";
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return "";
        }
    }

    /// <summary>Scriptin kendi tuttuğu işlem adı istenen işleme dönene kadar bekler.</summary>
    private async Task<bool> WaitForOperationAsync(string operation, CancellationToken ct)
    {
        var started = DateTime.UtcNow;
        while (DateTime.UtcNow - started < VerifyTimeout)
        {
            await Task.Delay(VerifyPoll, ct);
            var status = await _robot.GetCleaningStatusAsync(ct);
            if (string.Equals(status.ScriptOperation, operation, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private static void Validate(CleaningLevels l)
    {
        static bool Percent(int v) => v is >= 0 and <= 100;

        if (!Percent(l.BrushPower) || !Percent(l.SuckPower) || !Percent(l.JetPower))
            throw new SeerException("Güçler 0 ile 100 arasında olmalı.");

        if (l.PushRodLength < CleaningConfig.MinPushRodLength || l.PushRodLength > CleaningConfig.MaxPushRodLength)
            throw new SeerException(
                $"Fırça yüksekliği {CleaningConfig.MinPushRodLength}-{CleaningConfig.MaxPushRodLength} arasında olmalı.");
    }
}
