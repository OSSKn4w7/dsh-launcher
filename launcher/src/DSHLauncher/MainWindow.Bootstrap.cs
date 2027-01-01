using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace DSHLauncher;

public partial class MainWindow
{
    private enum FirstRunChoice { Keep, Delete, Exit }

    /// <summary>
    /// 单 EXE 模式：以 EXE 所在目录为根目录。首次运行时负责：
    /// 1) 拒绝在驱动器根目录 / 系统目录 / 桌面文档等受保护目录初始化；
    /// 2) 空目录 → 直接初始化；
    /// 3) 非空目录 → 询问用户「保留并初始化 / 删除后初始化（二次确认）/ 不使用此目录」。
    /// </summary>
    private bool PrepareRootDirectory()
    {
        try
        {
            // 已经初始化过（存在本程序的实例注册表或数据目录）→ 正常启动，不打扰用户
            if (File.Exists(Path.Combine(_rootDir, "launcher", "instances.json")) ||
                (Directory.Exists(Path.Combine(_rootDir, "home")) && Directory.Exists(Path.Combine(_rootDir, "workspace"))))
                return true;

            var exeFull = Path.GetFullPath(Environment.ProcessPath ?? Path.Combine(_rootDir, "DSH Launcher.exe"));

            if (IsProtectedDirectory(_rootDir))
            {
                ShowBlockedDirectoryDialog(_rootDir);
                return false;
            }

            while (true)
            {
                var others = new List<string>();
                foreach (var entry in Directory.EnumerateFileSystemEntries(_rootDir))
                {
                    if (string.Equals(Path.GetFullPath(entry), exeFull, StringComparison.OrdinalIgnoreCase)) continue;
                    others.Add(entry);
                }

                if (others.Count == 0)
                {
                    InitializeDirectoryLayout();
                    return true;
                }

                var choice = ShowFirstRunDialog(_rootDir, others);
                if (choice == FirstRunChoice.Exit)
                {
                    TryOpenFolder(_rootDir);
                    return false;
                }
                if (choice == FirstRunChoice.Keep)
                {
                    InitializeDirectoryLayout();
                    return true;
                }

                // Delete：必须二次确认
                var preview = string.Join("\n", others.Take(12).Select(Path.GetFileName));
                if (others.Count > 12) preview += $"\n…… 等共 {others.Count} 项";
                var confirm = MessageBox.Show(
                    $"将永久删除以下 {others.Count} 个项目，删除后无法恢复：\n\n{preview}\n\n目录：{_rootDir}\n\n确认删除并在此目录初始化？",
                    "再次确认：删除现有文件", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
                if (confirm != MessageBoxResult.Yes) continue;

                var failed = new List<string>();
                foreach (var entry in others)
                {
                    try
                    {
                        if (Directory.Exists(entry)) Directory.Delete(entry, true);
                        else if (File.Exists(entry)) File.Delete(entry);
                    }
                    catch (Exception ex)
                    {
                        failed.Add($"{Path.GetFileName(entry)}：{ex.Message}");
                    }
                }

                if (failed.Count > 0)
                {
                    MessageBox.Show(
                        "以下项目删除失败（可能被占用或无权限）：\n\n" + string.Join("\n", failed.Take(10)) +
                        "\n\n已停止初始化。请手动清理该目录，或把 DSH Launcher.exe 复制到一个空文件夹中运行。",
                        "删除失败", MessageBoxButton.OK, MessageBoxImage.Error);
                    return false;
                }

                InitializeDirectoryLayout();
                return true;
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                "初始化目录失败：" + ex.Message + "\n\n请将 DSH Launcher.exe 复制到一个有写入权限的空文件夹中重试。",
                "DSH Launcher", MessageBoxButton.OK, MessageBoxImage.Error);
            return false;
        }
    }

    private static bool IsUnder(string full, string root)
    {
        var r = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return full.StartsWith(r + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsProtectedDirectory(string dir)
    {
        var full = Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

        // 驱动器根目录（C:\ / D:\ ...）或 UNC 根
        if (full.Length <= 2) return true;
        var pathRoot = Path.GetPathRoot(full);
        if (!string.IsNullOrEmpty(pathRoot) &&
            string.Equals(full + Path.DirectorySeparatorChar, Path.GetFullPath(pathRoot), StringComparison.OrdinalIgnoreCase))
            return true;

        // 系统 / 程序目录：其下任意位置都拒绝
        foreach (var s in new[]
                 {
                     Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                     Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                     Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                     Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                 })
        {
            if (string.IsNullOrWhiteSpace(s)) continue;
            var p = Path.GetFullPath(s).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (string.Equals(full, p, StringComparison.OrdinalIgnoreCase) || IsUnder(full, p)) return true;
        }

        // 用户主目录 / 桌面 / 文档 / 下载 / 应用数据等：仅保护目录本身（子文件夹允许，用户可自建空文件夹）
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        foreach (var s in new[]
                 {
                     userProfile,
                     Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                     Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                     Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                     Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                     string.IsNullOrWhiteSpace(userProfile) ? "" : Path.Combine(userProfile, "Downloads"),
                     string.IsNullOrWhiteSpace(userProfile) ? "" : Path.Combine(userProfile, "OneDrive"),
                 })
        {
            if (string.IsNullOrWhiteSpace(s)) continue;
            var p = Path.GetFullPath(s).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (string.Equals(full, p, StringComparison.OrdinalIgnoreCase)) return true;
        }

        return false;
    }

    private static Brush ResBrush(string key, Color fallback)
    {
        return Application.Current?.TryFindResource(key) as Brush ?? new SolidColorBrush(fallback);
    }

    private static void TryOpenFolder(string dir)
    {
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = true });
        }
        catch { /* best effort */ }
    }

