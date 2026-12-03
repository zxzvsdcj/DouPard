using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using DouPard.Models;
using DouPard.Services;

namespace DouPard.Views;

/// <summary>自定义技能编辑器：名称、图标与提示词。</summary>
public sealed class SkillEditorWindow : Window
{
    private readonly SelectionSkill? _existing;
    private readonly TextBox _nameBox;
    private readonly TextBox _promptBox;
    private readonly List<(string Key, Border Cell, IconView Icon)> _iconCells = new();
    private string _selectedIcon = "sparkles";

    private static readonly Brush BrandBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x29, 0x73, 0xFA)));
    private static readonly Brush BrandSoftBrush = Freeze(new SolidColorBrush(Color.FromArgb(0x1F, 0x29, 0x73, 0xFA)));
    private static readonly Brush PrimaryBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x1D, 0x1D, 0x1F)));
    private static readonly Brush SecondaryBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x6E, 0x6E, 0x73)));
    private static readonly Brush LineBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xE8, 0xE8, 0xEC)));

    public SelectionSkill? EditedSkill { get; private set; }

    public SkillEditorWindow(SelectionSkill? existing)
    {
        _existing = existing;

        Title = existing is null ? "添加技能" : "编辑技能";
        Width = 470;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Brushes.White;
        FontFamily = new FontFamily("Microsoft YaHei UI");
        Icon = AppIcons.WindowIcon;
        UseLayoutRounding = true;

        _nameBox = new TextBox
        {
            Text = existing?.Name ?? "",
            FontSize = 13,
            Padding = new Thickness(9, 7, 9, 7),
            BorderBrush = LineBrush,
            BorderThickness = new Thickness(1),
            Background = Brushes.White,
            Foreground = PrimaryBrush
        };

        _promptBox = new TextBox
        {
            Text = existing?.PromptTemplate ?? "",
            FontSize = 12.5,
            Height = 96,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Padding = new Thickness(9, 7, 9, 7),
            BorderBrush = LineBrush,
            BorderThickness = new Thickness(1),
            Background = Brushes.White,
            Foreground = PrimaryBrush
        };

        _selectedIcon = existing?.Icon ?? "sparkles";

        var root = new StackPanel { Margin = new Thickness(26, 22, 26, 20) };

        root.Children.Add(new TextBlock
        {
            Text = Title,
            FontSize = 17,
            FontWeight = FontWeights.SemiBold,
            Foreground = PrimaryBrush
        });
        root.Children.Add(new TextBlock
        {
            Text = "自定义技能会出现在工具栏或「更多」菜单里。",
            FontSize = 11.5,
            Foreground = SecondaryBrush,
            Margin = new Thickness(0, 5, 0, 18)
        });

        root.Children.Add(FieldLabel("名称"));
        root.Children.Add(_nameBox);

        root.Children.Add(FieldLabel("图标"));
        root.Children.Add(BuildIconGrid());

        root.Children.Add(FieldLabel("提示词"));
        root.Children.Add(_promptBox);
        root.Children.Add(new TextBlock
        {
            Text = "用 {selection} 代表选中的文字；留空则直接把选中文本发给豆包。",
            FontSize = 11,
            Foreground = SecondaryBrush,
            Margin = new Thickness(0, 6, 0, 0),
            TextWrapping = TextWrapping.Wrap
        });

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 20, 0, 0)
        };

        var cancel = new Button
        {
            Content = "取消",
            Style = (Style)Application.Current.Resources["GhostButton"],
            MinWidth = 68
        };
        cancel.Click += (_, _) => { DialogResult = false; Close(); };

        var save = new Button
        {
            Content = "保存",
            Style = (Style)Application.Current.Resources["PrimaryButton"],
            MinWidth = 68,
            Margin = new Thickness(8, 0, 0, 0)
        };
        save.Click += (_, _) => Save();

        buttons.Children.Add(cancel);
        buttons.Children.Add(save);
        root.Children.Add(buttons);

        Content = root;
        Loaded += (_, _) =>
        {
            _nameBox.Focus();
            _nameBox.CaretIndex = _nameBox.Text.Length;
        };
    }

    private static TextBlock FieldLabel(string text) => new()
    {
        Text = text,
        FontSize = 12,
        FontWeight = FontWeights.SemiBold,
        Foreground = PrimaryBrush,
        Margin = new Thickness(0, 14, 0, 6)
    };

    private FrameworkElement BuildIconGrid()
    {
        var grid = new UniformGrid { Columns = 6, Rows = 2 };

        foreach (var key in SelectionSkill.IconOptions)
        {
            var icon = new IconView
            {
                Icon = key,
                Width = 17,
                Height = 17,
                IconBrush = SecondaryBrush,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

            var cell = new Border
            {
                Width = 44,
                Height = 38,
                CornerRadius = new CornerRadius(9),
                BorderThickness = new Thickness(1),
                BorderBrush = LineBrush,
                Background = Brushes.Transparent,
                Margin = new Thickness(0, 0, 6, 6),
                Cursor = System.Windows.Input.Cursors.Hand,
                Child = icon
            };

            cell.MouseLeftButtonUp += (_, _) => SelectIcon(key);

            _iconCells.Add((key, cell, icon));
            grid.Children.Add(cell);
        }

        SelectIcon(_selectedIcon);
        return grid;
    }

    private void SelectIcon(string key)
    {
        _selectedIcon = key;

        foreach (var (cellKey, cell, icon) in _iconCells)
        {
            var selected = string.Equals(cellKey, key, StringComparison.Ordinal);
            cell.Background = selected ? BrandSoftBrush : Brushes.Transparent;
            cell.BorderBrush = selected ? BrandBrush : LineBrush;
            icon.IconBrush = selected ? BrandBrush : SecondaryBrush;
        }
    }

    private void Save()
    {
        var name = _nameBox.Text.Trim();
        if (name.Length == 0)
        {
            MessageBox.Show(this, "请填写技能名称。", "斗豹划词", MessageBoxButton.OK, MessageBoxImage.Information);
            _nameBox.Focus();
            return;
        }

        var prompt = _promptBox.Text.Trim();
        if (prompt.Length == 0)
        {
            var confirm = MessageBox.Show(
                this,
                "提示词为空时会把选中文本直接发给豆包，确定要保存吗？",
                "斗豹划词",
                MessageBoxButton.OKCancel,
                MessageBoxImage.Question);
            if (confirm != MessageBoxResult.OK) return;
        }

        EditedSkill = new SelectionSkill
        {
            Id = _existing?.Id ?? $"custom_{Guid.NewGuid():N}"[..15],
            Name = name,
            Icon = _selectedIcon,
            PromptTemplate = prompt,
            Behavior = _existing?.Behavior ?? SkillBehavior.AiPrompt,
            IsEnabled = _existing?.IsEnabled ?? true,
            IsBuiltIn = false
        };

        DialogResult = true;
        Close();
    }

    private static T Freeze<T>(T freezable) where T : Freezable
    {
        if (freezable.CanFreeze) freezable.Freeze();
        return freezable;
    }
}
