namespace SeerRobotControlPanel.Models;

/// <summary>Kayıtlı rota: ad + sırayla gidilecek Roboshop nokta ID'leri (LM1, LM2...).</summary>
public sealed class RobotRoute
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public List<string> Points { get; set; } = new();
}