    private void ShowBlockedDirectoryDialog(string dir)
    {
        var full = Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var isDriveRoot = full.Length <= 2 ||
                          string.Equals(full + Path.DirectorySeparatorChar, Path.GetFullPath(Path.GetPathRoot(full)!), StringComparison.OrdinalIgnoreCase);
        var reason = isDriveRoot
            ? "这是驱动器根目录（例如 C:\\）。"
            : "这是系统目录或用户常用目录（如 Windows、Program Files、桌面、文档、下载等）。";

        var msg =
            $"当前目录不能用于初始化：\n{full}\n\n{reason}\n" +
            "为避免污染系统、误删或改动你的文件，本程序不会在此目录初始化、写入或删除任何内容。\n\n" +
            "请新建一个空文件夹（例如 D:\\DSH-Clean），把 DSH Launcher.exe 复制进去后再运行。\n\n" +
            "点击「确定」打开所在文件夹，点击「取消」退出。";
        var r = MessageBox.Show(msg, "DSH Launcher · 请更换目录", MessageBoxButton.OKCancel, MessageBoxImage.Warning);
        if (r == MessageBoxResult.OK) TryOpenFolder(dir);
    }

    private FirstRunChoice ShowFirstRunDialog(string dir, List<string> others)
    {
        var win = new Window
        {
            Title = "DSH Launcher · 初始化目录",
            Width = 560,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            ResizeMode = ResizeMode.NoResize,
            Topmost = true,
            ShowInTaskbar = false,
            Background = Brushes.White,
        };
        if (Application.Current?.TryFindResource("AppFont") is FontFamily ff) win.FontFamily = ff;

        var panel = new StackPanel { Margin = new Thickness(22) };
        panel.Children.Add(new TextBlock
        {
            Text = "当前目录不是空的",
            FontSize = 17,
            FontWeight = FontWeights.Bold,
            Foreground = ResBrush("TextPrimary", Color.FromRgb(0x34, 0x3D, 0x4A)),
        });
        panel.Children.Add(new TextBlock
        {
            Text = $"目录：{dir}",
            FontSize = 12,
            Foreground = ResBrush("TextSecondary", Color.FromRgb(0x73, 0x73, 0x73)),
            Margin = new Thickness(0, 8, 0, 0),
            TextWrapping = TextWrapping.Wrap,
        });

        var preview = string.Join("、", others.Take(8).Select(Path.GetFileName));
        if (others.Count > 8) preview += $" 等共 {others.Count} 项";
        panel.Children.Add(new TextBlock
        {
            Text = $"发现 {others.Count} 个其他项目：{preview}",
            FontSize = 12.5,
            Foreground = ResBrush("TextPrimary", Color.FromRgb(0x34, 0x3D, 0x4A)),
            Margin = new Thickness(0, 6, 0, 0),
            TextWrapping = TextWrapping.Wrap,
            MaxHeight = 78,
            TextTrimming = TextTrimming.CharacterEllipsis,
        });
        panel.Children.Add(new TextBlock
        {
            Text = "首次使用需要在当前目录初始化运行数据（home、workspace、versions、app、launcher）。请选择处理方式：",
            FontSize = 12.5,
            Foreground = ResBrush("TextPrimary", Color.FromRgb(0x34, 0x3D, 0x4A)),
            Margin = new Thickness(0, 12, 0, 0),
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 20,
        });

        var choice = FirstRunChoice.Exit;

        Button MakeButton(string text, string styleKey, bool danger = false)
        {
            var b = new Button
            {
                Content = text,
                FontSize = 13,
                Height = 38,
                Margin = new Thickness(0, 8, 0, 0),
                HorizontalContentAlignment = HorizontalAlignment.Center,
                Cursor = System.Windows.Input.Cursors.Hand,
            };
            if (Application.Current?.TryFindResource(styleKey) is Style st) b.Style = st;
            else b.Padding = new Thickness(12, 8, 12, 8);
            return b;
        }

        var btnKeep = MakeButton("保留现有文件并继续初始化", "PrimaryButton");
        btnKeep.Click += (_, _) => { choice = FirstRunChoice.Keep; win.DialogResult = true; };
        panel.Children.Add(btnKeep);

        var btnDelete = MakeButton("删除现有文件后初始化……（需再次确认）", "SecondaryButton");
        btnDelete.Click += (_, _) => { choice = FirstRunChoice.Delete; win.DialogResult = true; };
        panel.Children.Add(btnDelete);

        var btnExit = MakeButton("不使用此目录（打开文件夹后退出）", "SecondaryButton");
        btnExit.Click += (_, _) => { choice = FirstRunChoice.Exit; win.DialogResult = true; };
        panel.Children.Add(btnExit);

        win.Content = panel;
        win.ShowDialog();
        return choice;
    }

