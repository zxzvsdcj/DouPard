using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace DouPard.Services;

/// <summary>智能 OCR 取词：截取光标附近区域并用 Windows.Media.Ocr 识别。</summary>
public sealed class OcrService
{
    private static readonly Lazy<bool> Supported = new(() =>
    {
        try
        {
            return OcrEngine.TryCreateFromUserProfileLanguages() is not null;
        }
        catch
        {
            return false;
        }
    });

    private readonly OcrEngine? _engine;

    /// <summary>当前系统是否具备可用的 OCR 引擎（含中文语言包）。</summary>
    public static bool IsSupported => Supported.Value;

    public OcrService()
    {
        try
        {
            _engine = OcrEngine.TryCreateFromUserProfileLanguages();
        }
        catch (Exception ex)
        {
            LogCenter.Shared.Warn($"OCR 引擎初始化失败：{ex.Message}");
        }
    }

    public bool IsAvailable => _engine is not null;

    /// <summary>识别屏幕区域（物理像素）。双击时以光标为中心取小块，拖选时按矩形外扩。</summary>
    public async Task<string?> RecognizeAsync(Rectangle region, CancellationToken cancellationToken = default)
    {
        if (_engine is null) return null;
        if (region.Width < 8 || region.Height < 8) return null;

        try
        {
            using var bitmap = CaptureRegion(region);
            if (bitmap is null) return null;

            using var softwareBitmap = ToSoftwareBitmap(bitmap);
            var result = await _engine.RecognizeAsync(softwareBitmap).AsTask(cancellationToken);
            var text = string.Join(Environment.NewLine,
                result.Lines.Select(l => string.Concat(l.Words.Select(w => w.Text))));
            return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (Exception ex)
        {
            LogCenter.Shared.Warn($"OCR 识别失败：{ex.Message}");
            return null;
        }
    }

    private static Bitmap? CaptureRegion(Rectangle region)
    {
        try
        {
            var bitmap = new Bitmap(region.Width, region.Height, PixelFormat.Format32bppArgb);
            using var graphics = Graphics.FromImage(bitmap);
            graphics.CopyFromScreen(region.Left, region.Top, 0, 0, region.Size, CopyPixelOperation.SourceCopy);
            return bitmap;
        }
        catch (Exception ex)
        {
            LogCenter.Shared.Warn($"屏幕截取失败：{ex.Message}");
            return null;
        }
    }

    private static SoftwareBitmap ToSoftwareBitmap(Bitmap bitmap)
    {
        var rect = new Rectangle(0, 0, bitmap.Width, bitmap.Height);
        var data = bitmap.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            int stride = Math.Abs(data.Stride);
            var buffer = new byte[stride * bitmap.Height];
            for (int y = 0; y < bitmap.Height; y++)
            {
                Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), buffer, y * stride, stride);
            }

            using var stream = new InMemoryRandomAccessStream();
            using (var writer = new DataWriter(stream))
            {
                writer.WriteBytes(buffer);
                var ibuffer = writer.DetachBuffer();
                return SoftwareBitmap.CreateCopyFromBuffer(
                    ibuffer, BitmapPixelFormat.Bgra8, bitmap.Width, bitmap.Height, BitmapAlphaMode.Premultiplied);
            }
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
    }
}
