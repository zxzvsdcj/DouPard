using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using DouPard.Models;

namespace DouPard.Services;

/// <summary>设置持久化：%APPDATA%\DouPard\settings.json（原子写入 + 损坏自愈）。</summary>
public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private readonly object _gate = new();

    public string DirectoryPath { get; }
    public string FilePath { get; }

    public SettingsStore()
    {
        DirectoryPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DouPard");
        FilePath = Path.Combine(DirectoryPath, "settings.json");
    }

    public AppSettings Load()
    {
        lock (_gate)
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    var json = File.ReadAllText(FilePath);
                    var settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
                    if (settings is not null)
                    {
                        return Normalize(settings);
                    }
                }
            }
            catch (Exception ex)
            {
                LogCenter.Shared.Warn($"设置读取失败，已回退默认值：{ex.Message}");
                TryBackupCorrupt();
            }

            var fresh = Normalize(new AppSettings());
            Save(fresh);
            return fresh;
        }
    }

    public void Save(AppSettings settings)
    {
        lock (_gate)
        {
            try
            {
                Directory.CreateDirectory(DirectoryPath);
                var json = JsonSerializer.Serialize(settings, JsonOptions);
                var tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, json);
                File.Move(tmp, FilePath, overwrite: true);
            }
            catch (Exception ex)
            {
                LogCenter.Shared.Warn($"设置写入失败：{ex.Message}");
            }
        }
    }

    /// <summary>补齐内置技能 / 修正非法值，保证任何版本升级后结构完整。</summary>
    private static AppSettings Normalize(AppSettings settings)
    {
        settings.Skills ??= new List<SelectionSkill>();
        settings.DisabledApps ??= new List<DisabledAppEntry>();

        if (settings.Skills.Count == 0)
        {
            settings.Skills = SelectionSkill.CreateDefaults();
        }
        else
        {
            var defaults = SelectionSkill.CreateDefaults();
            foreach (var builtin in defaults)
            {
                var existing = settings.Skills.FirstOrDefault(s => s.Id == builtin.Id);
                if (existing is null)
                {
                    var index = defaults.IndexOf(builtin);
                    settings.Skills.Insert(Math.Min(index, settings.Skills.Count), builtin);
                }
                else
                {
                    existing.IsBuiltIn = true;
                    if (string.IsNullOrEmpty(existing.Name)) existing.Name = builtin.Name;
                    if (string.IsNullOrEmpty(existing.Icon)) existing.Icon = builtin.Icon;
                }
            }

            // 去掉未知行为枚举造成的空壳技能
            settings.Skills.RemoveAll(s => string.IsNullOrWhiteSpace(s.Id));

            // 旧存档（无 IsToolbar 字段）一次性迁移：按当前排序取前 4 个启用技能固定在工具栏
            if (settings.Skills.All(s => !s.IsToolbar))
            {
                foreach (var skill in settings.Skills.Where(s => s.IsEnabled).Take(4))
                {
                    skill.IsToolbar = true;
                }
            }
        }

        if (settings.Skills.All(s => !s.IsEnabled))
        {
            settings.Skills[0].IsEnabled = true;
        }

        settings.ToolbarAutoHideSeconds = Math.Clamp(settings.ToolbarAutoHideSeconds, 3, 30);
        settings.DisabledApps.RemoveAll(a => string.IsNullOrWhiteSpace(a.ProcessName));
        return settings;
    }

    private void TryBackupCorrupt()
    {
        try
        {
            if (!File.Exists(FilePath)) return;
            var backup = FilePath + $".corrupt-{DateTime.Now:yyyyMMddHHmmss}";
            File.Copy(FilePath, backup, overwrite: true);
            LogCenter.Shared.Warn($"已备份损坏的设置文件：{backup}");
        }
        catch
        {
            // 备份失败不影响启动
        }
    }
}
