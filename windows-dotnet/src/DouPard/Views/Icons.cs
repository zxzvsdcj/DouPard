using System.Windows;
using System.Windows.Media;

namespace DouPard.Views;

/// <summary>内置图标：24×24 视口的手写路径，避免依赖图标字体。</summary>
public static class Icons
{
    private static readonly Dictionary<string, string> PathData = new(StringComparer.OrdinalIgnoreCase)
    {
        ["sparkles"] = "M12 2.6 L13.9 9.4 L20.7 11.3 L13.9 13.2 L12 20 L10.1 13.2 L3.3 11.3 L10.1 9.4 Z",
        ["translate"] =
            "M3.5 6.5 H13.5 M8.5 6.5 V4.2 M5.8 6.5 C5.8 10.6 8.2 13.6 11.6 15 " +
            "M13 6.5 C13 10 11 13 8 14.6 M13.6 20.2 L17.2 11.4 L20.8 20.2 M14.9 17.2 H19.5",
        ["lightbulb"] = "M12 3.2 A5.8 5.8 0 0 1 15.4 13.4 V15.6 H8.6 V13.4 A5.8 5.8 0 0 1 12 3.2 Z M9.6 18.6 H14.4",
        ["list"] = "M4.5 7 H19.5 M4.5 12 H19.5 M4.5 17 H13.5",
        ["globe"] =
            "M12 3.2 A8.8 8.8 0 1 0 12 20.8 A8.8 8.8 0 1 0 12 3.2 Z M3.4 12 H20.6 " +
            "M12 3.2 C15.2 7 15.2 17 12 20.8 C8.8 17 8.8 7 12 3.2 Z",
        ["wand"] = "M4.5 19.5 L13.5 10.5 M11.8 4.2 L12.6 6.8 M17.6 5.4 L15.9 7.1 M19.8 11.6 L17.2 11.6 M8.2 4.6 L7.4 7.2",
        ["speaker"] =
            "M4 9.6 H7.2 L11.4 5.6 V18.4 L7.2 14.4 H4 Z M15.2 9.4 A4 4 0 0 1 15.2 14.6 " +
            "M17.8 6.8 A8 8 0 0 1 17.8 17.2",
        ["copy"] = "M9 9 H18.5 V20 H9 Z M6 15 H4.5 V4 H14 V6",
        ["book"] =
            "M5 4.5 H10.5 A2 2 0 0 1 12 6.5 A2 2 0 0 1 13.5 4.5 H19 V18 H13.5 A1.8 1.8 0 0 0 12 19.8 " +
            "A1.8 1.8 0 0 0 10.5 18 H5 Z M12 6.5 V19.8",
        ["bubble"] = "M4 6.5 H20 V16 H12 L7.5 19.5 V16 H4 Z",
        ["seal"] =
            "M12 3.2 L14.6 5.4 L18 5 L18.4 8.4 L20.6 11 L18.4 13.6 L18 17 L14.6 16.6 L12 18.8 " +
            "L9.4 16.6 L6 17 L5.6 13.6 L3.4 11 L5.6 8.4 L6 5 L9.4 5.4 Z M9 11.2 L11.2 13.4 L15.2 9.2",
        ["code"] = "M9 7.5 L4.5 12 L9 16.5 M15 7.5 L19.5 12 L15 16.5",
        ["search_zoom"] =
            "M10 4 A6 6 0 1 0 10 16 A6 6 0 1 0 10 4 Z M14.8 14.8 L18.2 18.2 " +
            "M17.5 16.2 V21.2 M15 18.7 H20",
        ["zoom_in"] =
            "M10 4 A6 6 0 1 0 10 16 A6 6 0 1 0 10 4 Z M14.8 14.8 L19.8 19.8 " +
            "M10 6.9 V13.1 M6.9 10 H13.1",
        ["tag"] = "M4.5 3.5 H13.5 L20.5 11 L13.5 18.5 H4.5 Z M8.3 6.2 A1.3 1.3 0 1 0 8.3 6.3 Z",
        ["check"] = "M5 12.5 L9.8 17.2 L19 6.8",
        ["arrow_up"] = "M12 19 V5.5 M6.5 11 L12 5.5 L17.5 11",
        ["arrow_right"] = "M5 12 H18.5 M12.5 6 L18.5 12 L12.5 18",
        ["pin"] = "M12 3.5 V14 M8 7.5 H16 M9.5 14 H14.5 L13 20.5 H11 Z",
        ["refresh"] = "M20 12 A8 8 0 1 1 16.4 5.1 M20.5 4 V9.5 H15",
        ["close"] = "M6.5 6.5 L17.5 17.5 M17.5 6.5 L6.5 17.5",
        ["thumbs_up"] = "M7 10.5 V19.5 M7 10.5 L11 3.5 C12.4 3.5 13.2 4.6 12.8 6 L12 9 H17.6 A1.8 1.8 0 0 1 19.3 11 L18 18.4 A2 2 0 0 1 16 20 H7",
        ["thumbs_down"] = "M7 13.5 V4.5 M7 13.5 L11 20.5 C12.4 20.5 13.2 19.4 12.8 18 L12 15 H17.6 A1.8 1.8 0 0 0 19.3 13 L18 5.6 A2 2 0 0 0 16 4 H7",
        ["insert"] = "M4 6.5 H12 M4 12 H9 M4 17.5 H12 M17 5.5 V18.5 M13.5 15 L17 18.5 L20.5 15",
        ["swap"] = "M4 8.5 H16 M12 4.5 L16 8.5 L12 12.5 M20 15.5 H8 M12 19.5 L8 15.5 L12 11.5",
        ["grip"] = "M9 7 A1 1 0 1 0 9 9 A1 1 0 1 0 9 7 Z M15 7 A1 1 0 1 0 15 9 A1 1 0 1 0 15 7 Z M9 11 A1 1 0 1 0 9 13 A1 1 0 1 0 9 11 Z M15 11 A1 1 0 1 0 15 13 A1 1 0 1 0 15 13 Z M9 15 A1 1 0 1 0 9 17 A1 1 0 1 0 9 15 Z M15 15 A1 1 0 1 0 15 17 A1 1 0 1 0 15 15 Z",
        ["plus"] = "M12 5.5 V18.5 M5.5 12 H18.5",
        ["trash"] = "M5.5 7.5 H18.5 M9 7.5 V4.8 H15 V7.5 M7 7.5 L8 20 H16 L17 7.5",
        ["pencil"] = "M4.5 19.5 L5.5 15 L15.5 5 L19 8.5 L9 18.5 Z",
        ["ellipsis"] = "M6 12 A1.4 1.4 0 1 0 6 12.1 Z M12 12 A1.4 1.4 0 1 0 12 12.1 Z M18 12 A1.4 1.4 0 1 0 18 12.1 Z"
    };