    /// <summary>创建本程序需要的目录骨架与默认配置（不会删除任何已有文件）。</summary>
    private void InitializeDirectoryLayout()
    {
        Directory.CreateDirectory(Path.Combine(_rootDir, "launcher"));
        Directory.CreateDirectory(Path.Combine(_rootDir, "versions"));
        Directory.CreateDirectory(Path.Combine(_rootDir, "home"));
        var ws = Path.Combine(_rootDir, "workspace");
        Directory.CreateDirectory(ws);
        foreach (var sub in WorkspaceSubDirs)
            Directory.CreateDirectory(Path.Combine(ws, sub));

        var cfg = Path.Combine(_rootDir, "launcher", "config.json");
        if (!File.Exists(cfg))
        {
            File.WriteAllText(cfg,
                "{\n  \"Profile\": \"web\",\n  \"Port\": \"0\",\n  \"ExtraArgs\": \"\",\n  \"Proxy\": \"\",\n  \"AutoOpen\": true,\n  \"StopOnClose\": true,\n  \"ShortcutPromptShown\": false\n}\n",
                new UTF8Encoding(false));
        }
    }

    /// <summary>首次启动且 app\ 缺失时：通过 npm 自动安装最新版 @deepseek-ai/dsh 到 app\。</summary>
    private async Task BootstrapDshAsync()
    {
        if (_bootstrapping) return;
        _bootstrapping = true;
        try
        {
            var appDir = Path.Combine(_rootDir, "app");
            Directory.CreateDirectory(appDir);
            AppendLog("[初始化] 未检测到 @deepseek-ai/dsh，正在自动安装最新版到 app\\（首次启动需要联网，使用 npm）...");
            WriteLogFile("bootstrap", $"npm install --prefix \"{appDir}\" @deepseek-ai/dsh@latest");

            var (exitCode, _) = await RunNpmInstallAsync(appDir, "latest", null);
            if (exitCode != 0 && string.IsNullOrWhiteSpace(_config.Proxy))
            {
                AppendLog("[初始化] 直连安装失败，尝试通过本机代理 127.0.0.1:7897 重试...");
                (exitCode, _) = await RunNpmInstallAsync(appDir, "latest", "http://127.0.0.1:7897");
            }

            if (exitCode == 0)
            {
                ApplyActiveVersion();
                RefreshVersionUi();
                UpdateUi();
                UpdateCommandPreview();
                AppendLog($"[初始化] @deepseek-ai/dsh {_dshVersion} 安装完成，可以点击「启动 DSH」。");
                WriteLogFile("bootstrap", $"dsh {_dshVersion} installed");
            }
            else
            {
                AppendLog("[初始化] 自动安装 dsh 失败：请确认已安装 Node.js 且网络可用；也可以打开「下载」页选择版本安装，或手动执行 npm install --prefix app @deepseek-ai/dsh@latest。");
            }
        }
        catch (Exception ex)
        {
            AppendLog("[初始化] 自动安装 dsh 异常：" + ex.Message + "（请确认已安装 Node.js，或手动执行 npm install --prefix app @deepseek-ai/dsh@latest）");
        }
        finally
        {
            _bootstrapping = false;
        }
    }
}
