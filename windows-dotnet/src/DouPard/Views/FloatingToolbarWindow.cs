using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using DouPard.Interop;
using DouPard.Models;
using DouPard.Services;

namespace DouPard.Views;

/// <summary>划词后跟随光标出现的悬浮工具栏（非激活，点击不抢焦点）。</summary>
public sealed class FloatingToolbarWindow : Window
{
    private static readonly Color BrandBlue = Color.FromRgb(0x29, 0x73, 0xFA);
    private static readonly Brush BrandBrush = new SolidColorBrush(BrandBlue);
    private static readonly Brush TextBrush = new SolidColorBrush(Color.FromRgb(0x1D, 0x1D, 0x1F));
    private static readonly Brush HoverBrush = new SolidColorBrush(Color.FromArgb(0x14, 0, 0, 0));
    private static readonly Brush DividerBrush = new SolidColorBrush(Color.FromArgb(0x1A, 0, 0, 0));

    private readonly AppController _app;
    private readonly StackPanel _skillsPanel;
    private readonly Border _iconHost;
    private readonly DispatcherTimer _autoHide = new();

    /// <summary>技能区最大宽度：超过后末尾技能自动折叠进「更多」菜单，保证工具栏不会无限变宽。</summary>
    private const double MaxSkillsPanelWidth = 540;
    /// <summary>技能按钮文字最大宽度：超长名称截断为省略号（ToolTip 保留全名）。</summary>
    private const double MaxSkillTextWidth = 60;

    private TargetApp? _target;
    private string _selection = "";
    private Point _anchor;
    private ToolbarAppearance _appearance = ToolbarAppearance.Intuitive;
    private IReadOnlyList<SelectionSkill> _overflow = Array.Empty<SelectionSkill>();
    private readonly List<SelectionSkill> _collapsed = new();

    public FloatingToolbarWindow(AppController app)
    {
        _app = app;

        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Focusable = false;
        Topmost = true;
        SizeToContent = SizeToContent.WidthAndHeight;
        ResizeMode = ResizeMode.NoResize;
        FontFamily = new FontFamily("Microsoft YaHei UI");
        FontSize = 12.5;
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;

        _moreButton = BuildMoreButton();

        _skillsPanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center
        };

        _iconHost = new Border
        {
            Width = 18,
            Height = 18,
            CornerRadius = new CornerRadius(4),
            Background = Brushes.Transparent,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(1, 0, 0, 0)
        };

