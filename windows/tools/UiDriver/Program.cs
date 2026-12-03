using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Automation;

namespace UiDriver;

/// <summary>
/// 开发期 UI 驱动：用于自动化验证斗豹划词的界面（dump 树、按名称点击、截取窗口）。
/// 不属于发布产物，仅供本地调试与回归脚本使用。
/// </summary>
internal static class Program
{
    private const int SwRestore = 9;

    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] private static extern void mouse_event(uint flags, int dx, int dy, uint data, IntPtr extra);

    private const uint MouseEventLeftDown = 0x0002;
    private const uint MouseEventLeftUp = 0x0004;

    private static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        var command = args.Length > 0 ? args[0].ToLowerInvariant() : "dump";
        var processName = GetOption(args, "--process") ?? "DouPard";

        var process = Process.GetProcessesByName(processName).FirstOrDefault();
        if (process is null)
        {
            Console.Error.WriteLine($"未找到进程 {processName}");
            return 2;
        }

        var root = AutomationElement.RootElement;
        var condition = new PropertyCondition(AutomationElement.ProcessIdProperty, process.Id);
        var windows = root.FindAll(TreeScope.Children, condition);

        switch (command)
        {
            case "dump":
            {
                var depth = args.Length > 1 && int.TryParse(args[1], out var d) ? d : 8;
                foreach (AutomationElement window in windows)
                {
                    Console.WriteLine($"[window] {Describe(window)}");
                    Walk(window, 1, depth);
                }
                return 0;
            }

            case "click":
            {
                if (args.Length < 2)
                {
                    Console.Error.WriteLine("用法：UiDriver click <名称|自动化Id> [--index N]");
                    return 1;
                }

                var index = int.TryParse(GetOption(args, "--index"), out var i) ? i : 0;
                var match = args[1];
                var hits = new List<AutomationElement>();
                foreach (AutomationElement window in windows) Collect(window, match, hits);

                if (hits.Count <= index)
                {
                    Console.Error.WriteLine($"未找到目标（匹配 {hits.Count} 个）：{match}");
                    return 3;
                }

                var target = hits[index];
                Console.WriteLine($"点击 {Describe(target)}");
                return Activate(target) ? 0 : 4;
            }

            case "rect":
            {
                foreach (AutomationElement window in windows)
                {
                    var rect = window.Current.BoundingRectangle;
                    Console.WriteLine($"{window.Current.Name}\t{rect.X},{rect.Y},{rect.Width},{rect.Height}");
                }
                return 0;
            }

            case "focus":
            {
                foreach (AutomationElement window in windows)
                {
                    var handle = new IntPtr(window.Current.NativeWindowHandle);
                    ShowWindow(handle, SwRestore);
                    SetForegroundWindow(handle);
                }
                return 0;
            }

            default:
                Console.Error.WriteLine("命令：dump [depth] | click <name> [--index N] | rect | focus");
                return 1;
        }
    }

    private static void Walk(AutomationElement element, int depth, int maxDepth)
    {
        if (depth > maxDepth) return;

        AutomationElementCollection children;
        try
        {
            children = element.FindAll(TreeScope.Children, Condition.TrueCondition);
        }
        catch (ElementNotAvailableException)
        {
            return;
        }

        foreach (AutomationElement child in children)
        {
            if (child.Current.IsOffscreen) continue;
            Console.WriteLine($"{new string(' ', depth * 2)}{Describe(child)}");
            Walk(child, depth + 1, maxDepth);
        }
    }

    private static void Collect(AutomationElement element, string match, List<AutomationElement> hits)
    {
        string name, id;
        try
        {
            if (element.Current.IsOffscreen) return;
            name = element.Current.Name;
            id = element.Current.AutomationId;
        }
        catch (ElementNotAvailableException)
        {
            return;
        }

        if (string.Equals(name, match, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(id, match, StringComparison.OrdinalIgnoreCase))
        {
            hits.Add(element);
        }

        AutomationElementCollection children;
        try
        {
            children = element.FindAll(TreeScope.Children, Condition.TrueCondition);
        }
        catch (ElementNotAvailableException)
        {
            return;
        }

        foreach (AutomationElement child in children) Collect(child, match, hits);
    }

    private static bool Activate(AutomationElement target)
    {
        try
        {
            if (target.TryGetCurrentPattern(InvokePattern.Pattern, out var invoke))
            {
                ((InvokePattern)invoke).Invoke();
                return true;
            }
        }
        catch (ElementNotAvailableException) { }

        try
        {
            if (target.TryGetCurrentPattern(SelectionItemPattern.Pattern, out var select))
            {
                ((SelectionItemPattern)select).Select();
                return true;
            }
        }
        catch (ElementNotAvailableException) { }

        try
        {
            if (target.TryGetCurrentPattern(TogglePattern.Pattern, out var toggle))
            {
                ((TogglePattern)toggle).Toggle();
                return true;
            }
        }
        catch (ElementNotAvailableException) { }

        try
        {
            var point = target.GetClickablePoint();
            SetCursorPos((int)point.X, (int)point.Y);
            Thread.Sleep(40);
            mouse_event(MouseEventLeftDown, 0, 0, 0, IntPtr.Zero);
            Thread.Sleep(30);
            mouse_event(MouseEventLeftUp, 0, 0, 0, IntPtr.Zero);
            return true;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"点击失败：{ex.Message}");
            return false;
        }
    }

    private static string Describe(AutomationElement element)
    {
        try
        {
            var current = element.Current;
            var name = string.IsNullOrEmpty(current.Name) ? "-" : current.Name;
            var id = string.IsNullOrEmpty(current.AutomationId) ? "" : $" #{current.AutomationId}";
            return $"{current.ControlType.ProgrammaticName.Replace("ControlType.", "")} \"{name}\"{id}";
        }
        catch (ElementNotAvailableException)
        {
            return "Unavailable";
        }
    }

    private static string? GetOption(string[] args, string name)
    {
        for (var i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase)) return args[i + 1];
        }
        return null;
    }
}
