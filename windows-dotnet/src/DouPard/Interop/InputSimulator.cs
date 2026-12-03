using System.Runtime.InteropServices;

namespace DouPard.Interop;

/// <summary>键盘输入注入：复制 / 粘贴 / 方向键 / 回车。</summary>
public static class InputSimulator
{
    public static void SendCtrlC() => SendChord(NativeMethods.VK_CONTROL, NativeMethods.VK_C);
    public static void SendCtrlV() => SendChord(NativeMethods.VK_CONTROL, NativeMethods.VK_V);
    public static void SendCtrlA() => SendChord(NativeMethods.VK_CONTROL, NativeMethods.VK_A);
    public static void SendRightArrow() => SendKey(NativeMethods.VK_RIGHT);
    public static void SendEnter() => SendKey(NativeMethods.VK_RETURN);

    public static void SendChord(ushort modifier, ushort key)
    {
        var inputs = new[]
        {
            KeyInput(modifier, down: true),
            KeyInput(key, down: true),
            KeyInput(key, down: false),
            KeyInput(modifier, down: false)
        };
        Send(inputs);
    }

    public static void SendKey(ushort vk)
    {
        Send(new[] { KeyInput(vk, down: true), KeyInput(vk, down: false) });
    }

    private static void Send(NativeMethods.INPUT[] inputs)
    {
        var sent = NativeMethods.SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<NativeMethods.INPUT>());
        if (sent != inputs.Length)
        {
            Services.LogCenter.Shared.Warn($"SendInput 未完全送达（{sent}/{inputs.Length}）");
        }
    }

    private static NativeMethods.INPUT KeyInput(ushort vk, bool down) => new()
    {
        type = NativeMethods.INPUT_KEYBOARD,
        union = new NativeMethods.INPUTUNION
        {
            ki = new NativeMethods.KEYBDINPUT
            {
                wVk = vk,
                wScan = 0,
                dwFlags = down ? 0u : NativeMethods.KEYEVENTF_KEYUP,
                time = 0,
                dwExtraInfo = IntPtr.Zero
            }
        }
    };
}
