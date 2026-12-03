using System.Collections.ObjectModel;
using System.IO;

namespace DouPard.Services;

/// <summary>运行日志（内存环形 + 落盘），对应 macOS 版 logLines。</summary>
public sealed class LogCenter
{
    public static LogCenter Shared { get; } = new();

    private const int MaxLines = 160;
    private readonly object _gate = new();

    public ObservableCollection<string> Lines { get; } = new();

    public event Action? Changed;

    public string LogFilePath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DouPard", "doupard.log");

    private LogCenter()
    {
        Lines.CollectionChanged += (_, _) => Changed?.Invoke();
    }

    public void Info(string message) => Append("INFO", message);
    public void Warn(string message) => Append("WARN", message);
    public void Error(string message) => Append("ERR ", message);

    /// <summary>诊断细节：设置 DOUPARD_TRACE=1 时才会写入日志，平时保持安静。</summary>
    private static readonly bool TraceEnabled =
        Environment.GetEnvironmentVariable("DOUPARD_TRACE") is "1" or "true" or "TRUE";

    public void Trace(string message)
    {
        if (TraceEnabled) Append("TRACE", message);
    }

    public string Tail(int count)
    {
        lock (_gate)
        {
            return string.Join(Environment.NewLine, Lines.TakeLast(count));
        }
    }

    private void Append(string level, string message)
    {
        var line = $"[{DateTime.Now:HH:mm:ss}] {level} {message}";
        lock (_gate)
        {
            Lines.Add(line);
            while (Lines.Count > MaxLines) Lines.RemoveAt(0);
        }

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LogFilePath)!);
            File.AppendAllText(LogFilePath, line + Environment.NewLine);
        }
        catch
        {
            // 日志落盘失败不阻塞功能
        }
    }
}
