namespace DouPard.Models;

public enum ToolbarAppearance
{
    Intuitive,
    Minimal
}

public enum ExtractionMode
{
    TextOnly,
    Smart
}

public sealed class DisabledAppEntry
{
    public string ProcessName { get; set; } = "";
    public string DisplayName { get; set; } = "";
}

/// <summary>持久化设置，落盘于 %APPDATA%\DouPard\settings.json。</summary>
public sealed class AppSettings
{
    public bool Enabled { get; set; } = true;
    public ToolbarAppearance ToolbarAppearance { get; set; } = ToolbarAppearance.Intuitive;
    public bool AutoCopy { get; set; }
    public bool AutoCheckInOnLaunch { get; set; } = true;
    public ExtractionMode ExtractionMode { get; set; } = ExtractionMode.TextOnly;
    public bool ShowTrayIcon { get; set; } = true;
    public double ToolbarAutoHideSeconds { get; set; } = 6.0;
    public List<SelectionSkill> Skills { get; set; } = SelectionSkill.CreateDefaults();
    public List<DisabledAppEntry> DisabledApps { get; set; } = new();
    public string LastCheckInDay { get; set; } = "";

    public AppSettings Clone()
    {
        var json = System.Text.Json.JsonSerializer.Serialize(this);
        return System.Text.Json.JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings();
    }

    public List<SelectionSkill> PrimarySkills =>
        Skills.Where(s => s.IsEnabled).Take(4).ToList();

    public List<SelectionSkill> OverflowSkills =>
        Skills.Where(s => s.IsEnabled).Skip(4).ToList();

    public bool IsAppDisabled(string processName) =>
        DisabledApps.Any(a => string.Equals(a.ProcessName, processName, StringComparison.OrdinalIgnoreCase));
}
