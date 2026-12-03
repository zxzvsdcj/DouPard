using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using DouPard.Interop;
using DouPard.Models;
using Point = System.Windows.Point;

namespace DouPard.Services;

/// <summary>前台应用识别与图标提取。</summary>
public static class AppInfo
{
    private static readonly Dictionary<string, BitmapSource?> IconCache = new(StringComparer.OrdinalIgnoreCase);

    public static TargetApp GetForeground()
    {
        var hwnd = NativeMethods.GetForegroundWindow();
        return FromWindow(hwnd);
    }

    public static TargetApp FromPoint(Point screenPoint)
    {
        var pt = new NativeMethods.POINT { X = (int)screenPoint.X, Y = (int)screenPoint.Y };
        var hwnd = NativeMethods.WindowFromPoint(pt);
        if (hwnd != IntPtr.Zero) hwnd = NativeMethods.GetAncestor(hwnd, NativeMethods.GA_ROOT);
        return FromWindow(hwnd);
    }

    public static TargetApp FromWindow(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return TargetApp.Unknown;

        NativeMethods.GetWindowThreadProcessId(hwnd, out uint pid);
        if (pid == 0) return TargetApp.Unknown;

        try
        {
            using var process = Process.GetProcessById((int)pid);
            var path = TryGetExecutablePath(process);
            var display = TryGetDisplayName(process, path);
            return new TargetApp
            {
                ProcessId = (int)pid,
                ProcessName = process.ProcessName,
                DisplayName = display,
                ExecutablePath = path
            };
        }
        catch
        {
            return new TargetApp { ProcessId = (int)pid, ProcessName = "", DisplayName = "应用" };
        }
    }

    public static bool IsOwnProcess(TargetApp app) =>
        app.ProcessId == Environment.ProcessId ||
        string.Equals(app.ProcessName, "DouPard", StringComparison.OrdinalIgnoreCase);

    public static BitmapSource? GetIcon(TargetApp app, int size = 32)
    {
        if (string.IsNullOrEmpty(app.ExecutablePath) || !File.Exists(app.ExecutablePath)) return null;
        if (IconCache.TryGetValue(app.ExecutablePath, out var cached)) return cached;

        BitmapSource? source = null;
        try
        {
            using var icon = Icon.ExtractAssociatedIcon(app.ExecutablePath);
            if (icon is not null)
            {
                source = Imaging.CreateBitmapSourceFromHIcon(
                    icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromWidthAndHeight(size, size));
                source.Freeze();
            }
        }
        catch
        {
            source = null;
        }

        IconCache[app.ExecutablePath] = source;
        return source;
    }

    private static string TryGetExecutablePath(Process process)
    {
        try
        {
            return process.MainModule?.FileName ?? "";
        }
        catch
        {
            return "";
        }
    }

    private static string TryGetDisplayName(Process process, string path)
    {
        try
        {
            if (!string.IsNullOrEmpty(path) && File.Exists(path))
            {
                var description = FileVersionInfo.GetVersionInfo(path).FileDescription;
                if (!string.IsNullOrWhiteSpace(description)) return description.Trim();
            }
        }
        catch
        {
            // 版本信息不可读时退回进程名
        }

        var name = process.ProcessName;
        return string.IsNullOrWhiteSpace(name) ? "应用" : name;
    }
}
