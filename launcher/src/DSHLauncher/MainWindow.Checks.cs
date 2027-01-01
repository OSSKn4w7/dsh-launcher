using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;

namespace DSHLauncher;

public partial class MainWindow
{
    private void ShowCheckResult(string title, string text)
    {
        SelfCheckBox.Text = text;
        ToolsResultText.Text = text;
        AppendLog($"[{title}] 结果已输出到「实例」与「工具」页面。");
        foreach (var line in text.Split('\n'))
        {
            var t = line.TrimEnd('\r');
            if (t.Length > 0) WriteLogFile(title, t);
        }
    }

    private async void RunSelfCheck_Click(object sender, RoutedEventArgs e)
    {
        var btn = sender as System.Windows.Controls.Button;
        if (btn != null) btn.IsEnabled = false;
        try
        {
            AppendLog("[自检] 正在运行环境自检 ...");
            var text = await Task.Run(() => BuildSelfCheckText());
            ShowCheckResult("自检", text);
        }
        catch (Exception ex)
        {
            AppendLog($"[自检] 失败: {ex.Message}");
        }
        finally
        {
            if (btn != null) btn.IsEnabled = true;
        }
    }

    private string BuildSelfCheckText()
    {
        var sb = new StringBuilder();
        var okAll = true;
        sb.AppendLine("=== DSH 环境自检 ===");
        sb.AppendLine($"[信息] 当前实例: {_activeInstance.Name} · 实例目录 {ResolveInstanceDir(_activeInstance)}");

        var binOk = File.Exists(_dshBin);
        okAll &= binOk;
        sb.AppendLine($"{(binOk ? "[通过]" : "[失败]")} DSH 入口: {_dshBin}");
        sb.AppendLine($"{(binOk ? "[通过]" : "[失败]")} DSH 版本: {_dshVersion}");

        var defaultHome = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".dsh");
        bool separate;
        try
        {
            separate = !string.Equals(Path.GetFullPath(_homeDir).TrimEnd('\\'), Path.GetFullPath(defaultHome).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
        }
        catch { separate = true; }
        okAll &= separate;
        sb.AppendLine($"{(separate ? "[通过]" : "[失败]")} DSH_HOME 使用独立目录（不同于默认 ~/.dsh）: {_homeDir}");
        sb.AppendLine($"{(Directory.Exists(_homeDir) ? "[通过]" : "[失败]")} DSH_HOME 目录存在");

        var subs = new[] { "projects", "documents", "data", "outputs", "files", "temp" };
        foreach (var sub in subs)
        {
            var dir = Path.Combine(_workspaceDir, sub);
            var exists = Directory.Exists(dir);
            okAll &= exists;
            sb.AppendLine($"{(exists ? "[通过]" : "[失败]")} 工作区目录 {sub}: {dir}");
        }

        if (File.Exists(_configPath))
            sb.AppendLine($"[信息] 启动器配置: {_configPath}");
        sb.AppendLine(okAll ? "=== 结论: 全部通过，实例环境正常 ===" : "=== 结论: 存在异常项，请查看上面标记 [失败] 的行 ===");
        return sb.ToString();
    }

    private async void CheckVersion_Click(object sender, RoutedEventArgs e)
    {
        var btn = sender as System.Windows.Controls.Button;
        if (btn != null) btn.IsEnabled = false;
        try
        {
            AppendLog("[检查] 正在运行 dsh --version ...");
            var result = await Task.Run(() =>
            {
                try
                {
                    var psi = new ProcessStartInfo
                    {
                        FileName = _nodeExe,
                        Arguments = $"\"{_dshBin}\" --version",
                        WorkingDirectory = _workspaceDir,
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        StandardOutputEncoding = Encoding.UTF8,
                        StandardErrorEncoding = Encoding.UTF8,
                    };
                    psi.Environment["DSH_HOME"] = _homeDir;
                    psi.Environment["NODE_OPTIONS"] = "";
                    psi.Environment.Remove("NODE_PATH");
                    using var p = Process.Start(psi);
                    if (p == null) return "无法启动进程";
                    var stdout = p.StandardOutput.ReadToEnd();
                    var stderr = p.StandardError.ReadToEnd();
                    if (!p.WaitForExit(15000))
                    {
                        try { p.Kill(entireProcessTree: true); } catch { }
                        return "检查超时（15s）";
                    }
                    var text = new StringBuilder();
                    text.AppendLine($"退出码: {p.ExitCode}");
                    text.AppendLine($"stdout: {stdout.Trim()}");
                    if (!string.IsNullOrWhiteSpace(stderr)) text.AppendLine($"stderr: {stderr.Trim()}");
                    text.AppendLine($"安装目录: {_appDir}");
                    text.AppendLine($"DSH_HOME: {_homeDir}");
                    return text.ToString();
                }
                catch (Exception ex)
                {
                    return "运行失败: " + ex.Message;
                }
            });
            ToolsResultText.Text = result;
            SelfCheckBox.Text = result;
            AppendLog("[检查] " + result.Replace("\r", "").Replace("\n", " | "));
        }
        finally
        {
            if (btn != null) btn.IsEnabled = true;
        }
    }
}
