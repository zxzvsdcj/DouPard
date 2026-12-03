using System.Windows.Automation;

namespace DouPard.Services;

/// <summary>UI Automation 取词：读取焦点控件的 TextPattern 选中文本（对应 macOS 的 AXSelectedText）。</summary>
public static class UiaTextReader
{
    /// <summary>带超时的取词，避免目标应用无响应时卡住整个划词流程。</summary>
    public static string? TryReadSelection(TimeSpan timeout)
    {
        string? result = null;
        var task = Task.Run(() =>
        {
            try
            {
                var focused = AutomationElement.FocusedElement;
                if (focused is null) return;

                if (focused.TryGetCurrentPattern(TextPattern.Pattern, out var patternObj) &&
                    patternObj is TextPattern textPattern)
                {
                    var ranges = textPattern.GetSelection();
                    if (ranges is { Length: > 0 })
                    {
                        var parts = ranges.Select(r =>
                        {
                            try { return r.GetText(-1); }
                            catch { return string.Empty; }
                        });
                        var text = string.Concat(parts);
                        if (!string.IsNullOrWhiteSpace(text)) result = text;
                    }
                }
            }
            catch (ElementNotAvailableException)
            {
                // 焦点已切换，忽略
            }
            catch (InvalidOperationException)
            {
                // 目标不支持 TextPattern
            }
            catch (Exception ex)
            {
                LogCenter.Shared.Warn($"UIA 取词失败：{ex.GetType().Name}");
            }
        });

        try
        {
            if (!task.Wait(timeout)) return null;
        }
        catch
        {
            return null;
        }

        return result;
    }
}
