using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace DSHLauncher;

public partial class MainWindow
{
    private Action? _modalPrimaryAction;
    private Action? _modalSecondaryAction;

    /// <summary>PCL 风格应用内模态弹窗：主窗口内遮罩 + 白色圆角卡片，不新开窗口。</summary>
    private void ShowPclModal(string title, string message, string primaryText, Action? primaryAction,
        string? secondaryText = null, Action? secondaryAction = null)
    {
        if (ModalOverlay == null)
        {
            primaryAction?.Invoke();
            return;
        }
        ModalTitle.Text = title;
        ModalMessage.Text = message;
        ModalPrimaryButton.Content = primaryText;
        _modalPrimaryAction = primaryAction;
        _modalSecondaryAction = secondaryAction;
        if (!string.IsNullOrEmpty(secondaryText))
        {
            ModalSecondaryButton.Content = secondaryText;
            ModalSecondaryButton.Visibility = Visibility.Visible;
        }
        else
        {
            ModalSecondaryButton.Visibility = Visibility.Collapsed;
        }

        ModalOverlay.Visibility = Visibility.Visible;
        ModalOverlay.Opacity = 0;
        ModalOverlay.BeginAnimation(UIElement.OpacityProperty,
            new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(140)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } });
        if (ModalCard.RenderTransform is ScaleTransform sc)
        {
            var ease = new QuadraticEase { EasingMode = EasingMode.EaseOut };
            sc.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.96, 1, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
            sc.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.96, 1, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
        }
    }

    private void ClosePclModal()
    {
        if (ModalOverlay != null) ModalOverlay.Visibility = Visibility.Collapsed;
        _modalPrimaryAction = null;
        _modalSecondaryAction = null;
    }

    private void ModalPrimary_Click(object sender, RoutedEventArgs e)
    {
        var action = _modalPrimaryAction;
        _modalPrimaryAction = null;
        action?.Invoke();
    }

    private void ModalSecondary_Click(object sender, RoutedEventArgs e)
    {
        var action = _modalSecondaryAction;
        _modalSecondaryAction = null;
        action?.Invoke();
    }

    /// <summary>首次启动检查桌面快捷方式：只在第一次弹窗询问，之后不再自动询问。</summary>
    private void CheckDesktopShortcutPrompt()
    {
        if (_config.ShortcutPromptShown)
            return;

        _config.ShortcutPromptShown = true;
        SaveConfig();

        string desktop;
        try { desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory); }
        catch { return; }
        if (string.IsNullOrWhiteSpace(desktop)) return;

        var lnk = Path.Combine(desktop, "DSH Launcher.lnk");
        if (File.Exists(lnk))
        {
            AppendLog("[快捷方式] 桌面已存在 DSH Launcher 快捷方式，无需创建。");
            return;
        }

        ShowPclModal(
            "创建桌面快捷方式",
            "未在桌面发现 DSH Launcher 快捷方式。\n\n是否在桌面创建一个快捷方式，方便以后直接启动？\n此提示仅在首次启动时出现一次。",
            "创建快捷方式",
            () =>
            {
                ClosePclModal();
                CreateDesktopShortcut(lnk);
            },
            "暂不创建",
            () =>
            {
                ClosePclModal();
                AppendLog("[快捷方式] 已跳过创建桌面快捷方式（之后可手动创建）。");
            });
    }

    private void CreateDesktopShortcut(string lnkPath)
    {
        try
        {
            var exe = Environment.ProcessPath ?? Path.Combine(_rootDir, "DSH Launcher.exe");
            var exeFull = Path.GetFullPath(exe);
            var script = string.Join("; ",
                "$ws = New-Object -ComObject WScript.Shell",
                $"$s = $ws.CreateShortcut('{lnkPath.Replace("'", "''")}')",
                $"$s.TargetPath = '{exeFull.Replace("'", "''")}'",
                $"$s.WorkingDirectory = '{_rootDir.Replace("'", "''")}'",
                $"$s.IconLocation = '{exeFull.Replace("'", "''")},0'",
                "$s.Description = 'DSH Launcher'",
                "$s.Save()");
            var encoded = Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(script));
            var psi = new System.Diagnostics.ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = "-NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + encoded,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            using var p = System.Diagnostics.Process.Start(psi);
            p?.WaitForExit(10000);
            if (p != null && p.ExitCode == 0 && File.Exists(lnkPath))
            {
                AppendLog($"[快捷方式] 已在桌面创建快捷方式: {lnkPath}");
                WriteLogFile("launcher", $"desktop shortcut created: {lnkPath}");
            }
            else
            {
                AppendLog($"[快捷方式] 创建失败（退出码 {(p != null ? p.ExitCode.ToString() : "null")}）。请手动在桌面创建快捷方式并指向 {exeFull}。");
            }
        }
        catch (Exception ex)
        {
            AppendLog("[快捷方式] 创建失败: " + ex.Message);
        }
    }
}
