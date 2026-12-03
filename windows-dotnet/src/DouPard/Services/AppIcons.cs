using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DouPard.Models;
using DouPard.Services;
using System.Windows.Interop;

namespace DouPard.Services;

/// <summary>图标加载：窗口图标、托盘图标、目标进程图标。</summary>
public static class AppIcons
{
    private static BitmapSource? _windowIcon;
    private static System.Drawing.Icon? _trayIcon;
    private static readonly Dictionary<string, BitmapSource?> ProcessIconCache = new(StringComparer.OrdinalIgnoreCase);

    public static BitmapSource? WindowIcon
    {
        get
        {
            if (_windowIcon is not null) return _windowIcon;
            try
            {
                using var stream = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/app.ico"))?.Stream;
                if (stream is not null)
                {
                    var frame = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                    frame.Freeze();
                    _windowIcon = frame;
                }
            }
            catch
            {
                // 图标缺失时退回无图标窗口
            }

            return _windowIcon;
        }
    }

    public static System.Drawing.Icon? TrayIcon
    {
        get
        {
            if (_trayIcon is not null) return _trayIcon;
            try
            {
                using var stream = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/app.ico"))?.Stream;
                if (stream is not null) _trayIcon = new System.Drawing.Icon(stream);
            }
            catch
            {
                // 托盘图标缺失时使用系统默认
            }

            return _trayIcon;
        }
    }

    public static ImageSource? ForTargetApp(TargetApp? app, int size = 22)
    {
        if (app is null) return null;
        var key = (app.ExecutablePath ?? "") + "|" + size;
        if (ProcessIconCache.TryGetValue(key, out var cached)) return cached;

        BitmapSource? bitmap = null;
        try
        {
            bitmap = AppInfo.GetIcon(app, size);
            if (bitmap is not null && bitmap.CanFreeze) bitmap.Freeze();
        }
        catch
        {
            bitmap = null;
        }

        ProcessIconCache[key] = bitmap;
        return bitmap;
    }
}
