using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using DouPard.Models;
using DouPard.Services;
using WinForms = System.Windows.Forms;

namespace DouPard.Views;

/// <summary>设置窗口：左侧导航 + 四个页面。</summary>
public partial class SettingsWindow : Window
{
    private readonly AppController _app;
    private bool _syncing;
    private QrLoginWindow? _qrWindow;
    private bool _logVisible;

    private static readonly Brush BrandBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x29, 0x73, 0xFA)));
    private static readonly Brush BrandSoftBrush = Freeze(new SolidColorBrush(Color.FromArgb(0x24, 0x29, 0x73, 0xFA)));
    private static readonly Brush PrimaryBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x1D, 0x1D, 0x1F)));
    private static readonly Brush SecondaryBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x6E, 0x6E, 0x73)));
    private static readonly Brush TertiaryBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x9A, 0x9A, 0xA0)));
    private static readonly Brush HoverBrush = Freeze(new SolidColorBrush(Color.FromArgb(0x12, 0, 0, 0)));
    private static readonly Brush RowBrush = Freeze(new SolidColorBrush(Color.FromArgb(0x0A, 0, 0, 0)));
    private static readonly Brush LineBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xE8, 0xE8, 0xEC)));
    private static readonly Brush WhiteBrush = Freeze(new SolidColorBrush(Colors.White));
    private static readonly Brush CardBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xF7, 0xF7, 0xF9)));

    public SettingsWindow(AppController app)
    {
        _app = app;
        InitializeComponent();
        Icon = AppIcons.WindowIcon;

        WireNavigation();
        WireSelectPage();
        WireSkillsPage();
        WireAccountPage();
        WireGeneralPage();
        WireLog();

        _app.PropertyChanged += OnAppPropertyChanged;
        _app.AccountChanged += RefreshAccountUi;
        _app.SkillsChanged += RebuildSkills;
        _app.CheckInChanged += RefreshCheckInUi;
        Closed += OnClosed;

        SyncFromModel();
        BuildPreviewCapsule();
        RebuildSkills();
        BuildDisabledApps();
        RefreshAccountUi();
        RefreshCheckInUi();
    }

    // ── 导航 ────────────────────────────────────────────────────

    private void WireNavigation()
    {
        NavSelect.Checked += (_, _) => ShowPage(PageSelect);
        NavSkills.Checked += (_, _) => ShowPage(PageSkills);
        NavAccount.Checked += (_, _) => ShowPage(PageAccount);
        NavGeneral.Checked += (_, _) => ShowPage(PageGeneral);
        SidebarAccount.MouseLeftButtonUp += (_, _) =>
        {
            NavAccount.IsChecked = true;
            if (!_app.IsLoggedIn) OpenQrWindow();
        };
    }

    private void ShowPage(UIElement page)
    {
        PageSelect.Visibility = ReferenceEquals(page, PageSelect) ? Visibility.Visible : Visibility.Collapsed;
        PageSkills.Visibility = ReferenceEquals(page, PageSkills) ? Visibility.Visible : Visibility.Collapsed;
        PageAccount.Visibility = ReferenceEquals(page, PageAccount) ? Visibility.Visible : Visibility.Collapsed;
        PageGeneral.Visibility = ReferenceEquals(page, PageGeneral) ? Visibility.Visible : Visibility.Collapsed;
    }

    // ── AI 划词页 ───────────────────────────────────────────────

    private void WireSelectPage()
    {
        ToggleEnabled.Checked += (_, _) => { if (!_syncing) _app.IsEnabled = true; };
        ToggleEnabled.Unchecked += (_, _) => { if (!_syncing) _app.IsEnabled = false; };

        SegmentIntuitive.Checked += (_, _) => { if (!_syncing) _app.ToolbarAppearance = ToolbarAppearance.Intuitive; };
        SegmentMinimal.Checked += (_, _) => { if (!_syncing) _app.ToolbarAppearance = ToolbarAppearance.Minimal; };

        SliderAutoHide.ValueChanged += (_, e) =>
        {
            AutoHideLabel.Text = $"{(int)e.NewValue}s";
            if (!_syncing) _app.AutoHideSeconds = e.NewValue;
        };

        ToggleAutoCopy.Checked += (_, _) => { if (!_syncing) _app.AutoCopy = true; };
        ToggleAutoCopy.Unchecked += (_, _) => { if (!_syncing) _app.AutoCopy = false; };

        AddAppButton.Click += (_, _) => AddAppFromDisk();
    }

    private void BuildPreviewCapsule()
    {
        PreviewCapsuleHost.Children.Clear();

        var capsule = new Border
        {
            CornerRadius = new CornerRadius(15),
            Background = Freeze(new SolidColorBrush(Color.FromArgb(0xF2, 0xFF, 0xFF, 0xFF))),
            BorderBrush = Freeze(new SolidColorBrush(Color.FromArgb(0x3D, 0, 0, 0))),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(9, 6, 9, 6),
            Effect = new DropShadowEffect
            {
                BlurRadius = 18,
                ShadowDepth = 3,
                Direction = 270,
                Opacity = 0.16,
                Color = Colors.Black
            },
            Opacity = _app.IsEnabled ? 1 : 0.42
        };

        var row = new StackPanel { Orientation = Orientation.Horizontal };

        row.Children.Add(new Border
        {
            Width = 20,
            Height = 20,
            CornerRadius = new CornerRadius(6),
            Background = BrandBrush,
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = "豹",
                Foreground = WhiteBrush,
                FontSize = 10.5,
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        });

        row.Children.Add(Divider(6, 10));

        foreach (var skill in _app.PrimarySkills)
        {
            row.Children.Add(PreviewSkillButton(skill));
        }

        row.Children.Add(Divider(6, 10));

        var more = new Button
        {
            Style = (Style)FindResource("IconOnlyButton"),
            Content = new IconView { Icon = "ellipsis", IconBrush = SecondaryBrush, Width = 15, Height = 15 },
            ToolTip = "更多技能",
            VerticalAlignment = VerticalAlignment.Center
        };
        more.Click += (_, _) => ShowOverflowPreviewMenu(more);
        row.Children.Add(more);

        capsule.Child = row;
        PreviewCapsuleHost.Children.Add(capsule);
    }

    private Button PreviewSkillButton(SelectionSkill skill)
    {
        var isPrimary = skill.Behavior is SkillBehavior.AiPrompt or SkillBehavior.Translate;
        var foreground = isPrimary ? BrandBrush : PrimaryBrush;

        var content = new StackPanel { Orientation = Orientation.Horizontal };
        content.Children.Add(new IconView
        {
            Icon = skill.Icon,
            IconBrush = foreground,
            Width = 14,
            Height = 14,
            VerticalAlignment = VerticalAlignment.Center
        });

        if (_app.ToolbarAppearance == ToolbarAppearance.Intuitive)
        {
            content.Children.Add(new TextBlock
            {
                Text = skill.Name,
                FontSize = 11.5,
                Margin = new Thickness(5, 0, 0, 0),
                Foreground = foreground,
                VerticalAlignment = VerticalAlignment.Center
            });
        }

        var button = new Button
        {
            Style = (Style)FindResource("IconOnlyButton"),
            Content = content,
            Background = isPrimary ? BrandSoftBrush : Brushes.Transparent,
            Padding = new Thickness(7, 4, 7, 4),
            Margin = new Thickness(1, 0, 1, 0),
            ToolTip = skill.Name
        };
        button.Click += (_, _) => _app.PreviewSkill(skill);
        return button;
    }

    private void ShowOverflowPreviewMenu(FrameworkElement anchor)
    {
        var menu = new ContextMenu();
        var overflow = _app.OverflowSkills;

        if (overflow.Count == 0)
        {
            menu.Items.Add(new MenuItem { Header = "更多技能已收纳在此", IsEnabled = false });
        }
        else
        {
            foreach (var skill in overflow)
            {
                var item = new MenuItem { Header = skill.Name };
                item.Click += (_, _) => _app.PreviewSkill(skill);
                menu.Items.Add(item);
            }
        }

        menu.Items.Add(new Separator());
        var settings = new MenuItem { Header = "自定义设置…" };
        settings.Click += (_, _) => _app.ShowSettingsWindow();
        menu.Items.Add(settings);

        menu.PlacementTarget = anchor;
        menu.IsOpen = true;
    }

    private void BuildDisabledApps()
    {
        DisabledAppsPanel.Children.Clear();

        if (_app.DisabledApps.Count == 0)
        {
            DisabledAppsPanel.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(9),
                Background = CardBrush,
                Padding = new Thickness(12, 10, 12, 10),
                Child = new TextBlock
                {
                    Text = "无",
                    FontSize = 12,
                    Foreground = TertiaryBrush
                }
            });
            return;
        }

        foreach (var entry in _app.DisabledApps.ToList())
        {
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var label = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            label.Children.Add(new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(entry.DisplayName) ? entry.ProcessName : entry.DisplayName,
                FontSize = 12.5,
                Foreground = PrimaryBrush
            });
            label.Children.Add(new TextBlock
            {
                Text = entry.ProcessName,
                FontSize = 10.5,
                Foreground = TertiaryBrush,
                Margin = new Thickness(0, 2, 0, 0)
            });
            Grid.SetColumn(label, 0);
            grid.Children.Add(label);

            var remove = new Button
            {
                Content = "恢复",
                Style = (Style)FindResource("GhostButton"),
                VerticalAlignment = VerticalAlignment.Center
            };
            remove.Click += (_, _) =>
            {
                _app.EnableApp(entry);
                BuildDisabledApps();
            };
            Grid.SetColumn(remove, 1);
            grid.Children.Add(remove);

            DisabledAppsPanel.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(9),
                Background = RowBrush,
                Padding = new Thickness(12, 8, 10, 8),
                Margin = new Thickness(0, 0, 0, 6),
                Child = grid
            });
        }
    }

    private void AddAppFromDisk()
    {
        using var dialog = new WinForms.OpenFileDialog
        {
            Title = "选择要禁用划词的应用",
            Filter = "应用程序 (*.exe)|*.exe|所有文件 (*.*)|*.*",
            CheckFileExists = true
        };

        if (dialog.ShowDialog() != WinForms.DialogResult.OK) return;

        var path = dialog.FileName;
        var processName = Path.GetFileNameWithoutExtension(path);
        var displayName = processName;

        try
        {
            var info = FileVersionInfo.GetVersionInfo(path);
            if (!string.IsNullOrWhiteSpace(info.FileDescription)) displayName = info.FileDescription!.Trim();
        }
        catch
        {
            // 忽略版本信息读取失败
        }

        _app.DisableApp(new DisabledAppEntry { ProcessName = processName, DisplayName = displayName });
        BuildDisabledApps();
    }

    // ── 技能页 ──────────────────────────────────────────────────

    private void WireSkillsPage()
    {
        AddSkillButton.Click += (_, _) => OpenSkillEditor(null);
    }

    private void RebuildSkills()
    {
        PrimarySkillsPanel.Children.Clear();
        OverflowSkillsPanel.Children.Clear();

        var enabled = _app.Skills.Where(s => s.IsEnabled).ToList();
        var primary = _app.PrimarySkills.ToList();
        var overflow = enabled.Where(s => !primary.Contains(s)).ToList();
        var disabled = _app.Skills.Where(s => !s.IsEnabled).ToList();

        foreach (var skill in primary) PrimarySkillsPanel.Children.Add(BuildSkillRow(skill));
        if (primary.Count == 0) PrimarySkillsPanel.Children.Add(EmptyHint("至少启用一个技能"));

        foreach (var skill in overflow) OverflowSkillsPanel.Children.Add(BuildSkillRow(skill));
        if (overflow.Count == 0) OverflowSkillsPanel.Children.Add(EmptyHint("暂无收纳的技能"));

        foreach (var skill in disabled) OverflowSkillsPanel.Children.Add(BuildSkillRow(skill));

        if (_app.ToolbarAppearance == ToolbarAppearance.Intuitive) BuildPreviewCapsule();
    }

    private FrameworkElement EmptyHint(string text) => new Border
    {
        CornerRadius = new CornerRadius(9),
        Background = RowBrush,
        Padding = new Thickness(12, 9, 12, 9),
        Margin = new Thickness(0, 0, 0, 6),
        Child = new TextBlock { Text = text, FontSize = 12, Foreground = TertiaryBrush }
    };

    private Border BuildSkillRow(SelectionSkill skill)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var grip = new IconView
        {
            Icon = "grip",
            IconBrush = TertiaryBrush,
            Width = 12,
            Height = 12,
            Margin = new Thickness(0, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Cursor = Cursors.SizeAll
        };
        Grid.SetColumn(grip, 0);
        grid.Children.Add(grip);

        var icon = new IconView
        {
            Icon = skill.Icon,
            IconBrush = skill.IsEnabled ? PrimaryBrush : TertiaryBrush,
            Width = 15,
            Height = 15,
            Margin = new Thickness(0, 0, 9, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(icon, 1);
        grid.Children.Add(icon);

        var label = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        label.Children.Add(new TextBlock
        {
            Text = skill.Name,
            FontSize = 12.5,
            Foreground = skill.IsEnabled ? PrimaryBrush : TertiaryBrush
        });
        if (!skill.IsEnabled)
        {
            label.Children.Add(new TextBlock
            {
                Text = "已关闭",
                FontSize = 10.5,
                Foreground = TertiaryBrush,
                Margin = new Thickness(0, 1, 0, 0)
            });
        }
        Grid.SetColumn(label, 2);
        grid.Children.Add(label);

        if (!skill.IsBuiltIn)
        {
            var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            var edit = new Button
            {
                Style = (Style)FindResource("IconOnlyButton"),
                Content = new IconView { Icon = "pencil", IconBrush = SecondaryBrush, Width = 13, Height = 13 },
                ToolTip = "编辑技能"
            };
            edit.Click += (_, _) => OpenSkillEditor(skill);
            actions.Children.Add(edit);

            var delete = new Button
            {
                Style = (Style)FindResource("IconOnlyButton"),
                Content = new IconView { Icon = "trash", IconBrush = SecondaryBrush, Width = 13, Height = 13 },
                ToolTip = "删除技能"
            };
            delete.Click += (_, _) =>
            {
                _app.DeleteSkill(skill);
                RebuildSkills();
            };
            actions.Children.Add(delete);

            Grid.SetColumn(actions, 3);
            grid.Children.Add(actions);
        }

        var pin = new Button
        {
            Style = (Style)FindResource("IconOnlyButton"),
            Content = new IconView { Icon = "pin", IconBrush = skill.IsToolbar ? PrimaryBrush : SecondaryBrush, Width = 13, Height = 13 },
            ToolTip = skill.IsToolbar ? "移出工具栏" : "固定到工具栏",
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(6, 0, 2, 0)
        };
        pin.Click += (_, _) =>
        {
            // 保证工具栏至少保留一个常驻技能
            if (skill.IsToolbar && _app.PrimarySkills.Count <= 1) return;
            _app.ToggleToolbarPin(skill, !skill.IsToolbar);
            RebuildSkills();
        };
        Grid.SetColumn(pin, 4);
        grid.Children.Add(pin);

        var toggle = new CheckBox
        {
            Style = (Style)FindResource("Switch"),
            IsChecked = skill.IsEnabled,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(10, 0, 2, 0)
        };
        toggle.Checked += (_, _) => { if (!_syncing) _app.ToggleSkill(skill, true); };
        toggle.Unchecked += (_, _) => { if (!_syncing) _app.ToggleSkill(skill, false); };
        Grid.SetColumn(toggle, 5);
        grid.Children.Add(toggle);

        var row = new Border
        {
            CornerRadius = new CornerRadius(9),
            Background = skill.IsEnabled ? RowBrush : Brushes.Transparent,
            Padding = new Thickness(10, 7, 8, 7),
            Margin = new Thickness(0, 0, 0, 6),
            Child = grid,
            Cursor = Cursors.Hand,
            Tag = skill
        };

        row.MouseEnter += (_, _) => row.Background = HoverBrush;
        row.MouseLeave += (_, _) => row.Background = skill.IsEnabled ? RowBrush : Brushes.Transparent;

        AttachSkillDrag(row, skill);
        return row;
    }

    private void AttachSkillDrag(Border row, SelectionSkill skill)
    {
        row.AllowDrop = true;
        Point start = default;
        var armed = false;

        row.PreviewMouseLeftButtonDown += (_, e) =>
        {
            start = e.GetPosition(this);
            armed = true;
        };

        row.PreviewMouseLeftButtonUp += (_, _) => armed = false;

        row.MouseMove += (_, e) =>
        {
            if (!armed || e.LeftButton != MouseButtonState.Pressed) return;

            var now = e.GetPosition(this);
            if (Math.Abs(now.X - start.X) < 6 && Math.Abs(now.Y - start.Y) < 6) return;

            armed = false;
            DragDrop.DoDragDrop(row, new DataObject(typeof(SelectionSkill), skill), DragDropEffects.Move);
        };

        row.DragOver += (_, e) =>
        {
            if (!e.Data.GetDataPresent(typeof(SelectionSkill))) return;
            e.Effects = DragDropEffects.Move;
            row.Background = BrandSoftBrush;
            e.Handled = true;
        };

        row.DragLeave += (_, _) => row.Background = skill.IsEnabled ? RowBrush : Brushes.Transparent;

        row.Drop += (_, e) =>
        {
            if (e.Data.GetData(typeof(SelectionSkill)) is not SelectionSkill source) return;
            if (ReferenceEquals(source, skill)) return;

            _app.MoveSkill(source, skill);
            RebuildSkills();
            e.Handled = true;
        };
    }

    private void OpenSkillEditor(SelectionSkill? existing)
    {
        var editor = new SkillEditorWindow(existing) { Owner = this };
        if (editor.ShowDialog() != true || editor.EditedSkill is null) return;

        _app.AddOrUpdateSkill(editor.EditedSkill, existing);
        RebuildSkills();
    }

    // ── 账号页 ──────────────────────────────────────────────────

    private void WireAccountPage()
    {
        RefreshAccountButton.Click += async (_, _) => await _app.RefreshAccountAsync();

        LoginOrLogoutButton.Click += async (_, _) =>
        {
            if (_app.IsLoggedIn)
            {
                await _app.LogoutAsync();
                return;
            }
            OpenQrWindow();
        };

        CheckInButton.Click += async (_, _) => await _app.PerformCheckInAsync();
        VerifyButton.Click += (_, _) => _app.OpenVerifyWindow();

        ToggleAutoCheckIn.Checked += (_, _) => { if (!_syncing) _app.AutoCheckIn = true; };
        ToggleAutoCheckIn.Unchecked += (_, _) => { if (!_syncing) _app.AutoCheckIn = false; };
    }

    private void OpenQrWindow()
    {
        if (_qrWindow is not null)
        {
            _qrWindow.Show();
            _qrWindow.Activate();
            return;
        }

        _qrWindow = new QrLoginWindow(_app) { Owner = this };
        _qrWindow.Closed += (_, _) => _qrWindow = null;
        _qrWindow.Show();
    }

    private void RefreshAccountUi()
    {
        var profile = _app.UserProfile;
        var initial = profile.IsLoggedIn && !string.IsNullOrEmpty(profile.Nickname)
            ? profile.Nickname[..1]
            : "豆";

        AccountInitial.Text = initial;
        SidebarAccountInitial.Text = initial;
        AccountName.Text = _app.AccountTitle;
        SidebarAccountName.Text = _app.AccountTitle;
        AccountCredit.Text = _app.AccountSubtitle;
        SidebarAccountHint.Text = _app.IsLoggedIn
            ? (string.IsNullOrEmpty(_app.CreditText) ? "已连接" : $"额度 {_app.CreditText}")
            : "点击扫码登录";

        LoginOrLogoutButton.Content = _app.IsLoggedIn ? "退出登录" : "扫码登录";
        LoginOrLogoutButton.Style = (Style)FindResource(_app.IsLoggedIn ? "GhostButton" : "PrimaryButton");

        BridgeDot.Fill = _app.Bridge.IsReady
            ? Freeze(new SolidColorBrush(Color.FromRgb(0x2F, 0xB0, 0x5A)))
            : Freeze(new SolidColorBrush(Color.FromRgb(0xC9, 0xCD, 0xD6)));
        BridgeStatus.Text = _app.Bridge.IsReady ? "豆包协议桥：已就绪" : "豆包协议桥：启动中…";
    }

    private void RefreshCheckInUi()
    {
        CheckInStatus.Text = _app.CheckInStatusText;
        CheckInStatus.Foreground = _app.CheckedInToday
            ? Freeze(new SolidColorBrush(Color.FromRgb(0x2F, 0xB0, 0x5A)))
            : SecondaryBrush;
        CheckInButton.Content = _app.CheckInButtonText;
        CheckInButton.IsEnabled = _app.CheckInButtonEnabled && _app.IsLoggedIn;
    }

    // ── 通用页 ──────────────────────────────────────────────────

    private void WireGeneralPage()
    {
        SegmentTextOnly.Checked += (_, _) =>
        {
            if (_syncing) return;
            _app.ExtractionMode = ExtractionMode.TextOnly;
            ExtractionHint.Text = "优先读取系统可访问性文本，失败时模拟 Ctrl+C。";
        };

        SegmentSmart.Checked += (_, _) =>
        {
            if (_syncing) return;
            _app.ExtractionMode = ExtractionMode.Smart;
            ExtractionHint.Text = "可访问性文本与 Ctrl+C 都失败时，额外使用系统 OCR 识别屏幕文字。";
        };

        ToggleTrayIcon.Checked += (_, _) => { if (!_syncing) _app.ShowTrayIcon = true; };
        ToggleTrayIcon.Unchecked += (_, _) => { if (!_syncing) _app.ShowTrayIcon = false; };

        RestartButton.Click += (_, _) => RestartApp();
        OpenFolderButton.Click += (_, _) => OpenDataFolder();
        ToggleLogButton.Click += (_, _) =>
        {
            _logVisible = !_logVisible;
            LogPanel.Visibility = _logVisible ? Visibility.Visible : Visibility.Collapsed;
            if (_logVisible) RefreshLog();
        };
    }

    private void RestartApp()
    {
        try
        {
            var exe = Environment.ProcessPath;
            if (string.IsNullOrEmpty(exe)) return;

            Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true });
            _app.Shutdown();
        }
        catch (Exception ex)
        {
            LogCenter.Shared.Error($"重启失败：{ex.Message}");
        }
    }

    private void OpenDataFolder()
    {
        try
        {
            var folder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DouPard");
            Directory.CreateDirectory(folder);
            Process.Start(new ProcessStartInfo("explorer.exe", folder) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            LogCenter.Shared.Error($"打开目录失败：{ex.Message}");
        }
    }

    private void WireLog()
    {
        LogCenter.Shared.Changed += OnLogChanged;
    }

    private void OnLogChanged()
    {
        if (!_logVisible) return;
        Dispatcher.BeginInvoke(new Action(RefreshLog));
    }

    private void RefreshLog()
    {
        var lines = LogCenter.Shared.Tail(60);
        LogText.Text = string.Join(Environment.NewLine, lines);
        LogScroll.ScrollToEnd();
    }

    // ── 状态同步 ────────────────────────────────────────────────

    private void OnAppPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(AppController.IsEnabled):
            case nameof(AppController.ToolbarAppearance):
            case nameof(AppController.AutoCopy):
            case nameof(AppController.AutoCheckIn):
            case nameof(AppController.ExtractionMode):
            case nameof(AppController.ShowTrayIcon):
            case nameof(AppController.AutoHideSeconds):
                SyncFromModel();
                break;
        }
    }

    private void SyncFromModel()
    {
        _syncing = true;
        try
        {
            ToggleEnabled.IsChecked = _app.IsEnabled;
            ToggleAutoCopy.IsChecked = _app.AutoCopy;
            ToggleAutoCheckIn.IsChecked = _app.AutoCheckIn;
            ToggleTrayIcon.IsChecked = _app.ShowTrayIcon;

            SegmentIntuitive.IsChecked = _app.ToolbarAppearance == ToolbarAppearance.Intuitive;
            SegmentMinimal.IsChecked = _app.ToolbarAppearance == ToolbarAppearance.Minimal;

            SegmentTextOnly.IsChecked = _app.ExtractionMode == ExtractionMode.TextOnly;
            SegmentSmart.IsChecked = _app.ExtractionMode == ExtractionMode.Smart;

            var seconds = Math.Clamp(_app.AutoHideSeconds, 3, 15);
            SliderAutoHide.Value = seconds;
            AutoHideLabel.Text = $"{(int)seconds}s";

            ExtractionHint.Text = _app.ExtractionMode == ExtractionMode.Smart
                ? "可访问性文本与 Ctrl+C 都失败时，额外使用系统 OCR 识别屏幕文字。"
                : "优先读取系统可访问性文本，失败时模拟 Ctrl+C。";

            OcrChip.Visibility = OcrService.IsSupported ? Visibility.Visible : Visibility.Collapsed;
            OcrChipText.Text = OcrService.IsSupported ? "智能 OCR 可用" : "智能 OCR 不可用";
        }
        finally
        {
            _syncing = false;
        }
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _app.PropertyChanged -= OnAppPropertyChanged;
        _app.AccountChanged -= RefreshAccountUi;
        _app.SkillsChanged -= RebuildSkills;
        _app.CheckInChanged -= RefreshCheckInUi;
        LogCenter.Shared.Changed -= OnLogChanged;
        _qrWindow?.Close();
    }

    // ── 小工具 ──────────────────────────────────────────────────

    private static Border Divider(double horizontal, double vertical) => new()
    {
        Width = 1,
        Height = 14,
        Margin = new Thickness(horizontal, 0, horizontal, 0),
        Background = LineBrush,
        VerticalAlignment = VerticalAlignment.Center
    };

    private static T Freeze<T>(T freezable) where T : Freezable
    {
        if (freezable.CanFreeze) freezable.Freeze();
        return freezable;
    }
}
