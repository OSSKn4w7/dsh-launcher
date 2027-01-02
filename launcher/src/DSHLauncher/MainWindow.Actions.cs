using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;

namespace DSHLauncher;

public partial class MainWindow
{
    private void ProfilePill_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading || !IsLoaded) return;
        var profile = (sender as FrameworkElement)?.Tag?.ToString();
        if (string.IsNullOrWhiteSpace(profile)) return;
        if (string.Equals(_config.Profile, profile, StringComparison.OrdinalIgnoreCase))
        {
            UpdateCommandPreview();
            return;
        }
        _config.Profile = profile;
        _loading = true;
        try { SelectComboByText(SettingsProfileCombo, _config.Profile); }
        finally { _loading = false; }
        SaveConfig();
        UpdateCommandPreview();
        UpdateInstanceDetailUi();
        AppendLog($"[设置] 已切换 profile 为 {_config.Profile}" + (IsRunning ? "（重启 DSH 后生效）" : ""));
    }

    private void GoSettings_Click(object sender, RoutedEventArgs e) => NavSettings.IsChecked = true;

    private void OpenDir(string path)
    {
        try
        {
            Directory.CreateDirectory(path);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            AppendLog($"[警告] 打开目录失败 {path}: {ex.Message}");
        }
    }

    private void OpenWorkspace_Click(object sender, RoutedEventArgs e) => OpenDir(_workspaceDir);
    private void OpenApp_Click(object sender, RoutedEventArgs e) => OpenDir(_appDir);
    private void OpenHome_Click(object sender, RoutedEventArgs e) => OpenDir(_homeDir);
    private void OpenLogs_Click(object sender, RoutedEventArgs e) => OpenDir(_logsDir);
    private void OpenFiles_Click(object sender, RoutedEventArgs e) => OpenDir(Path.Combine(_workspaceDir, "files"));
    private void OpenTemp_Click(object sender, RoutedEventArgs e) => OpenDir(Path.Combine(_workspaceDir, "temp"));

    private void OpenWorkspaceSub_Click(object sender, RoutedEventArgs e)
    {
        var sub = (sender as FrameworkElement)?.Tag?.ToString();
        if (!string.IsNullOrWhiteSpace(sub))
            OpenDir(Path.Combine(_workspaceDir, sub));
    }

    private void CopyLog_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var text = LogPageBox.Visibility == Visibility.Visible ? LogPageBox.Text : LogBox.Text;
            Clipboard.SetText(string.IsNullOrEmpty(text) ? "" : text);
            AppendLog("[日志] 已复制到剪贴板。");
        }
        catch (Exception ex)
        {
            AppendLog($"[警告] 复制日志失败: {ex.Message}");
        }
    }

    private void SaveLog_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Title = "保存 DSH 日志",
            FileName = $"dsh-log-{DateTime.Now:yyyyMMdd-HHmmss}.log",
            Filter = "日志文件 (*.log)|*.log|文本文件 (*.txt)|*.txt",
            InitialDirectory = _logsDir,
        };
        if (dlg.ShowDialog() == true)
        {
            try
            {
                var text = LogPageBox.Visibility == Visibility.Visible ? LogPageBox.Text : LogBox.Text;
                File.WriteAllText(dlg.FileName, text, Encoding.UTF8);
                AppendLog($"[日志] 已保存到 {dlg.FileName}");
            }
            catch (Exception ex)
            {
                AppendLog($"[警告] 保存日志失败: {ex.Message}");
            }
        }
    }

    private void ClearLog_Click(object sender, RoutedEventArgs e)
    {
        LogBox.Clear();
        LogPageBox.Clear();
        AppendLog($"[日志] 显示已清空；完整日志文件保留在 {_logFile}");
    }

    private void RefreshLog_Click(object sender, RoutedEventArgs e)
    {
        UpdateUi();
        UpdateCommandPreview();
        if (AutoScrollCheck.IsChecked == true) LogBox.ScrollToEnd();
        if (AutoScrollPageCheck.IsChecked == true) LogPageBox.ScrollToEnd();
        AppendLog("[刷新] 状态与界面已刷新。");
    }

    private void ScrollBottom_Click(object sender, RoutedEventArgs e)
    {
        LogBox.ScrollToEnd();
        LogPageBox.ScrollToEnd();
    }

    private void SaveSettings_Click(object sender, RoutedEventArgs e)
    {
        _config.Profile = ComboText(SettingsProfileCombo);
        var portText = PortBox.Text.Trim();
        if (!int.TryParse(portText, out var port) || port < 0 || port > 65535)
        {
            SettingsHintText.Foreground = DangerBrush;
            SettingsHintText.Text = "端口必须是 0-65535 的数字";
            return;
        }
        _config.Port = port.ToString();
        _config.ExtraArgs = ExtraArgsBox.Text.Trim();
        _config.Proxy = ProxyBox.Text.Trim();
        _config.AutoOpen = AutoOpenCheck.IsChecked == true;
        _config.StopOnClose = StopOnCloseCheck.IsChecked == true;
        SaveConfig();
        _loading = true;
        try { SetProfilePills(_config.Profile); }
        finally { _loading = false; }
        UpdateCommandPreview();
        UpdateInstanceDetailUi();
        SettingsHintText.Foreground = SuccessBrush;
        SettingsHintText.Text = "已保存 ✓";
        AppendLog($"[设置] 已保存: profile={_config.Profile}, port={_config.Port}, autoOpen={_config.AutoOpen}, stopOnClose={_config.StopOnClose}");
    }

    private void ResetSettings_Click(object sender, RoutedEventArgs e)
    {
        _config.Profile = "web";
        _config.Port = "0";
        _config.ExtraArgs = "";
        _config.Proxy = "";
        _config.AutoOpen = true;
        _config.StopOnClose = true;
        _config.UiLauncherTheme = 0;
        _config.UiBackgroundColorful = true;
        _config.UiLauncherHue = 210;
        _config.UiLauncherSat = 85;
        _config.UiLauncherLight = 20;
        _config.UiLauncherDelta = 90;
        ApplyThemeFromConfig();
        SaveConfig();
        LoadSettingsToUi();
        SettingsHintText.Foreground = SuccessBrush;
        SettingsHintText.Text = "已恢复默认 ✓";
    }
}
