
using SeerRobotControlPanel.Models;

namespace SeerRobotControlPanel.Services;

/// <summary>Rotanın hangi noktada olduğu (arayüze bildirmek için).</summary>
public sealed record RouteProgress(int Index, int Total, string PointId, int Lap);

/// <summary>
/// Rotayı sırayla çalıştırır: noktaya git, vardığını bekle, sonrakine geç.
/// Robot tek seferde tek hedef aldığı için varış, navigasyon durumundan (1020) anlaşılır.
/// </summary>
public sealed class RouteRunner
{
    private static readonly TimeSpan PollDelay = TimeSpan.FromMilliseconds(500);

    // GoTo gönderdikten sonra durum ekranı bir an ESKİ görevi gösterebilir.
    // Bu süre dolmadan, hiç "çalışıyor" görmediysek biten/hatalı durumları yok sayarız.
    private static readonly TimeSpan StartGrace = TimeSpan.FromSeconds(2.5);

    private readonly RobotService _robot;

    public RouteRunner(RobotService robot) => _robot = robot;

    /// <param name="shouldLoop">Tur bitince başa dönülsün mü? Her tur sonunda tekrar sorulur.</param>
    public async Task RunAsync(RobotRoute route, Func<bool> shouldLoop,
                               Action<RouteProgress> report, CancellationToken ct)
    {
        var points = route.Points.ToList();   // çalışırken liste değişse de bu tur etkilenmesin
        if (points.Count == 0) throw new SeerException("Rotada nokta yok.");

        int lap = 0;
        do
        {
            lap++;
            for (int i = 0; i < points.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                report(new RouteProgress(i, points.Count, points[i], lap));

                await _robot.GoToAsync(points[i], ct);
                await WaitForArrivalAsync(points[i], ct);
            }
        }
        while (shouldLoop());
    }

    private async Task WaitForArrivalAsync(string pointId, CancellationToken ct)
    {
        var started = DateTime.UtcNow;
        bool seenActive = false;

        while (true)
        {
            await Task.Delay(PollDelay, ct);

            var response = await _robot.GetNavStatusAsync(ct);
            var status = (RobotNavStatus)(response.Status ?? 0);
            bool settled = seenActive || DateTime.UtcNow - started > StartGrace;

            switch (status)
            {
                case RobotNavStatus.Waiting:
                case RobotNavStatus.Running:
                case RobotNavStatus.Suspended:   // duraklatıldı: beklemeye devam
                    seenActive = true;
                    break;

                case RobotNavStatus.Completed when settled:
                    return;

                case RobotNavStatus.None when seenActive:
                    return;                      // bazı yazılımlar bitince "görev yok" döner

                case RobotNavStatus.Failed when settled:
                    throw new SeerException($"{pointId} noktasına gidilemedi (robot görevi başarısız).");

                case RobotNavStatus.Canceled when settled:
                    throw new SeerException($"{pointId} görevi robot tarafında iptal edildi.");
            }
        }
    }
}
