namespace SeerRobotControlPanel.Models;

/// <summary>
/// Tüm port ve API numaraları TEK yerde. Başka hiçbir yerde sayı yazılmaz,
/// hepsi buradan çekilir. Robot dokümanına göre değişirse sadece burayı düzenle.
/// </summary>
public static class SeerEndpoints
{
    // ---- Portlar ----
    public const int StatePort = 19204;
    public const int ControlPort = 19205;
    public const int NavigationPort = 19206;
    public const int OtherPort = 19210;   // çevre birimleri: DO/DI, ses, kaldırıcı...

    // ---- Durum (State) ----
    public static readonly SeerEndpoint Pose = new("Konum", StatePort, 1004);
    public static readonly SeerEndpoint Battery = new("Batarya", StatePort, 1007);
    public static readonly SeerEndpoint NavStatus = new("Navigasyon durumu", StatePort, 1020);
    public static readonly SeerEndpoint AllStatus = new("Tüm durum", StatePort, 1100);

    // ---- Kontrol (Control) ----
    public static readonly SeerEndpoint StopOpenLoop = new("Açık çevrim durdur", ControlPort, 2000);
    public static readonly SeerEndpoint Motion = new("Hareket", ControlPort, 2010);

    // ---- Navigasyon (Navigation) ----
    public static readonly SeerEndpoint Pause = new("Duraklat", NavigationPort, 3001);
    public static readonly SeerEndpoint Resume = new("Devam", NavigationPort, 3002);
    public static readonly SeerEndpoint Cancel = new("Görevi iptal", NavigationPort, 3003);
    public static readonly SeerEndpoint GoTo = new("Noktaya git", NavigationPort, 3051);
}
