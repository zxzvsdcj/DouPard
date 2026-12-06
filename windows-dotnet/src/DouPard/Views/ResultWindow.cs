using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using DouPard.Interop;
using DouPard.Models;
using DouPard.Services;

namespace DouPard.Views;

/// <summary>深色结果小窗：SSE 流式回答、多轮追问、替换/插入/朗读/复制。</summary>
public sealed class ResultWindow : Window
{
    private static readonly Brush CardBrush = new SolidColorBrush(Color.FromArgb(0xF2, 0x21, 0x24, 0x29));
    private static readonly Brush TextPrimary = new SolidColorBrush(Color.FromArgb(0xF0, 0xFF, 0xFF, 0xFF));
    private static readonly Brush TextSecondary = new SolidColorBrush(Color.FromArgb(0x8C, 0xFF, 0xFF, 0xFF));
    private static readonly Brush TextTertiary = new SolidColorBrush(Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF));
    private static readonly Brush DividerBrush = new SolidColorBrush(Color.FromArgb(0x1F, 0xFF, 0xFF, 0xFF));
    private static readonly Brush BrandBrush = new SolidColorBrush(Color.FromRgb(0x4C, 0x8D, 0xFF));
    private static readonly Brush ChipBrush = new SolidColorBrush(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF));

    private readonly AppController _app;
    private readonly TextBlock _titleText;
    private readonly TextBlock _quoteText;
    private readonly Border _quoteBlock;
    private readonly Border _errorBanner;
    private readonly TextBlock _errorText;
    private readonly StackPanel _loadingRow;
    private readonly TextBlock _answerText;
    private readonly StackPanel _followUpPanel;
    private readonly StackPanel _answerStack;
    private readonly ScrollViewer _scroll;
    private readonly ProgressBar _spinner;
    private readonly StackPanel _actionBar;
    private readonly Border _followUpShell;
    private readonly TextBox _input;
    private readonly Image _appIcon;
    private readonly Menu _langMenu;
    private readonly TextBlock _toast;
    private readonly DispatcherTimer _toastTimer = new();

    private SelectionSkill? _skill;
    private TargetApp? _target;
    private Point _anchor;
    private string _selection = "";
    private string _prompt = "";
    private string _answer = "";
    private string _conversationId = "";
    private string _sectionId = "";
    private string? _streamId;
    private bool _streaming;
    private bool _pinned;
    private string _targetLang = "自动";
    private readonly List<(string Question, string Answer)> _history = new();

    public ResultWindow(AppController app)
    {
        _app = app;

        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Focusable = false;
        Topmost = true;
        Width = 460;
        Height = 360;
        MaxHeight = 620;
        ResizeMode = ResizeMode.NoResize;
        FontFamily = new FontFamily("Microsoft YaHei UI");
        FontSize = 13;
        UseLayoutRounding = true;

        _appIcon = new Image { Width = 20, Height = 20, Stretch = Stretch.Uniform };
        _titleText = new TextBlock
        {
            Text = "这里是我的回答",
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            Foreground = TextPrimary,
            VerticalAlignment = VerticalAlignment.Center
        };

        _spinner = new ProgressBar
        {
            IsIndeterminate = true,
            Width = 44,
            Height = 2.5,
            Foreground = BrandBrush,
            Background = new SolidColorBrush(Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(0),
            Visibility = Visibility.Collapsed,
            VerticalAlignment = VerticalAlignment.Center
        };

        _langMenu = BuildLanguageMenu();

        _quoteText = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxHeight = 60,
            FontSize = 12.5,
            LineHeight = 19,
            Foreground = TextSecondary
        };
        _quoteBlock = new Border
        {
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x47, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(2.5, 0, 0, 0),
            Padding = new Thickness(10, 1, 0, 1),
            Margin = new Thickness(0, 0, 0, 10),
            Child = _quoteText
        };

        _errorText = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            FontSize = 12.5,
            Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xC1, 0x7A))
        };
        _errorBanner = new Border
        {
            CornerRadius = new CornerRadius(9),
            Background = new SolidColorBrush(Color.FromArgb(0x24, 0xFF, 0xB0, 0x4A)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x3D, 0xFF, 0xB0, 0x4A)),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(10, 7, 10, 7),
            Margin = new Thickness(0, 0, 0, 10),
            Visibility = Visibility.Collapsed,
            Child = _errorText
        };

        _loadingRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 2, 0, 6),
            Visibility = Visibility.Collapsed
        };
        _loadingRow.Children.Add(new TextBlock
        {
            Text = "豆包正在思考…",
            FontSize = 12.5,
            Foreground = TextTertiary
        });

        _answerText = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            FontSize = 14.5,
            LineHeight = 23,
            LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
            Foreground = TextPrimary
        };

        _followUpPanel = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };

        _answerStack = new StackPanel();
        _answerStack.Children.Add(_quoteBlock);
        _answerStack.Children.Add(_errorBanner);
        _answerStack.Children.Add(_loadingRow);
        _answerStack.Children.Add(_answerText);
        _answerStack.Children.Add(_followUpPanel);

        _scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Padding = new Thickness(0, 0, 6, 0),
            Content = _answerStack
        };

        _actionBar = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 8, 0, 0)
        };

        _toast = new TextBlock
        {
            FontSize = 11.5,
            Foreground = new SolidColorBrush(Color.FromRgb(0x6E, 0xD8, 0x9A)),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 0, 0),
            Visibility = Visibility.Collapsed
        };
        _toastTimer.Tick += (_, _) =>
        {
            _toastTimer.Stop();
            _toast.Visibility = Visibility.Collapsed;
        };

        _input = new TextBox
        {
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Foreground = TextPrimary,
            CaretBrush = BrandBrush,
            FontSize = 13,
            VerticalContentAlignment = VerticalAlignment.Center,
            Padding = new Thickness(0),
            MaxLength = 2000
        };
        _input.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && !Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
            {
                e.Handled = true;
                SendFollowUp();
            }
        };
        var sendButton = BuildIconButton("arrow_up", "发送", () => SendFollowUp(), filled: true);
        sendButton.Width = 26;
        sendButton.Height = 26;
        sendButton.VerticalAlignment = VerticalAlignment.Center;
        sendButton.Margin = new Thickness(8, 0, 0, 0);

        var inputRow = new Grid();
        inputRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        inputRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(_input, 0);
        Grid.SetColumn(sendButton, 1);
        inputRow.Children.Add(_input);
        inputRow.Children.Add(sendButton);

        var idleShellBorder = new SolidColorBrush(Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF));
        _followUpShell = new Border
        {
            CornerRadius = new CornerRadius(11),
            Background = ChipBrush,
            BorderBrush = idleShellBorder,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(11, 7, 7, 7),
            Margin = new Thickness(0, 10, 0, 0),
            Child = inputRow
        };
        _input.GotKeyboardFocus += (_, _) => _followUpShell.BorderBrush = BrandBrush;
        _input.LostKeyboardFocus += (_, _) => _followUpShell.BorderBrush = idleShellBorder;

        var header = BuildHeader();
        var shell = BuildShell(header);

        Content = shell;

        Loaded += (_, _) =>
        {
            WindowEffects.MakeNonActivating(this);
            WindowEffects.ApplyRoundedRegion(this, 16);
        };

        Deactivated += (_, _) =>
        {
            if (_pinned) return;
            // 非激活窗口一般不会触发，保留兜底
        };
    }

    public bool IsPinned => _pinned;

    // ── 外壳 ────────────────────────────────────────────────────

    private Border BuildShell(FrameworkElement header)
    {
        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        Grid.SetRow(header, 0);
        grid.Children.Add(header);

        var body = new Border { Padding = new Thickness(16, 2, 12, 0), Child = _scroll };
        Grid.SetRow(body, 1);
        grid.Children.Add(body);

        var footer = new Border
        {
            Padding = new Thickness(16, 0, 12, 14),
            Child = new StackPanel
            {
                Children = { _actionBar, _followUpShell }
            }
        };
        Grid.SetRow(footer, 2);
        grid.Children.Add(footer);

        return new Border
        {
            CornerRadius = new CornerRadius(16),
            Background = CardBrush,
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x21, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            Effect = new DropShadowEffect
            {
                BlurRadius = 28,
                ShadowDepth = 6,
                Direction = 270,
                Opacity = 0.42,
                Color = Colors.Black
            },
            Child = grid
        };
    }

    private FrameworkElement BuildHeader()
    {
        var container = new StackPanel();

        var handle = new Border
        {
            Width = 26,
            Height = 2.5,
            CornerRadius = new CornerRadius(2),
            Background = new SolidColorBrush(Color.FromArgb(0x2E, 0xFF, 0xFF, 0xFF)),
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 7, 0, 0)
        };
        container.Children.Add(handle);

        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(14, 7, 10, 7)
        };

        var iconShell = new Border
        {
            Width = 24,
            Height = 24,
            CornerRadius = new CornerRadius(6),
            Background = ChipBrush,
            Child = _appIcon,
            VerticalAlignment = VerticalAlignment.Center
        };
        row.Children.Add(iconShell);

        _titleText.Margin = new Thickness(8, 0, 8, 0);
        row.Children.Add(_titleText);

        row.Children.Add(new Border
        {
            Width = 1,
            Height = 12,
            Background = DividerBrush,
            Margin = new Thickness(2, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Center
        });
        row.Children.Add(_spinner);
        row.Children.Add(_langMenu);

        var spacer = new Border { Width = 1 };
        row.Children.Add(spacer);

        var right = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right
        };

        var pinButton = BuildIconButton("pin", "置顶", TogglePin);
        right.Children.Add(pinButton);
        var closeButton = BuildIconButton("close", "关闭", Dismiss);
        right.Children.Add(closeButton);

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(row, 0);
        Grid.SetColumn(right, 1);
        grid.Children.Add(row);
        grid.Children.Add(right);
        container.Children.Add(grid);

        var headerShell = new Border { Child = container, Background = Brushes.Transparent };
        headerShell.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ButtonState == MouseButtonState.Pressed)
            {
                try { DragMove(); } catch { }
            }
        };
        return headerShell;
    }

    private Menu BuildLanguageMenu()
    {
        var menu = new Menu
        {
            Background = Brushes.Transparent,
            Foreground = TextSecondary,
            FontSize = 11.5,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 0, 0),
            Visibility = Visibility.Collapsed
        };

        var root = new MenuItem { Header = "自动互译", Foreground = TextSecondary, FontSize = 11.5 };
        foreach (var lang in new[] { "自动互译", "译为中文", "译为英文" })
        {
            var item = new MenuItem { Header = lang, FontSize = 11.5 };
            item.Click += (_, _) =>
            {
                _targetLang = lang switch
                {
                    "译为中文" => "中文",
                    "译为英文" => "英文",
                    _ => "自动"
                };
                root.Header = lang;
                Restart();
            };
            root.Items.Add(item);
        }

        menu.Items.Add(root);
        return menu;
    }

    private Border BuildIconButton(string icon, string tooltip, Action onClick, bool filled = false, bool small = false)
    {
        var size = small ? 24.0 : 26.0;
        var view = new IconView
        {
            Icon = icon,
            Width = filled ? 14 : 15,
            Height = filled ? 14 : 15,
            IconBrush = filled ? Brushes.White : TextSecondary,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center
        };

        var button = new Border
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(filled ? size / 2 : 7),
            Background = filled ? BrandBrush : Brushes.Transparent,
            Child = view,
            Cursor = Cursors.Hand,
            ToolTip = tooltip,
            Margin = new Thickness(1, 0, 1, 0),
            VerticalAlignment = VerticalAlignment.Center
        };

        button.MouseEnter += (_, _) =>
        {
            if (!filled) button.Background = ChipBrush;
        };
        button.MouseLeave += (_, _) =>
        {
            if (!filled) button.Background = Brushes.Transparent;
        };
        // 按下即标记已处理：避免 Down 事件冒泡到 header 的 DragMove()，
        // 否则会进入拖拽模态循环，把随后的 MouseLeftButtonUp 吞掉，onClick 永不触发
        button.MouseLeftButtonDown += (_, e) => e.Handled = true;
        button.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            onClick();
        };

        return button;
    }

    // ── 展示 ────────────────────────────────────────────────────

    public void Present(SelectionSkill skill, string selection, Point anchorPhysical, TargetApp? target)
    {
        _skill = skill;
        _selection = selection;
        _target = target;
        _anchor = anchorPhysical;
        _targetLang = "自动";
        _conversationId = "";
        _sectionId = "";
        _history.Clear();
        _followUpPanel.Children.Clear();

        _titleText.Text = skill.PopoverTitle;
        _quoteText.Text = selection;
        _quoteBlock.Visibility = string.IsNullOrWhiteSpace(selection) ? Visibility.Collapsed : Visibility.Visible;
        _errorBanner.Visibility = Visibility.Collapsed;
        _input.Text = "";
        _langMenu.Visibility = skill.Behavior == SkillBehavior.Translate ? Visibility.Visible : Visibility.Collapsed;
        _appIcon.Source = AppIcons.ForTargetApp(target, 20);

        RebuildActionBar();
        ShowAtAnchor();
        Restart();
    }

    public void SpeakDirectly(string text, Point anchorPhysical)
    {
        _anchor = anchorPhysical;
        _selection = text;
        _answer = text;
        _quoteText.Text = text;
        _quoteBlock.Visibility = Visibility.Visible;
        _answerText.Text = text;
        _errorBanner.Visibility = Visibility.Collapsed;
        _loadingRow.Visibility = Visibility.Collapsed;
        _titleText.Text = "朗读中";
        _langMenu.Visibility = Visibility.Collapsed;
        RebuildActionBar();
        ShowAtAnchor();
    }

    private void ShowAtAnchor()
    {
        void Place()
        {
            UpdateLayout();
            var height = Math.Min(ActualHeight <= 0 ? Height : ActualHeight, 620);
            Height = height;
            ScreenPlacement.PlaceNearAnchor(this, _anchor, 22, 0.35, allowFlipBelow: true);
            WindowEffects.ApplyRoundedRegion(this, 16);
        }

        if (IsVisible)
        {
            Place();
        }
        else
        {
            Opacity = 0;
            Show();
            Place();
            Opacity = 1;
        }
    }

    public void Dismiss()
    {
        AbortStream();
        _app.Speech.Stop();
        if (IsVisible) Hide();
    }

    // ── 流式 ────────────────────────────────────────────────────

    private void Restart()
    {
        if (_skill is null) return;

        AbortStream();
        _app.Speech.Stop();

        _answer = "";
        _answerText.Text = "";
        _errorBanner.Visibility = Visibility.Collapsed;
        _loadingRow.Visibility = Visibility.Visible;
        _spinner.Visibility = Visibility.Visible;
        _streaming = true;
        RebuildActionBar();

        if (!_app.IsLoggedIn)
        {
            // 未登录时豆包两条链路都会返回风控提示，直接引导登录更清楚
            ShowError("请先登录豆包账号后重试", needLogin: true);
            return;
        }

        if (_skill.Behavior == SkillBehavior.Translate)
        {
            _ = TranslateFirstAsync();
            return;
        }

        _prompt = _skill.BuildPrompt(_selection, _targetLang);
        StartStreaming(_prompt);
    }

    private async Task TranslateFirstAsync()
    {
        var langCode = _targetLang switch
        {
            "中文" => 1,
            "英文" => 2,
            _ => 0
        };

        var (text, error) = await _app.Bridge.QuickTranslateAsync(_selection, langCode);
        if (!string.IsNullOrEmpty(text))
        {
            _streaming = false;
            _loadingRow.Visibility = Visibility.Collapsed;
            _spinner.Visibility = Visibility.Collapsed;
            _answer = text!;
            _answerText.Text = text;
            RebuildActionBar();
            return;
        }

        if (!string.IsNullOrEmpty(error) && (error!.Contains("登录") || error.Contains("401") || error.Contains("710012001")))
        {
            ShowError("请先登录豆包账号后重试", needLogin: true);
            return;
        }

        // 快速翻译失败时回退到流式问答
        _prompt = _skill!.BuildPrompt(_selection, _targetLang);
        StartStreaming(_prompt);
    }

    private void StartStreaming(string prompt)
    {
        _loadingRow.Visibility = Visibility.Visible;
        _spinner.Visibility = Visibility.Visible;
        _streaming = true;

        _streamId = _app.Bridge.StartStream(prompt, _conversationId, _sectionId, new StreamCallbacks
        {
            OnDelta = delta => Dispatcher.Invoke(() => AppendDelta(delta)),
            OnMeta = (conversationId, sectionId, _) => Dispatcher.Invoke(() =>
            {
                if (!string.IsNullOrEmpty(conversationId)) _conversationId = conversationId!;
                if (!string.IsNullOrEmpty(sectionId)) _sectionId = sectionId!;
            }),
            OnComplete = full => Dispatcher.Invoke(() => FinishStream(full)),
            OnError = (code, message) => Dispatcher.Invoke(() => FailStream(code, message))
        });
    }

    private void AppendDelta(string delta)
    {
        if (!_streaming) return;
        _loadingRow.Visibility = Visibility.Collapsed;
        _answer += delta;
        _answerText.Text = _answer;
        _scroll.ScrollToEnd();
    }

    private void FinishStream(string full)
    {
        _streaming = false;
        _streamId = null;
        _loadingRow.Visibility = Visibility.Collapsed;
        _spinner.Visibility = Visibility.Collapsed;

        if (string.IsNullOrEmpty(_answer) && !string.IsNullOrEmpty(full)) _answer = full;
        _answerText.Text = _answer;

        if (string.IsNullOrWhiteSpace(_answer))
        {
            ShowError("未收到回复内容，请检查豆包登录状态后重试", needLogin: true);
        }

        RebuildActionBar();
        _scroll.ScrollToEnd();
    }

    private void FailStream(int code, string message)
    {
        _streaming = false;
        _streamId = null;
        _loadingRow.Visibility = Visibility.Collapsed;
        _spinner.Visibility = Visibility.Collapsed;

        if (code == 710012001 || code == 401 || message.Contains("登录"))
        {
            ShowError("请先登录豆包账号后重试", needLogin: true);
        }
        else
        {
            ShowError(string.IsNullOrWhiteSpace(message) ? $"请求失败({code})" : message, needLogin: false);
        }

        RebuildActionBar();
    }

    private void ShowError(string message, bool needLogin)
    {
        _streaming = false;
        _loadingRow.Visibility = Visibility.Collapsed;
        _spinner.Visibility = Visibility.Collapsed;
        _errorText.Text = message;
        _errorBanner.Visibility = Visibility.Visible;
        _errorBanner.Child = BuildErrorContent(message, needLogin);
        RebuildActionBar();
    }

    private FrameworkElement BuildErrorContent(string message, bool needLogin)
    {
        var stack = new StackPanel();
        stack.Children.Add(new TextBlock
        {
            Text = message,
            TextWrapping = TextWrapping.Wrap,
            FontSize = 12.5,
            Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xC1, 0x7A))
        });

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 6, 0, 0)
        };

        if (needLogin)
        {
            actions.Children.Add(BuildTextChip("去扫码登录", () => _app.ShowSettingsWindow()));
        }
        actions.Children.Add(BuildTextChip("重试", Restart));
        stack.Children.Add(actions);
        return stack;
    }

    private Border BuildTextChip(string text, Action onClick)
    {
        var chip = new Border
        {
            CornerRadius = new CornerRadius(7),
            Background = new SolidColorBrush(Color.FromArgb(0x2E, 0xFF, 0xFF, 0xFF)),
            Padding = new Thickness(9, 4, 9, 4),
            Margin = new Thickness(0, 0, 6, 0),
            Cursor = Cursors.Hand,
            Child = new TextBlock
            {
                Text = text,
                FontSize = 11.5,
                Foreground = TextPrimary
            }
        };
        chip.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            onClick();
        };
        return chip;
    }

    private void AbortStream()
    {
        if (_streamId is not null)
        {
            _app.Bridge.AbortStream(_streamId);
            _streamId = null;
        }

        _streaming = false;
    }

    // ── 操作栏 ──────────────────────────────────────────────────

    private void RebuildActionBar()
    {
        _actionBar.Children.Clear();

        _actionBar.Children.Add(BuildIconButton("swap", "替换选中", ReplaceSelection));
        _actionBar.Children.Add(BuildIconButton("insert", "插入下方", InsertBelow));
        _actionBar.Children.Add(BuildDivider());
        _actionBar.Children.Add(BuildIconButton("speaker", "朗读", () =>
        {
            if (!string.IsNullOrWhiteSpace(_answer)) _app.Speech.Speak(_answer);
        }));
        _actionBar.Children.Add(BuildIconButton("copy", "复制", CopyAnswer));
        _actionBar.Children.Add(BuildIconButton("refresh", "重新生成", Restart));
        _actionBar.Children.Add(BuildDivider());
        _actionBar.Children.Add(BuildIconButton("thumbs_up", "回答有帮助", () => ShowToast("感谢反馈")));
        _actionBar.Children.Add(BuildIconButton("thumbs_down", "回答需要改进", () => ShowToast("已记录，会持续优化")));
        _actionBar.Children.Add(_toast);
    }

    private FrameworkElement BuildDivider() => new Border
    {
        Width = 1,
        Height = 14,
        Background = DividerBrush,
        Margin = new Thickness(6, 0, 6, 0),
        VerticalAlignment = VerticalAlignment.Center
    };

    private void ShowToast(string message)
    {
        _toast.Text = message;
        _toast.Visibility = Visibility.Visible;
        _toastTimer.Stop();
        _toastTimer.Interval = TimeSpan.FromSeconds(1.8);
        _toastTimer.Start();
    }

    private void CopyAnswer()
    {
        if (string.IsNullOrWhiteSpace(_answer)) return;
        ClipboardService.SetText(_answer);
        ShowToast("已复制");
    }

    private void ReplaceSelection()
    {
        if (string.IsNullOrWhiteSpace(_answer)) return;
        PasteInto(_target, insertBelow: false);
        ShowToast("已替换选中");
    }

    private void InsertBelow()
    {
        if (string.IsNullOrWhiteSpace(_answer)) return;
        PasteInto(_target, insertBelow: true);
        ShowToast("已插入下方");
    }

    private async void PasteInto(TargetApp? target, bool insertBelow)
    {
        var snapshot = ClipboardService.Snapshot();
        ClipboardService.SetText(_answer);

        if (target is not null)
        {
            try
            {
                var process = Process.GetProcessById(target.ProcessId);
                if (process.MainWindowHandle != IntPtr.Zero)
                {
                    NativeMethods.SetForegroundWindow(process.MainWindowHandle);
                }
            }
            catch
            {
                // 目标进程已退出
            }
        }

        await Task.Delay(140);
        if (insertBelow)
        {
            InputSimulator.SendRightArrow();
            InputSimulator.SendEnter();
            await Task.Delay(60);
        }

        InputSimulator.SendCtrlV();
        await Task.Delay(250);
        ClipboardService.Restore(snapshot, _selection);
    }

    // ── 追问 ────────────────────────────────────────────────────

    private void SendFollowUp()
    {
        var question = _input.Text.Trim();
        if (question.Length == 0 || _streaming) return;

        _input.Text = "";
        AbortStream();

        var previous = _answer;
        if (!string.IsNullOrEmpty(previous)) _history.Add((question, previous));

        _followUpPanel.Children.Add(BuildFollowUpBlock(question, previous));

        _prompt = string.IsNullOrEmpty(_conversationId)
            ? $"背景原文：{_selection}\n上文回复：{previous}\n\n继续提问：{question}"
            : question;

        _answer = "";
        _answerText.Text = "";
        _errorBanner.Visibility = Visibility.Collapsed;
        StartStreaming(_prompt);
    }

    private FrameworkElement BuildFollowUpBlock(string question, string answer)
    {
        var stack = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };

        stack.Children.Add(new Border
        {
            BorderBrush = BrandBrush,
            BorderThickness = new Thickness(2.5, 0, 0, 0),
            Padding = new Thickness(10, 1, 0, 1),
            Margin = new Thickness(0, 0, 0, 6),
            Child = new TextBlock
            {
                Text = question,
                TextWrapping = TextWrapping.Wrap,
                FontSize = 12.5,
                LineHeight = 19,
                Foreground = TextSecondary
            }
        });

        if (!string.IsNullOrWhiteSpace(answer))
        {
            stack.Children.Add(new TextBlock
            {
                Text = answer,
                TextWrapping = TextWrapping.Wrap,
                FontSize = 13.5,
                LineHeight = 21,
                Foreground = TextSecondary
            });
        }

        return stack;
    }

    // ── 置顶 ────────────────────────────────────────────────────

    private void TogglePin()
    {
        _pinned = !_pinned;
        Topmost = true;
        ShowToast(_pinned ? "已置顶" : "已取消置顶");
    }
}
