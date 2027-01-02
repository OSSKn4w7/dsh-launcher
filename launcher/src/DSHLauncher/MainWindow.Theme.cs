using System.Windows;
using System.Windows.Controls;

namespace DSHLauncher;

// PCL2 主题（ModSecret.ThemeRefresh）的启动器侧接线：设置页「其他 → 外观」与 config 持久化。
public partial class MainWindow
{
    private void InitThemeUi()
    {
        if (ThemeCombo == null) return;
        _loading = true;
        try
        {
            ThemeCombo.Items.Clear();
            foreach (var t in ThemeManager.Themes)
                ThemeCombo.Items.Add(new ComboBoxItem { Content = t.Name, Tag = t.Id });
            ThemeCombo.SelectedIndex = Math.Clamp(_config.UiLauncherTheme, 0, ThemeManager.Themes.Count - 1);
            ColorfulCheck.IsChecked = _config.UiBackgroundColorful;
            ThemeHueBox.Text = _config.UiLauncherHue.ToString();
            ThemeSatBox.Text = _config.UiLauncherSat.ToString();
            ThemeLightBox.Text = _config.UiLauncherLight.ToString();
            ThemeDeltaBox.Text = _config.UiLauncherDelta.ToString();
        }
        finally { _loading = false; }
    }

    /// <summary>启动时调用：把 _config 里的 UiLauncher* 灌进 ThemeManager（PCL 的 UiLauncherHue 等设置键）。</summary>
    private void ApplyThemeFromConfig()
    {
        ThemeManager.CustomHue = _config.UiLauncherHue;
        ThemeManager.CustomSat = _config.UiLauncherSat;
        ThemeManager.CustomLight = _config.UiLauncherLight;
        ThemeManager.CustomDelta = _config.UiLauncherDelta;
        ThemeManager.Apply(_config.UiLauncherTheme, _config.UiBackgroundColorful);
    }

    private static string ThemeName(int id) => ThemeManager.Themes.FirstOrDefault(t => t.Id == id)?.Name ?? "龙猫蓝";

    private void ThemeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || !IsLoaded) return;
        ApplyThemeFromUi();
    }

    private void ColorfulCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading || !IsLoaded) return;
        ApplyThemeFromUi();
    }

    private void ApplyTheme_Click(object sender, RoutedEventArgs e) => ApplyThemeFromUi();

    private void ApplyThemeFromUi()
    {
        if (ThemeCombo.SelectedItem is not ComboBoxItem item || item.Tag is not int id) return;

        if (id == 14)
        {
            if (!int.TryParse(ThemeHueBox.Text.Trim(), out var hue) || hue < 0 || hue > 360 ||
                !int.TryParse(ThemeSatBox.Text.Trim(), out var sat) || sat < 0 || sat > 100 ||
                !int.TryParse(ThemeLightBox.Text.Trim(), out var light) || light < 0 || light > 100 ||
                !int.TryParse(ThemeDeltaBox.Text.Trim(), out var delta) || delta < 0 || delta > 180)
            {
                ThemeHintText.Foreground = DangerBrush;
                ThemeHintText.Text = "自定义参数范围：色相 0-360，饱和 0-100，亮度 0-100，顶栏差值 0-180";
                return;
            }
            _config.UiLauncherHue = hue;
            _config.UiLauncherSat = sat;
            _config.UiLauncherLight = light;
            _config.UiLauncherDelta = delta;
            ThemeManager.CustomHue = hue;
            ThemeManager.CustomSat = sat;
            ThemeManager.CustomLight = light;
            ThemeManager.CustomDelta = delta;
        }

        _config.UiLauncherTheme = id;
        _config.UiBackgroundColorful = ColorfulCheck.IsChecked == true;
        ThemeManager.Apply(id, _config.UiBackgroundColorful, force: true);
        UpdateUi();      // 代码后置里动态设置的画刷（状态徽标/启动按钮文字）也随主题刷新
        SaveConfig();
        ThemeHintText.Foreground = SuccessBrush;
        ThemeHintText.Text = $"已应用主题：{ThemeName(id)} ✓";
        AppendLog($"[外观] 主题 → {ThemeName(id)}（hue={ThemeManager.ColorHue}, sat={ThemeManager.ColorSat}, lightΔ={ThemeManager.ColorLightAdjust}, colorful={ThemeManager.BackgroundColorful}）");
    }
}
