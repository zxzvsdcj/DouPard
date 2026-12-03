using System.Threading;
using System.Windows;
using System.Windows.Threading;

namespace DouPard.Services;

/// <summary>剪贴板读写（自动切到 UI 线程，带重试与内容快照恢复）。</summary>
public static class ClipboardService
{
    public static uint SequenceNumber => Interop.NativeMethods.GetClipboardSequenceNumber();

    private static Dispatcher Dispatcher =>
        Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher;

    public static void RunOnUi(Action action)
    {
        var dispatcher = Dispatcher;
        if (dispatcher.CheckAccess()) action();
        else dispatcher.Invoke(action, DispatcherPriority.Send);
    }

    public static T RunOnUi<T>(Func<T> func)
    {
        var dispatcher = Dispatcher;
        return dispatcher.CheckAccess() ? func() : dispatcher.Invoke(func, DispatcherPriority.Send);
    }

    public static string? GetText()
    {
        return RunOnUi(() =>
        {
            for (int attempt = 0; attempt < 5; attempt++)
            {
                try
                {
                    return Clipboard.ContainsText() ? Clipboard.GetText() : null;
                }
                catch (Exception)
                {
                    Thread.Sleep(20);
                }
            }
            return null;
        });
    }

    public static bool SetText(string text)
    {
        return RunOnUi(() =>
        {
            for (int attempt = 0; attempt < 5; attempt++)
            {
                try
                {
                    Clipboard.SetText(text);
                    return true;
                }
                catch (Exception)
                {
                    Thread.Sleep(25);
                }
            }
            LogCenter.Shared.Warn("写入剪贴板失败");
            return false;
        });
    }

    /// <summary>快照当前剪贴板（优先保留完整数据对象，失败时退回纯文本）。</summary>
    public static IDataObject? Snapshot()
    {
        return RunOnUi(() =>
        {
            for (int attempt = 0; attempt < 5; attempt++)
            {
                try
                {
                    return Clipboard.GetDataObject();
                }
                catch (Exception)
                {
                    Thread.Sleep(20);
                }
            }
            return null;
        });
    }

    public static void Restore(IDataObject? snapshot, string? fallbackText)
    {
        if (snapshot is null)
        {
            if (!string.IsNullOrEmpty(fallbackText)) SetText(fallbackText);
            return;
        }

        RunOnUi(() =>
        {
            for (int attempt = 0; attempt < 5; attempt++)
            {
                try
                {
                    Clipboard.SetDataObject(snapshot, true);
                    return;
                }
                catch (Exception)
                {
                    Thread.Sleep(25);
                }
            }
            if (!string.IsNullOrEmpty(fallbackText)) SetText(fallbackText);
        });
    }

    /// <summary>等待剪贴板序号变化并读取文本（用于模拟 Ctrl+C 后取词）。</summary>
    public static bool TryWaitForNewText(uint previousSequence, TimeSpan timeout, out string text)
    {
        text = "";
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            if (SequenceNumber != previousSequence)
            {
                var value = GetText();
                if (!string.IsNullOrWhiteSpace(value))
                {
                    text = value;
                    return true;
                }
            }
            Thread.Sleep(10);
        }
        return false;
    }
}
