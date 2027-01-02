using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace DSHLauncher;

// 外观设置：风格画廊（设计语言：配色 + 圆角 + 阴影 + 字体）+ 自动 / 浅色 / 深色 三种模式 + config 持久化。
public partial class MainWindow
{
    private readonly Dictionary<int, Border> _themeTiles = new();

    private static string ModeLabel(int mode) => mode switch
    {
        1 => "浅色",
        2 => "深色",
        _ => "自动（跟随系统）",
    };

    private void InitThemeUi()
    {
        if (ThemeGalleryPanel == null) return;
        _loading = true;
        try
        {
            BuildThemeGallery();
            AppearanceAutoRadio.IsChecked = _config.UiAppearance == 0;
            AppearanceLightRadio.IsChecked = _config.UiAppearance == 1;
            AppearanceDarkRadio.IsChecked = _config.UiAppearance == 2;
            ColorfulCheck.IsChecked = _config.UiBackgroundGradient;
            RefreshThemeGallerySelection();
            UpdateThemeHint(null);
        }
        finally { _loading = false; }
    }

    /// <summary>启动时调用：把 _config 里的外观参数载入 ThemeManager。</summary>
    private void ApplyThemeFromConfig()
    {
        ThemeManager.Apply(_config.UiLauncherTheme, (AppearanceMode)_config.UiAppearance, _config.UiBackgroundGradient, force: true);
    }

    /// <summary>窗口骨架圆角跟随风格（Apple 大圆角 / Windows 11 8px / 经典窗口直角）。</summary>
    private void ApplyWindowChromeShape()
    {
        var r = ThemeManager.WindowRadius;
        if (RootBorder != null) RootBorder.CornerRadius = new CornerRadius(r);
        if (ShadowBorder != null) ShadowBorder.CornerRadius = new CornerRadius(r);
        if (RootClip != null) { RootClip.RadiusX = r; RootClip.RadiusY = r; }
    }

    private void BuildThemeGallery()
    {
        if (ThemeGalleryPanel.Children.Count > 0) return;
        _themeTiles.Clear();
        foreach (var th in ThemeManager.Themes)
        {
            var (start, end) = ThemeManager.Swatch(th.Id);
            var style = ThemeManager.Preview(th.Id);

            // 迷你预览：风格色带 + 一枚按该风格圆角裁的「控件」与「胶囊」
            var preview = new Grid { Height = 52 };
            var band = new Border
            {
                CornerRadius = new CornerRadius(Math.Min(style.CardRadius, 14)),
                Background = new LinearGradientBrush(start, end, new Point(0, 0), new Point(1, 1)),
            };
            preview.Children.Add(band);
            preview.Children.Add(new Border
            {
                Width = 46,
                Height = 16,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(12, 0, 0, 0),
                CornerRadius = new CornerRadius(Math.Min(style.ControlRadius, 8)),
                Background = new SolidColorBrush(Color.FromArgb(0xE6, 0xFF, 0xFF, 0xFF)),
            });
            preview.Children.Add(new Border
            {
                Width = 16,
                Height = 16,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 12, 0),
                CornerRadius = new CornerRadius(Math.Min(style.PillRadius, 8)),
                Background = new SolidColorBrush(Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF)),
            });

            var name = new TextBlock
            {
                Text = th.Name,
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
            };
            var vendor = new TextBlock
            {
                Text = th.Vendor,
                FontSize = 10,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
            };
            var caption = new Grid { Margin = new Thickness(2, 6, 2, 0) };
            caption.Children.Add(name);
            caption.Children.Add(vendor);
            name.SetResourceReference(TextBlock.ForegroundProperty, "ColorBrush1");
            vendor.SetResourceReference(TextBlock.ForegroundProperty, "ColorBrushGray3");

            var stack = new StackPanel { Orientation = Orientation.Vertical, Margin = new Thickness(8, 8, 8, 8) };
            stack.Children.Add(preview);
            stack.Children.Add(caption);

