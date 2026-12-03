using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using DouPard.Services;

namespace DouPard.Interop;

/// <summary>窗口外观：无激活浮层、亚克力毛玻璃、圆角裁剪、工作区定位。</summary>
public static class WindowEffects
{
    private static readonly Dictionary<IntPtr, bool> AcrylicApplied = new();

    public static IntPtr HandleOf(Window window) => new WindowInteropHelper(window).Handle;

    /// <summary>WS_EX_NOACTIVATE + WS_EX_TOOLWINDOW：点击不抢焦点、不进 Alt+Tab。</summary>
    public static void MakeNonActivating(Window window)
    {
        var hwnd = HandleOf(window);
        if (hwnd == IntPtr.Zero) return;

        var ex = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE).ToInt64();
        ex |= NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TOOLWINDOW;
        NativeMethods.SetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE, new IntPtr(ex));
    }

    public static void MakeToolWindow(Window window)
    {
        var hwnd = HandleOf(window);
        if (hwnd == IntPtr.Zero) return;
        var ex = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE).ToInt64();
        ex |= NativeMethods.WS_EX_TOOLWINDOW;
        ex &= ~(long)NativeMethods.WS_EX_APPWINDOW;
        NativeMethods.SetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE, new IntPtr(ex));
    }

    /// <summary>
    /// 给窗口加毛玻璃背景。先试 Win11 22H2+ 的系统亚克力（DWMWA_SYSTEMBACKDROP_TYPE），
    /// 失败回退到 Win10 1803+ 的 SetWindowCompositionAttribute 亚克力。
    /// </summary>
    public static bool TryApplyAcrylic(Window window, Color tint, bool dark, double cornerRadiusDip = 14)
    {
        var hwnd = HandleOf(window);
        if (hwnd == IntPtr.Zero) return false;

        var source = HwndSource.FromHwnd(hwnd);
        if (source?.CompositionTarget is not null)
        {
            // 让 WPF 的 D3D 表面保持透明，毛玻璃才能透出来
            source.CompositionTarget.BackgroundColor = Colors.Transparent;
        }

        var margins = new NativeMethods.MARGINS { Left = -1, Right = -1, Top = -1, Bottom = -1 };
        NativeMethods.DwmExtendFrameIntoClientArea(hwnd, ref margins);

        bool ok = false;
        if (Environment.OSVersion.Version.Build >= 22621)
        {
            int backdrop = NativeMethods.DWMSBT_TRANSIENTWINDOW;
            ok = NativeMethods.DwmSetWindowAttribute(hwnd, NativeMethods.DWMWA_SYSTEMBACKDROP_TYPE, ref backdrop, sizeof(int)) == 0;
        }

        if (!ok)
        {
            int gradient = (tint.A << 24) | (tint.B << 16) | (tint.G << 8) | tint.R;
            var accent = new NativeMethods.ACCENTPOLICY
            {
                AccentState = NativeMethods.ACCENT_ENABLE_ACRYLICBLURBEHIND,
                AccentFlags = 2,
                GradientColor = gradient,
                AnimationId = 0
            };
            var size = Marshal.SizeOf<NativeMethods.ACCENTPOLICY>();
            var ptr = Marshal.AllocHGlobal(size);
            try
            {
                Marshal.StructureToPtr(accent, ptr, false);
                var data = new NativeMethods.WINDOWCOMPOSITIONATTRIBDATA
                {
                    Attribute = NativeMethods.WCA_ACCENT_POLICY,
                    Data = ptr,
                    SizeOfData = size
                };
                ok = NativeMethods.SetWindowCompositionAttribute(hwnd, ref data) != 0;
            }
            finally
            {
                Marshal.FreeHGlobal(ptr);
            }
        }

        int darkMode = dark ? 1 : 0;
        NativeMethods.DwmSetWindowAttribute(hwnd, NativeMethods.DWMWA_USE_IMMERSIVE_DARK_MODE, ref darkMode, sizeof(int));

        AcrylicApplied[hwnd] = ok;
        if (!ok)
        {
            LogCenter.Shared.Warn("系统不支持毛玻璃背景，已使用纯色兜底");
        }

        ApplyRoundedRegion(window, cornerRadiusDip);
        return ok;
    }

    /// <summary>用窗口区域把方角窗口裁成圆角（系统 backdrop 不受 DWMWA_CORNER_PREFERENCE 影响）。</summary>
    public static void ApplyRoundedRegion(Window window, double cornerRadiusDip)
    {
        var hwnd = HandleOf(window);
        if (hwnd == IntPtr.Zero) return;
        if (window.ActualWidth <= 0 || window.ActualHeight <= 0) return;

        var dpi = VisualTreeHelper.GetDpi(window);
        int w = (int)Math.Round(window.ActualWidth * dpi.DpiScaleX);
        int h = (int)Math.Round(window.ActualHeight * dpi.DpiScaleY);
        int r = (int)Math.Round(cornerRadiusDip * Math.Max(dpi.DpiScaleX, dpi.DpiScaleY));

        var region = NativeMethods.CreateRoundRectRgn(0, 0, w + 1, h + 1, r * 2, r * 2);
        if (region == IntPtr.Zero) return;
        if (NativeMethods.SetWindowRgn(hwnd, region, true) == 0)
        {
            NativeMethods.DeleteObject(region);
        }
    }

    /// <summary>光标所在显示器的工作区（DIP）。</summary>
    public static Rect GetWorkAreaDip(Point screenPoint)
    {
        var pt = new NativeMethods.POINT { X = (int)Math.Round(screenPoint.X), Y = (int)Math.Round(screenPoint.Y) };
        var monitor = NativeMethods.MonitorFromPoint(pt, NativeMethods.MONITOR_DEFAULTTONEAREST);
        if (monitor == IntPtr.Zero)
        {
            return new Rect(0, 0, SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight);
        }

        var info = new NativeMethods.MONITORINFO { cbSize = Marshal.SizeOf<NativeMethods.MONITORINFO>() };
        if (!NativeMethods.GetMonitorInfo(monitor, ref info))
        {
            return new Rect(0, 0, SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight);
        }

        double scale = 1.0;
        if (NativeMethods.GetDpiForMonitor(monitor, 0, out uint dpiX, out _) == 0 && dpiX > 0)
        {
            scale = dpiX / 96.0;
        }

        return new Rect(
            info.rcWork.Left / scale,
            info.rcWork.Top / scale,
            info.rcWork.Width / scale,
            info.rcWork.Height / scale);
    }

    /// <summary>把 DIP 窗口坐标换算成物理像素坐标（用于 GetWindowRect 对比）。</summary>
    public static Rect GetWindowRectDip(Window window)
    {
        var hwnd = HandleOf(window);
        if (hwnd == IntPtr.Zero || !NativeMethods.GetWindowRect(hwnd, out var rect))
        {
            return Rect.Empty;
        }

        var dpi = VisualTreeHelper.GetDpi(window);
        return new Rect(
            rect.Left / dpi.DpiScaleX,
            rect.Top / dpi.DpiScaleY,
            rect.Width / dpi.DpiScaleX,
            rect.Height / dpi.DpiScaleY);
    }

    public static double GetDpiScale(Window window)
    {
        var dpi = VisualTreeHelper.GetDpi(window);
        return dpi.DpiScaleX;
    }
}
