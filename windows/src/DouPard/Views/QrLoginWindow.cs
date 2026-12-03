using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DouPard.Models;
using DouPard.Services;

namespace DouPard.Views;

/// <summary>扫码登录豆包：展示二维码并跟踪扫描状态。</summary>
public sealed class QrLoginWindow : Window
{
    private readonly AppController _app;
    private readonly Image _qrImage;
    private readonly Border _qrFrame;
    private readonly TextBlock _stateText;
    private readonly TextBlock _hintText;
    private readonly Button _refreshButton;
    private bool _closingForLogin;

    private static readonly Brush BrandBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x29, 0x73, 0xFA)));
    private static readonly Brush PrimaryBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x1D, 0x1D, 0x1F)));
    private static readonly Brush SecondaryBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x6E, 0x6E, 0x73)));
    private static readonly Brush TertiaryBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x9A, 0x9A, 0xA0)));
    private static readonly Brush SuccessBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x2F, 0xB0, 0x5A)));

    public QrLoginWindow(AppController app)
    {
        _app = app;

        Title = "扫码登录豆包";
        Width = 360;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Brushes.White;
        FontFamily = new FontFamily("Microsoft YaHei UI");
        Icon = AppIcons.WindowIcon;
        UseLayoutRounding = true;

        _qrImage = new Image
        {
            Width = 178,
            Height = 178,
            Stretch = Stretch.Uniform,
            SnapsToDevicePixels = true,
            Visibility = Visibility.Collapsed
        };
        RenderOptions.SetBitmapScalingMode(_qrImage, BitmapScalingMode.NearestNeighbor);

        _qrFrame = new Border
        {
            Width = 204,
            Height = 204,
            CornerRadius = new CornerRadius(14),
            Background = Brushes.White,
            BorderBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xEC, 0xEC, 0xEF))),
            BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Center,
            Child = _qrImage
        };

        _stateText = new TextBlock
        {
            Text = "正在获取二维码…",
            FontSize = 12.5,
            Foreground = PrimaryBrush,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 14, 0, 0),
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap
        };

        _hintText = new TextBlock
        {
            Text = "打开手机豆包 / 抖音，使用「扫一扫」确认登录",
            FontSize = 11,
            Foreground = TertiaryBrush,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 6, 0, 0),
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap
        };

        _refreshButton = new Button
        {
            Content = "刷新二维码",
            Style = (Style)Application.Current.Resources["GhostButton"]
        };
        _refreshButton.Click += (_, _) => _app.StartQrLogin();

        var verifyButton = new Button
        {
            Content = "安全验证",
            Style = (Style)Application.Current.Resources["GhostButton"]
        };
        verifyButton.Click += (_, _) => _app.OpenVerifyWindow();

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 16, 0, 0)
        };
        buttons.Children.Add(_refreshButton);
        verifyButton.Margin = new Thickness(8, 0, 0, 0);
        buttons.Children.Add(verifyButton);

        var root = new StackPanel { Margin = new Thickness(26, 22, 26, 22) };
        root.Children.Add(new TextBlock
        {
            Text = "扫码登录豆包",
            FontSize = 16,
            FontWeight = FontWeights.SemiBold,
            Foreground = PrimaryBrush,
            HorizontalAlignment = HorizontalAlignment.Center
        });
        root.Children.Add(new TextBlock
        {
            Text = "登录后可对话、翻译与神经网络朗读",
            FontSize = 11.5,
            Foreground = SecondaryBrush,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 5, 0, 18)
        });
        root.Children.Add(_qrFrame);
        root.Children.Add(_stateText);
        root.Children.Add(_hintText);
        root.Children.Add(buttons);

        Content = root;

        _app.PropertyChanged += OnAppPropertyChanged;
        Closed += OnClosed;

        Loaded += (_, _) =>
        {
            if (_app.QrState.Phase is QrLoginPhase.Idle or QrLoginPhase.Failed or QrLoginPhase.Expired)
            {
                _app.StartQrLogin();
            }
            Render(_app.QrState);
        };
    }

    private void OnAppPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(AppController.QrState)) return;
        Dispatcher.BeginInvoke(new Action(() => Render(_app.QrState)));
    }

    private void Render(QrLoginState state)
    {
        switch (state.Phase)
        {
            case QrLoginPhase.Loading:
                _qrImage.Visibility = Visibility.Collapsed;
                _stateText.Text = "正在获取二维码…";
                _stateText.Foreground = SecondaryBrush;
                _hintText.Text = "打开手机豆包 / 抖音，使用「扫一扫」确认登录";
                _refreshButton.IsEnabled = false;
                break;

            case QrLoginPhase.Ready:
                var image = DecodeImage(state.ImageBase64);
                _qrImage.Source = image;
                _qrImage.Visibility = image is null ? Visibility.Collapsed : Visibility.Visible;
                _stateText.Text = image is null ? "二维码解析失败，请刷新" : "等待扫码…";
                _stateText.Foreground = SecondaryBrush;
                _hintText.Text = "打开手机豆包 / 抖音，使用「扫一扫」确认登录";
                _refreshButton.IsEnabled = true;
                break;

            case QrLoginPhase.Scanned:
                _stateText.Text = "已扫描，请在手机上确认登录";
                _stateText.Foreground = SuccessBrush;
                _refreshButton.IsEnabled = true;
                break;

            case QrLoginPhase.Confirmed:
                _closingForLogin = true;
                _stateText.Text = "登录成功";
                _stateText.Foreground = SuccessBrush;
                Close();
                break;

            case QrLoginPhase.Expired:
                _qrImage.Visibility = Visibility.Collapsed;
                _stateText.Text = string.IsNullOrWhiteSpace(state.Message) ? "二维码已过期" : state.Message;
                _stateText.Foreground = SecondaryBrush;
                _hintText.Text = "点击「刷新二维码」重新获取";
                _refreshButton.IsEnabled = true;
                break;

            case QrLoginPhase.Failed:
                _qrImage.Visibility = Visibility.Collapsed;
                _stateText.Text = string.IsNullOrWhiteSpace(state.Message) ? "二维码获取失败" : state.Message;
                _stateText.Foreground = Freeze(new SolidColorBrush(Color.FromRgb(0xC9, 0x6A, 0x1B)));
                _hintText.Text = "若反复失败，可先点「安全验证」完成滑块验证";
                _refreshButton.IsEnabled = true;
                break;

            default:
                _qrImage.Visibility = Visibility.Collapsed;
                _stateText.Text = "点击「刷新二维码」开始登录";
                _stateText.Foreground = SecondaryBrush;
                _refreshButton.IsEnabled = true;
                break;
        }
    }

    private static BitmapSource? DecodeImage(string? base64)
    {
        if (string.IsNullOrWhiteSpace(base64)) return null;

        try
        {
            // 服务端可能返回 data:image/png;base64, 前缀
            var comma = base64.IndexOf(',');
            if (comma >= 0 && base64.AsSpan(0, comma).Contains("base64", StringComparison.OrdinalIgnoreCase))
            {
                base64 = base64[(comma + 1)..];
            }

            var bytes = Convert.FromBase64String(base64);
            using var stream = new MemoryStream(bytes);
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.StreamSource = stream;
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
        catch
        {
            return null;
        }
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _app.PropertyChanged -= OnAppPropertyChanged;
        if (!_closingForLogin && _app.QrState.Phase != QrLoginPhase.Confirmed)
        {
            _app.CancelQrLogin();
        }
    }

    private static T Freeze<T>(T freezable) where T : Freezable
    {
        if (freezable.CanFreeze) freezable.Freeze();
        return freezable;
    }
}