    private static readonly HashSet<string> FilledIcons = new(StringComparer.OrdinalIgnoreCase)
    {
        "sparkles", "ellipsis"
    };

    private static readonly Dictionary<string, Geometry> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static bool IsFilled(string? key) => key is not null && FilledIcons.Contains(key);

    public static Geometry Get(string? key)
    {
        var name = string.IsNullOrWhiteSpace(key) ? "sparkles" : key!;
        if (Cache.TryGetValue(name, out var cached)) return cached;

        var data = PathData.TryGetValue(name, out var found) ? found : PathData["sparkles"];
        var geometry = Geometry.Parse(data);
        geometry.Freeze();
        Cache[name] = geometry;
        return geometry;
    }
}

/// <summary>矢量图标控件：按 24×24 视口等比缩放绘制。</summary>
public sealed class IconView : FrameworkElement
{
    public static readonly DependencyProperty IconProperty = DependencyProperty.Register(
        nameof(Icon), typeof(string), typeof(IconView),
        new FrameworkPropertyMetadata("sparkles", FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty IconBrushProperty = DependencyProperty.Register(
        nameof(IconBrush), typeof(Brush), typeof(IconView),
        new FrameworkPropertyMetadata(Brushes.Black, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty StrokeThicknessProperty = DependencyProperty.Register(
        nameof(StrokeThickness), typeof(double), typeof(IconView),
        new FrameworkPropertyMetadata(1.7, FrameworkPropertyMetadataOptions.AffectsRender));

    public string Icon
    {
        get => (string)GetValue(IconProperty);
        set => SetValue(IconProperty, value);
    }

    public Brush IconBrush
    {
        get => (Brush)GetValue(IconBrushProperty);
        set => SetValue(IconBrushProperty, value);
    }

    public double StrokeThickness
    {
        get => (double)GetValue(StrokeThicknessProperty);
        set => SetValue(StrokeThicknessProperty, value);
    }

    public IconView()
    {
        SnapsToDevicePixels = true;
        IsHitTestVisible = false;
    }

    protected override void OnRender(DrawingContext dc)
    {
        var size = Math.Min(ActualWidth, ActualHeight);
        if (size <= 0) return;

        var geometry = Icons.Get(Icon);
        var scale = size / 24.0;
        var offsetX = (ActualWidth - size) / 2;
        var offsetY = (ActualHeight - size) / 2;

        dc.PushTransform(new TranslateTransform(offsetX, offsetY));
        dc.PushTransform(new ScaleTransform(scale, scale));

        if (Icons.IsFilled(Icon))
        {
            dc.DrawGeometry(IconBrush, null, geometry);
        }
        else
        {
            var pen = new Pen(IconBrush, StrokeThickness)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round,
                LineJoin = PenLineJoin.Round
            };
            pen.Freeze();
            dc.DrawGeometry(null, pen, geometry);
        }

        dc.Pop();
        dc.Pop();
    }
}
