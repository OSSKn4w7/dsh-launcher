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
            AppendLog("[自检] 正在运行干净性自检 ...");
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
        sb.AppendLine("=== Clean DSH 环境自检 ===");
        sb.AppendLine($"[信息] 当前实例: {_activeInstance.Name} · 根目录 {ResolveInstanceDir(_activeInstance)}");

        var binOk = File.Exists(_dshBin);
        okAll &= binOk;
        sb.AppendLine($"{(binOk ? "[通过]" : "[失败]")} DSH 入口: {_dshBin}");
        sb.AppendLine($"{(binOk ? "[通过]" : "[失败]")} DSH 版本: {_dshVersion}（来自独立安装的 package.json）");

        var markers = new List<string>();
        try
        {
            var root = Path.Combine(_appDir, "node_modules", "@deepseek-ai");
            foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
            {
                var name = Path.GetFileName(file);
                if (name.Contains("infinite-gen-n", StringComparison.OrdinalIgnoreCase))
                {
                    markers.Add(file);
                    continue;
                }
                if (name.EndsWith(".js", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".mjs", StringComparison.OrdinalIgnoreCase))
                {
                    try
                    {
                        var content = File.ReadAllText(file);
                        if (content.Contains("infinite-gen-n-hide-console", StringComparison.Ordinal) ||
                            content.Contains("infinite-gen-n-child-process", StringComparison.Ordinal))
                            markers.Add(file);
                    }
                    catch { /* skip unreadable files */ }
                }
            }
        }
        catch (Exception ex)
        {
            sb.AppendLine($"[警告] 扫描旧版注入标记时出错: {ex.Message}");
        }

        okAll &= markers.Count == 0;
        if (markers.Count == 0)
            sb.AppendLine("[通过] 旧版注入标记检查: 未发现 infinite-gen-n / hide-console 等本地改动");
        else
        {
            sb.AppendLine($"[失败] 旧版注入标记检查: 发现 {markers.Count} 个文件包含旧版改动:");
            foreach (var m in markers.Take(8)) sb.AppendLine("        " + m);
        }

        var oldHome = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".dsh");
        bool separate;
        try
        {
            separate = !string.Equals(Path.GetFullPath(_homeDir).TrimEnd('\\'), Path.GetFullPath(oldHome).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
        }
        catch { separate = true; }
        okAll &= separate;
        sb.AppendLine($"{(separate ? "[通过]" : "[失败]")} DSH_HOME 独立于旧版 ~/.dsh: {_homeDir}");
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
        sb.AppendLine(okAll ? "=== 结论: 全部通过，干净实例配置正常 ===" : "=== 结论: 存在失败项，请查看上面标记 [失败] 的行 ===");
        return sb.ToString();
    }

    private async void CheckVersion_Click(object sender, RoutedEventArgs e)
    {
        var btn = sender as System.Windows.Controls.Button;
        if (btn != null) btn.IsEnabled = false;
        try
        {
            AppendLog("[检查] 正在运行干净版 dsh --version ...");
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
