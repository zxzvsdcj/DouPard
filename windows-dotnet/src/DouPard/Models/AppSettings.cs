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

    /// <summary>工具栏常驻技能：IsToolbar=true 的启用技能全部展示，不足 4 个时按技能顺序补足。</summary>
    public List<SelectionSkill> PrimarySkills
    {
        get
        {
            var enabled = Skills.Where(s => s.IsEnabled).ToList();
            var pinned = enabled.Where(s => s.IsToolbar).ToList();
            if (pinned.Count >= 4) return pinned;
            return enabled.Take(4).ToList();
        }
    }

    /// <summary>「更多」菜单：启用技能中超出工具栏展示范围的其余项。</summary>
    public List<SelectionSkill> OverflowSkills =>
        PrimarySkills.Count == 0
            ? new List<SelectionSkill>()
            : Skills.Where(s => s.IsEnabled && !PrimarySkills.Contains(s)).ToList();

    public bool IsAppDisabled(string processName) =>
        DisabledApps.Any(a => string.Equals(a.ProcessName, processName, StringComparison.OrdinalIgnoreCase));
}
