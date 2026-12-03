using System.Drawing;
using System.Windows;
using DouPard.Interop;
using DouPard.Models;
using Point = System.Windows.Point;

namespace DouPard.Services;

public enum CaptureMethod
{
    None,
    Uia,
    Clipboard,
    Ocr
}

public readonly record struct CaptureResult(string Text, CaptureMethod Method)
{
    public static CaptureResult Empty => new("", CaptureMethod.None);
    public bool HasText => !string.IsNullOrWhiteSpace(Text);
}

/// <summary>三级取词：UI Automation → 模拟 Ctrl+C → 智能 OCR（与 macOS 版一致）。</summary>
public sealed class SelectionCapture
{
    private readonly OcrService _ocr = new();

    public bool OcrAvailable => _ocr.IsAvailable;

    public async Task<CaptureResult> CaptureAsync(
        TargetApp app,
        Point anchor,
        Point dragStart,
        bool doubleClick,
        ExtractionMode mode,
        bool keepInClipboard)
    {
        // 1) UI Automation：无侵入读取焦点控件的选中文本
        var uiaText = UiaTextReader.TryReadSelection(TimeSpan.FromMilliseconds(220));
        if (!string.IsNullOrWhiteSpace(uiaText))
        {
            LogCenter.Shared.Info($"取词成功(UIA)：{Preview(uiaText)}");
            return new CaptureResult(uiaText.Trim(), CaptureMethod.Uia);
        }

        // 2) 模拟 Ctrl+C（备份并恢复原剪贴板）
        var clipboardText = TryCaptureViaClipboard(keepInClipboard);
        if (!string.IsNullOrWhiteSpace(clipboardText))
        {
            LogCenter.Shared.Info($"取词成功(剪贴板)：{Preview(clipboardText)}");
            return new CaptureResult(clipboardText.Trim(), CaptureMethod.Clipboard);
        }

        // 3) 智能 OCR：仅拖选模式、且系统 OCR 可用
        if (mode == ExtractionMode.Smart && !doubleClick && _ocr.IsAvailable)
        {
            var region = BuildOcrRegion(anchor, dragStart, doubleClick);
            var ocrText = await _ocr.RecognizeAsync(region);
            if (!string.IsNullOrWhiteSpace(ocrText))
            {
                LogCenter.Shared.Info($"取词成功(OCR)：{Preview(ocrText)}");
                return new CaptureResult(ocrText.Trim(), CaptureMethod.Ocr);
            }
        }

        LogCenter.Shared.Info("未取到选中文本");
        return CaptureResult.Empty;
    }

    private static string? TryCaptureViaClipboard(bool keepInClipboard)
    {
        var snapshot = ClipboardService.Snapshot();
        var originalText = snapshot is null ? null : SafeSnapshotText();
        uint sequence = ClipboardService.SequenceNumber;

        InputSimulator.SendCtrlC();

        if (!ClipboardService.TryWaitForNewText(sequence, TimeSpan.FromMilliseconds(220), out var text))
        {
            if (!keepInClipboard) ClipboardService.Restore(snapshot, originalText);
            return null;
        }

        if (!keepInClipboard)
        {
            ClipboardService.Restore(snapshot, originalText);
        }

        return text;

        static string? SafeSnapshotText()
        {
            try { return ClipboardService.GetText(); }
            catch { return null; }
        }
    }

    /// <summary>OCR 截图区域（物理像素）：双击取光标附近小块，拖选按包围盒外扩。</summary>
    public static Rectangle BuildOcrRegion(Point anchor, Point dragStart, bool doubleClick)
    {
        if (doubleClick)
        {
            const int width = 240, height = 56;
            return new Rectangle((int)anchor.X - width / 2, (int)anchor.Y - height / 2, width, height);
        }

        int left = (int)Math.Min(anchor.X, dragStart.X);
        int top = (int)Math.Min(anchor.Y, dragStart.Y);
        int right = (int)Math.Max(anchor.X, dragStart.X);
        int bottom = (int)Math.Max(anchor.Y, dragStart.Y);

        left -= 8;
        top -= 10;
        right += 16;
        bottom += 20;

        int widthPx = Math.Max(40, right - left);
        int heightPx = Math.Max(48, bottom - top);
        return new Rectangle(left, top, widthPx, heightPx);
    }

    private static string Preview(string text)
    {
        var single = text.Replace('\r', ' ').Replace('\n', ' ').Trim();
        return single.Length <= 28 ? single : single[..28] + "…";
    }
}
