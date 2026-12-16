namespace SeerRobotControlPanel.Models;

/// <summary>
/// Temizlik robotuna özel ayarlar. Alan adları robotun ham durum cevabından (API 1100),
/// script komutu ise Roboshop'taki görev verisinden ve script dosyasından çıkarıldı.
/// </summary>
public static class CleaningConfig
{
    // ---- Tank seviyeleri ----
    // Robot bunları 1100 cevabındaki "move_status_info" içinde (metin olarak gömülü JSON)
    // cleanRobot.cleanWaterLevel / wasteWaterLevel diye veriyor. Değerler zaten YÜZDE.
    public const string CleanWaterField = "cleanWaterLevel";
    public const string DirtyWaterField = "wasteWaterLevel";

    // true  -> robot 0..1 döndürüyor, false -> zaten yüzde döndürüyor (bu robot: false)
    public const bool TankLevelIsFraction = false;

    // ---- Canlı çalışma durumu (move_status_info > work_status), 0 = kapalı ----
    public const string BrushStateField = "brush_state";
    public const string SuckStateField = "suck_state";
    public const string JetPumpStateField = "jet_pump_state";
    public const string CleanValveStateField = "clean_valve_state";

    // ---- Temizlik scriptini çalıştırma ----
    // DİKKAT: Bu isteğin şekli Roboshop'taki göreve ve Seer dokümanına bakılarak TAHMİN edildi.
    // Doğrulamak için "Ham komut gönder" sayfasını kullan; robot hata verirse cevaptaki
    // err_msg'ye göre aşağıdaki değerleri düzelt.
    public static readonly SeerEndpoint RunScript =
        new("Temizlik script", SeerEndpoints.NavigationPort, 3051);

    // Robota "script çalıştır" diyen operation değeri (Roboshop görev verinde de bu yazıyor)
    public const string ScriptOperation = "Script";

    // Script dosyasının adı (Roboshop script editöründe sekme adı: clean_robot_2000.py).
    // Robot "script bulunamadı" derse klasör yolunu da ekle. Boş bırakılırsa gönderilmez.
    public const string ScriptName = "clean_robot_2000.py";

    // Argümanların konduğu anahtar. Robot "Scrip_targs" için "Doesn't support key" (52801)
    // uyarısı verdi, bu yüzden kaldırıldı. "script_args" için uyarı gelmedi.
    public static readonly string[] ScriptArgsKeys = { "script_args" };

    // ---- Script'in kabul ettiği sınırlar ----
    public const int MinPushRodLength = 44;   // fırça yüksekliği, dışındakini script hata sayar
    public const int MaxPushRodLength = 80;
}