            var tile = new Border
            {
                Width = 150,
                Height = 96,
                Margin = new Thickness(0, 0, 12, 12),
                CornerRadius = new CornerRadius(12),
                BorderThickness = new Thickness(1.5),
                Cursor = Cursors.Hand,
                Tag = th.Id,
                ToolTip = $"{th.Vendor} · {th.Name}\n{th.Hint}",
                Child = stack,
            };
            tile.SetResourceReference(Border.BackgroundProperty, "ColorBrushSurfaceSolid");
            tile.MouseLeftButtonUp += ThemeTile_Click;
            tile.MouseEnter += ThemeTile_MouseEnter;
            tile.MouseLeave += ThemeTile_MouseLeave;
            _themeTiles[th.Id] = tile;
            ThemeGalleryPanel.Children.Add(tile);
        }
    }

    private void ApplyTileStyle(Border tile, bool selected, bool hover = false)
    {
        if (selected)
        {
            tile.SetResourceReference(Border.BorderBrushProperty, "ColorBrush3");
            tile.BorderThickness = new Thickness(2);
        }
        else
        {
            tile.SetResourceReference(Border.BorderBrushProperty, hover ? "ColorBrush4" : "ColorBrushCardBorder");
            tile.BorderThickness = new Thickness(1);
        }
    }

    private void RefreshThemeGallerySelection()
    {
        foreach (var kv in _themeTiles) ApplyTileStyle(kv.Value, kv.Key == ThemeManager.ThemeNow);
    }

    private void ThemeTile_MouseEnter(object sender, MouseEventArgs e)
    {
        if (sender is Border tile && tile.Tag is int id && id != ThemeManager.ThemeNow)
            ApplyTileStyle(tile, false, hover: true);
    }

    private void ThemeTile_MouseLeave(object sender, MouseEventArgs e)
    {
        if (sender is Border tile && tile.Tag is int id) ApplyTileStyle(tile, id == ThemeManager.ThemeNow);
    }

    private void ThemeTile_Click(object sender, MouseButtonEventArgs e)
    {
        if (sender is not Border tile || tile.Tag is not int id || _loading) return;
        _config.UiLauncherTheme = id;
        ApplyFromUi($"已切换风格：{StyleLabel(id)}");
    }

    private void AppearanceRadio_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading || !IsLoaded) return;
        if (sender is not FrameworkElement fe || fe.Tag is not string tag || !int.TryParse(tag, out var mode)) return;
        _config.UiAppearance = mode;
        ApplyFromUi($"显示模式：{ModeLabel(mode)}");
    }

    private void ColorfulCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading || !IsLoaded) return;
        _config.UiBackgroundGradient = ColorfulCheck.IsChecked == true;
        ApplyFromUi(_config.UiBackgroundGradient ? "已开启渐变背景" : "已切换为纯色背景");
    }

    private void ApplyFromUi(string message)
    {
        ThemeManager.Apply(_config.UiLauncherTheme, (AppearanceMode)_config.UiAppearance, _config.UiBackgroundGradient, force: true);
        ApplyWindowChromeShape();
        UpdateUi(); // 代码后置里动态设置的画刷（状态徽标 / 启动按钮文字等）同步刷新
        RefreshThemeGallerySelection();
        SaveConfig();
        UpdateThemeHint(message);
        AppendLog($"[外观] 风格={StyleLabel(_config.UiLauncherTheme)}，模式={ModeLabel(_config.UiAppearance)}，当前={ThemeManager.AppearanceName()}");
    }

    private void UpdateThemeHint(string? message)
    {
        if (ThemeHintText != null)
        {
            ThemeHintText.Foreground = SuccessBrush;
            ThemeHintText.Text = message ?? "风格与显示模式会自动保存到 config.json。";
        }
        if (AppearanceHintText != null)
            AppearanceHintText.Text = $"当前生效：{ThemeManager.AppearanceName()} · 系统为{(ThemeManager.SystemDark ? "深色" : "浅色")}";
    }

    private static string StyleLabel(int id)
    {
        var t = ThemeManager.Themes.FirstOrDefault(x => x.Id == id);
        return t == null ? "Apple 液态玻璃" : $"{t.Vendor} {t.Name}";
    }
}
