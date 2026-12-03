using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using DouPard.Services;

namespace DouPard.Interop;

/// <summary>按物理像素摆放浮层窗口（跨多显示器 / 混合 DPI 时 WPF 的 Left/Top 不可靠）。</summary>
public static class ScreenPlacement
{
    public static double SystemScale()
    {
        try
        {
            var dpi = NativeMethods.GetDpiForSystem();
            return dpi > 0 ? dpi / 96.0 : 1.0;
        }
        catch
        {
            return 1.0;
        }
    }

    public static double ScaleAt(Point physicalPoint)
    {
        var monitor = NativeMethods.MonitorFromPoint(
            new NativeMethods.POINT { X = (int)Math.Round(physicalPoint.X), Y = (int)Math.Round(physicalPoint.Y) },
            NativeMethods.MONITOR_DEFAULTTONEAREST);
        if (monitor == IntPtr.Zero) return SystemScale();

        return NativeMethods.GetDpiForMonitor(monitor, 0, out var dpiX, out _) == 0 && dpiX > 0
            ? dpiX / 96.0
            : SystemScale();
    }

    public static Point CursorPhysical()
    {
        return NativeMethods.GetCursorPos(out var point)
            ? new Point(point.X, point.Y)
            : new Point(0, 0);
    }

    /// <summary>窗口当前物理矩形（像素）。</summary>
    public static Rect PhysicalBounds(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero || !NativeMethods.GetWindowRect(hwnd, out var rect)) return Rect.Empty;
        return new Rect(rect.Left, rect.Top, rect.Width, rect.Height);
    }

    /// <summary>光标所在显示器的工作区（物理像素）。</summary>
    public static Rect WorkAreaPhysical(Point physicalPoint)
    {
        var monitor = NativeMethods.MonitorFromPoint(
            new NativeMethods.POINT { X = (int)Math.Round(physicalPoint.X), Y = (int)Math.Round(physicalPoint.Y) },
            NativeMethods.MONITOR_DEFAULTTONEAREST);
        if (monitor == IntPtr.Zero)
        {
            var scale = SystemScale();
            return new Rect(0, 0, SystemParameters.PrimaryScreenWidth * scale, SystemParameters.PrimaryScreenHeight * scale);
        }

        var info = new NativeMethods.MONITORINFO { cbSize = Marshal.SizeOf<NativeMethods.MONITORINFO>() };
        if (!NativeMethods.GetMonitorInfo(monitor, ref info))
        {
            var scale = SystemScale();
            return new Rect(0, 0, SystemParameters.PrimaryScreenWidth * scale, SystemParameters.PrimaryScreenHeight * scale);
        }

        return new Rect(info.rcWork.Left, info.rcWork.Top, info.rcWork.Width, info.rcWork.Height);
    }

    public static void MoveTo(Window window, double leftPhysical, double topPhysical)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;
        NativeMethods.SetWindowPos(
            hwnd, IntPtr.Zero,
            (int)Math.Round(leftPhysical), (int)Math.Round(topPhysical),
            0, 0,
            NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE);
    }

    /// <summary>
    /// 在锚点附近摆放：默认出现在锚点上方，空间不足时翻到下方，并夹紧到工作区内。
    /// </summary>
    public static void PlaceNearAnchor(
        Window window,
        Point anchorPhysical,
        double gapDip = 14,
        double horizontalAlign = 0.5,
        bool allowFlipBelow = true,
        bool clampToWorkArea = true)
    {
        var bounds = PhysicalBounds(window);
        if (bounds.IsEmpty) return;

        var scale = ScaleAt(anchorPhysical);
        var gap = gapDip * scale;
        var work = WorkAreaPhysical(anchorPhysical);

        var left = anchorPhysical.X - bounds.Width * horizontalAlign;
        var top = anchorPhysical.Y - gap - bounds.Height;

        if (allowFlipBelow && top < work.Top + 4)
        {
            top = anchorPhysical.Y + gap;
        }

        if (clampToWorkArea)
        {
            left = Math.Clamp(left, work.Left + 4, Math.Max(work.Left + 4, work.Right - bounds.Width - 4));
            top = Math.Clamp(top, work.Top + 4, Math.Max(work.Top + 4, work.Bottom - bounds.Height - 4));
        }

        MoveTo(window, left, top);
    }

    /// <summary>以透明度 0 显示、摆放完成后再显现，避免出现在错误位置。</summary>
    public static void ShowThenReveal(Window window, Action place)
    {
        window.Opacity = 0;
        window.Show();
        window.UpdateLayout();
        place();
        window.Opacity = 1;
    }
}
