using System.Runtime.InteropServices;
using System.Windows;

namespace DouPard.Interop;

public readonly record struct MouseHookEvent(Point ScreenPoint, bool IsDoubleClick, int ClickCount);

/// <summary>全局低级鼠标 / 键盘钩子（独立消息循环线程，回调只做记录不做重活）。</summary>
public sealed class GlobalHooks : IDisposable
{
    private readonly object _gate = new();
    private Thread? _thread;
    private uint _threadId;
    private IntPtr _mouseHook = IntPtr.Zero;
    private IntPtr _keyboardHook = IntPtr.Zero;
    private NativeMethods.LowLevelProc? _mouseProc;
    private NativeMethods.LowLevelProc? _keyboardProc;
    private volatile bool _running;

    private long _lastDownTick;
    private Point _lastDownPoint;
    private int _clickCount;
    private bool _pendingDoubleClick;

    /// <summary>按键（Esc）时是否需要上报，用于工具栏 / 结果小窗的 Esc 关闭。</summary>
    public volatile bool WatchEscape;

    public event Action<MouseHookEvent>? LeftButtonDown;
    public event Action<MouseHookEvent>? LeftButtonUp;
    public event Action<Point>? RightButtonDown;
    public event Action? EscapePressed;

    /// <summary>判断某个屏幕点是否落在本进程自己的窗口上（浮层点击不应触发划词）。</summary>
    public Func<Point, bool>? IsOwnSurface { get; set; }

    public void Start()
    {
        if (_running) return;
        _running = true;
        _thread = new Thread(ThreadProc)
        {
            IsBackground = true,
            Name = "DouPard.InputHooks"
        };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
    }

    public void Dispose()
    {
        if (!_running) return;
        _running = false;
        if (_threadId != 0)
        {
            NativeMethods.PostThreadMessage(_threadId, NativeMethods.WM_QUIT, IntPtr.Zero, IntPtr.Zero);
        }
        _thread?.Join(1500);
    }

    private void ThreadProc()
    {
        _threadId = NativeMethods.GetCurrentThreadId();
        _mouseProc = MouseCallback;
        _keyboardProc = KeyboardCallback;

        var module = NativeMethods.GetModuleHandle(null);
        _mouseHook = NativeMethods.SetWindowsHookEx(NativeMethods.WH_MOUSE_LL, _mouseProc, module, 0);
        _keyboardHook = NativeMethods.SetWindowsHookEx(NativeMethods.WH_KEYBOARD_LL, _keyboardProc, module, 0);

        if (_mouseHook == IntPtr.Zero)
        {
            Services.LogCenter.Shared.Error($"鼠标钩子安装失败：{Marshal.GetLastWin32Error()}");
        }
        if (_keyboardHook == IntPtr.Zero)
        {
            Services.LogCenter.Shared.Warn($"键盘钩子安装失败：{Marshal.GetLastWin32Error()}");
        }

        while (NativeMethods.GetMessage(out var msg, IntPtr.Zero, 0, 0))
        {
            NativeMethods.TranslateMessage(ref msg);
            NativeMethods.DispatchMessage(ref msg);
        }

        if (_mouseHook != IntPtr.Zero) NativeMethods.UnhookWindowsHookEx(_mouseHook);
        if (_keyboardHook != IntPtr.Zero) NativeMethods.UnhookWindowsHookEx(_keyboardHook);
        _mouseHook = IntPtr.Zero;
        _keyboardHook = IntPtr.Zero;
    }

    private IntPtr MouseCallback(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code < 0) return NativeMethods.CallNextHookEx(_mouseHook, code, wParam, lParam);

        try
        {
            var data = Marshal.PtrToStructure<NativeMethods.MSLLHOOKSTRUCT>(lParam);
            var point = new Point(data.pt.X, data.pt.Y);
            int message = wParam.ToInt32();

            bool own = IsOwnSurface?.Invoke(point) ?? false;
            if (own)
            {
                // 落在自己的浮层上：交给 WPF 正常处理
                return NativeMethods.CallNextHookEx(_mouseHook, code, wParam, lParam);
            }

            switch (message)
            {
                case NativeMethods.WM_LBUTTONDOWN:
                {
                    var now = Environment.TickCount64;
                    var dx = point.X - _lastDownPoint.X;
                    var dy = point.Y - _lastDownPoint.Y;
                    var isNear = Math.Sqrt(dx * dx + dy * dy) < 6;
                    if (now - _lastDownTick < 420 && isNear)
                    {
                        _clickCount = Math.Min(_clickCount + 1, 3);
                    }
                    else
                    {
                        _clickCount = 1;
                    }

                    _lastDownTick = now;
                    _lastDownPoint = point;
                    _pendingDoubleClick = _clickCount >= 2;

                    LeftButtonDown?.Invoke(new MouseHookEvent(point, _pendingDoubleClick, _clickCount));
                    break;
                }
                case NativeMethods.WM_LBUTTONUP:
                    LeftButtonUp?.Invoke(new MouseHookEvent(point, _pendingDoubleClick, _clickCount));
                    break;
                case NativeMethods.WM_RBUTTONDOWN:
                    RightButtonDown?.Invoke(point);
                    break;
            }
        }
        catch (Exception ex)
        {
            Services.LogCenter.Shared.Warn($"鼠标钩子异常：{ex.Message}");
        }

        return NativeMethods.CallNextHookEx(_mouseHook, code, wParam, lParam);
    }

    private IntPtr KeyboardCallback(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code < 0) return NativeMethods.CallNextHookEx(_keyboardHook, code, wParam, lParam);

        try
        {
            int message = wParam.ToInt32();
            if (WatchEscape && (message == NativeMethods.WM_KEYDOWN || message == NativeMethods.WM_SYSKEYDOWN))
            {
                var data = Marshal.PtrToStructure<NativeMethods.KBDLLHOOKSTRUCT>(lParam);
                if (data.vkCode == NativeMethods.VK_ESCAPE)
                {
                    EscapePressed?.Invoke();
                }
            }
        }
        catch
        {
            // 忽略钩子内部异常
        }

        return NativeMethods.CallNextHookEx(_keyboardHook, code, wParam, lParam);
    }
}