        var moreButton = _moreButton;

        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center
        };
        row.Children.Add(_iconHost);
        row.Children.Add(new Border
        {
            Width = 1,
            Height = 16,
            Background = DividerBrush,
            Margin = new Thickness(7, 0, 7, 0)
        });
        row.Children.Add(_skillsPanel);
        _moreDivider = new Border
        {
            Width = 1,
            Height = 16,
            Background = DividerBrush,
            Margin = new Thickness(7, 0, 5, 0),
            Visibility = Visibility.Collapsed
        };
        row.Children.Add(_moreDivider);
        row.Children.Add(moreButton);

        var shell = new Border
        {
            CornerRadius = new CornerRadius(15),
            Background = new SolidColorBrush(Color.FromArgb(0xF2, 0xFF, 0xFF, 0xFF)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x3D, 0, 0, 0)),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(7, 5, 7, 5),
            Effect = new DropShadowEffect
            {
                BlurRadius = 18,
                ShadowDepth = 2,
                Direction = 270,
                Opacity = 0.20,
                Color = Colors.Black
            }
        };
        shell.Child = row;
        Content = shell;

        _autoHide.Tick += (_, _) => HideToolbar();

        Loaded += (_, _) =>
        {
            WindowEffects.MakeNonActivating(this);
            WindowEffects.ApplyRoundedRegion(this, 15);
        };
    }

    public void ShowNear(
        Point anchorPhysical,
        IReadOnlyList<SelectionSkill> primary,
        IReadOnlyList<SelectionSkill> overflow,
        ToolbarAppearance appearance,
        double autoHideSeconds,
        TargetApp? target,
        string selection)
    {
        _anchor = anchorPhysical;
        _target = target;
        _selection = selection;
        _appearance = appearance;
        _overflow = overflow;
        _collapsed.Clear();

        RebuildSkills(primary, appearance);
        UpdateAppIcon(target);

        void Place() => ScreenPlacement.PlaceNearAnchor(this, _anchor, 14, 0.5, allowFlipBelow: true);

        if (IsVisible)
        {
            // SizeToContent 对透明无边框窗口在运行中不自动重算宽度，
            // 显式触发 Layout + 尺寸刷新，使新增技能后工具栏宽度即时更新。
            UpdateLayout();
            SizeToContent = SizeToContent.Manual;
            SizeToContent = SizeToContent.WidthAndHeight;
            UpdateLayout();
            Place();
            WindowEffects.ApplyRoundedRegion(this, 15);
        }
        else
        {
            ScreenPlacement.ShowThenReveal(this, Place);
        }

        _autoHide.Stop();
        if (autoHideSeconds > 0)
        {
            _autoHide.Interval = TimeSpan.FromSeconds(autoHideSeconds);
            _autoHide.Start();
        }
    }

    public void HideToolbar()
    {
        _autoHide.Stop();
        if (IsVisible) Hide();
    }

    private void UpdateAppIcon(TargetApp? target)
    {
        var image = AppIcons.ForTargetApp(target, 18);
        if (image is not null)
        {
            _iconHost.Background = Brushes.Transparent;
            _iconHost.Child = new Image
            {
                Source = image,
                Width = 18,
                Height = 18,
                Stretch = Stretch.Uniform
            };
        }
        else
        {
            _iconHost.Child = new TextBlock
            {
                Text = "豹",
                FontSize = 10,
                FontWeight = FontWeights.SemiBold,
                Foreground = BrandBrush,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            _iconHost.Background = new SolidColorBrush(Color.FromArgb(0x1F, 0x29, 0x73, 0xFA));
        }
    }

    private void RebuildSkills(IReadOnlyList<SelectionSkill> primary, ToolbarAppearance appearance)
    {
        _skillsPanel.Children.Clear();
        _collapsed.Clear();
        var intuitive = appearance == ToolbarAppearance.Intuitive;
        double usedWidth = 0;

        for (int i = 0; i < primary.Count; i++)
        {
            var skill = primary[i];
            var isBrand = i == 0 && skill.Id == "ask_doubao";

            if (i > 0 && usedWidth > MaxSkillsPanelWidth)
            {
                // 宽度超限：末尾技能折叠进「更多」，工具栏保持紧凑。
                _collapsed.Add(skill);
                continue;
            }

            var button = BuildSkillButton(skill, intuitive, isBrand);
            _skillsPanel.Children.Add(button);
            usedWidth += EstimateButtonWidth(skill, intuitive, isBrand);
        }

        if (_collapsed.Count > 0)
        {
            // 让折叠的技能出现在「更多」菜单顶部（排在真正的 overflow 之前）。
            _overflow = _collapsed.Concat(_overflow).ToArray();
        }

        // 「更多」按钮常驻：只要存在未显示在工具栏的启用技能（overflow 或折叠技能），就保留入口。
        // （旧版仅在宽度超限折叠时显示，导致技能全部放得下时「更多」消失、overflow 技能无法访问。）
        if (_overflow.Count > 0)
        {
            ShowMoreButton();
        }
        else
        {
            HideMoreButton();
        }
    }

    private static double EstimateButtonWidth(SelectionSkill skill, bool intuitive, bool brand)
    {
        double w = 1 + 1; // margin 左右各 1
        w += 14;          // 图标
        if (intuitive)
        {
            var nameWidth = Math.Min(skill.Name.Length * 11.5, MaxSkillTextWidth);
            w += 4 + nameWidth + 7 + 7; // 文字间距 + padding 左右
        }
        else
        {
            w += 5 + 5; // 纯图标 padding
        }
        return w;
    }

    private FrameworkElement BuildSkillButton(SelectionSkill skill, bool intuitive, bool brand)
    {
        var content = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center
        };

        var icon = new IconView
        {
            Icon = skill.Icon,
            Width = 14,
            Height = 14,
            IconBrush = brand ? BrandBrush : TextBrush,
            VerticalAlignment = VerticalAlignment.Center
        };
        content.Children.Add(icon);

        if (intuitive)
        {
            content.Children.Add(new TextBlock
            {
                Text = skill.Name,
                Margin = new Thickness(4, 0, 0, 0),
                FontSize = 11.5,
                Foreground = brand ? BrandBrush : TextBrush,
                VerticalAlignment = VerticalAlignment.Center,
                MaxWidth = MaxSkillTextWidth,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
        }

        var button = new Border
        {
            CornerRadius = new CornerRadius(8),
            Background = brand
                ? new SolidColorBrush(Color.FromArgb(0x24, 0x29, 0x73, 0xFA))
                : Brushes.Transparent,
            Padding = intuitive ? new Thickness(7, 4, 7, 4) : new Thickness(5, 4, 5, 4),
            Margin = new Thickness(1, 0, 1, 0),
            Cursor = Cursors.Hand,
            Child = content,
            ToolTip = skill.Name
        };

        button.MouseEnter += (_, _) =>
        {
            if (!brand) button.Background = HoverBrush;
        };
        button.MouseLeave += (_, _) =>
        {
            if (!brand) button.Background = Brushes.Transparent;
        };
        button.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            _app.ExecuteSkill(skill, _selection, _anchor, _target);
        };

        return button;
    }

    private FrameworkElement BuildMoreButton()
    {
        var icon = new IconView
        {
            Icon = "ellipsis",
            Width = 15,
            Height = 15,
            IconBrush = TextBrush,
            VerticalAlignment = VerticalAlignment.Center
        };

        var button = new Border
        {
            CornerRadius = new CornerRadius(8),
            Background = Brushes.Transparent,
            Padding = new Thickness(5, 4, 5, 4),
            Cursor = Cursors.Hand,
            Child = icon,
            ToolTip = "更多技能"
        };

        button.MouseEnter += (_, _) => button.Background = HoverBrush;
        button.MouseLeave += (_, _) => button.Background = Brushes.Transparent;
        button.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            OpenMoreMenu(button);
        };

        return button;
    }

    private FrameworkElement? _moreButton;
    private Border? _moreDivider;

    private void ShowMoreButton()
    {
        if (_moreButton is null) return;
        _moreButton.Visibility = Visibility.Visible;
        if (_moreDivider is not null) _moreDivider.Visibility = Visibility.Visible;
    }

    private void HideMoreButton()
    {
        if (_moreButton is null) return;
        _moreButton.Visibility = Visibility.Collapsed;
        if (_moreDivider is not null) _moreDivider.Visibility = Visibility.Collapsed;
    }

    private void OpenMoreMenu(FrameworkElement placementTarget)
    {
        _autoHide.Stop();

        var menu = new ContextMenu
        {
            PlacementTarget = placementTarget,
            Placement = PlacementMode.Bottom,
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 12.5
        };

        foreach (var skill in _overflow)
        {
            var item = new MenuItem { Header = skill.Name };
            var captured = skill;
            item.Click += (_, _) => _app.ExecuteSkill(captured, _selection, _anchor, _target);
            menu.Items.Add(item);
        }

        if (_overflow.Count > 0) menu.Items.Add(new Separator());

        if (_target is not null)
        {
            var disableThis = new MenuItem { Header = $"在「{_target.DisplayName}」中禁用" };
            disableThis.Click += (_, _) => _app.DisableCurrentApp();
            menu.Items.Add(disableThis);
        }

        var disableAll = new MenuItem { Header = "全局禁用划词" };
        disableAll.Click += (_, _) => _app.IsEnabled = false;
        menu.Items.Add(disableAll);

        var settings = new MenuItem { Header = "自定义设置…" };
        settings.Click += (_, _) => _app.ShowSettingsWindow();
        menu.Items.Add(settings);

        menu.IsOpen = true;
    }
}
