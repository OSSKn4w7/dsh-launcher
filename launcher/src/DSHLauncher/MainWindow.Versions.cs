using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace DSHLauncher;

public partial class MainWindow
{
    private sealed record VersionEntry(string Dir, string Version, string Display);

    private bool _loadingVersions;
    private bool _versionInstalling;

    private static string? ReadDshVersionInDir(string appDir)
    {
        try
        {
            var pkg = Path.Combine(appDir, "node_modules", "@deepseek-ai", "dsh", "package.json");
            if (!File.Exists(pkg)) return null;
            using var doc = JsonDocument.Parse(File.ReadAllText(pkg, Encoding.UTF8));
            if (doc.RootElement.TryGetProperty("version", out var v) && v.GetString() is { Length: > 0 } ver)
                return ver;
        }
        catch { /* 目录不完整时忽略 */ }
        return null;
    }

    private List<VersionEntry> ScanInstalledVersions()
    {
        var list = new List<VersionEntry>();
        var builtinDir = Path.Combine(_rootDir, "app");
        var builtinVer = ReadDshVersionInDir(builtinDir);
        if (builtinVer != null)
            list.Add(new VersionEntry("app", builtinVer, $"dsh {builtinVer} · app（内置）"));

        try
        {
            if (Directory.Exists(_versionsDir))
            {
                foreach (var dir in Directory.GetDirectories(_versionsDir).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                {
                    var name = Path.GetFileName(dir);
                    if (name.StartsWith(".")) continue;
                    var ver = ReadDshVersionInDir(dir);
                    if (ver == null) continue;
                    var rel = Path.Combine("versions", name);
                    list.Add(new VersionEntry(rel, ver, $"dsh {ver} · versions\\{name}"));
                }
            }
        }
        catch { /* 扫描失败时保留已识别条目 */ }

        return list;
    }

    /// <summary>按当前实例绑定的 VersionDir 切换 _appDir / _dshBin / _dshVersion。</summary>
    private void ApplyActiveVersion()
    {
        var versions = ScanInstalledVersions();
        var wantedRel = string.IsNullOrWhiteSpace(_activeInstance.VersionDir) ? "app" : _activeInstance.VersionDir;
        var wantedFull = Path.GetFullPath(Path.Combine(_rootDir, wantedRel));
        var entry = versions.FirstOrDefault(v =>
            string.Equals(Path.GetFullPath(Path.Combine(_rootDir, v.Dir)), wantedFull, StringComparison.OrdinalIgnoreCase))
            ?? versions.FirstOrDefault();

        if (entry == null)
        {
            _appDir = Path.Combine(_rootDir, "app");
            _dshVersion = "未安装";
        }
        else
        {
            _appDir = Path.GetFullPath(Path.Combine(_rootDir, entry.Dir));
            _dshVersion = entry.Version;
        }
        _dshBin = Path.Combine(_appDir, "node_modules", "@deepseek-ai", "dsh", "lib", "bin.js");
    }

    private void RefreshVersionUi()
    {
        if (InstanceVersionCombo == null) return;
        var versions = ScanInstalledVersions();
        var activeFull = Path.GetFullPath(_appDir);

        _loadingVersions = true;
        try
        {
            InstanceVersionCombo.Items.Clear();
            ComboBoxItem? selected = null;
            foreach (var v in versions)
            {
                var item = new ComboBoxItem { Content = v.Display, Tag = v.Dir };
                InstanceVersionCombo.Items.Add(item);
                if (string.Equals(Path.GetFullPath(Path.Combine(_rootDir, v.Dir)), activeFull, StringComparison.OrdinalIgnoreCase))
                    selected = item;
            }
            if (selected != null) InstanceVersionCombo.SelectedItem = selected;
            else if (InstanceVersionCombo.Items.Count > 0) InstanceVersionCombo.SelectedIndex = 0;
        }
        finally
        {
            _loadingVersions = false;
        }

        if (InstAppText != null) InstAppText.Text = $"{_appDir}  (dsh {_dshVersion})";
    }

    private void AppendVersionLog(string text)
    {
        if (VersionInstallLog == null) return;
        if (!Dispatcher.CheckAccess())
        {
            _ = Dispatcher.BeginInvoke(new Action(() => AppendVersionLog(text)));
            return;
        }
        foreach (var raw in text.Replace("\r", "").Split('\n'))
        {
            if (raw.Length == 0) continue;
            VersionInstallLog.AppendText($"[{DateTime.Now:HH:mm:ss}] {raw}{Environment.NewLine}");
        }
        if (VersionInstallLog.Text.Length > 40_000)
            VersionInstallLog.Text = VersionInstallLog.Text[^40_000..];
        VersionInstallLog.ScrollToEnd();
        WriteLogFile("version", text);
    }

    private void InstanceVersionCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingVersions || !IsLoaded) return;
        if (InstanceVersionCombo.SelectedItem is not ComboBoxItem item || item.Tag is not string dir) return;

        var targetFull = Path.GetFullPath(Path.Combine(_rootDir, dir));
        if (string.Equals(targetFull, Path.GetFullPath(_appDir), StringComparison.OrdinalIgnoreCase)) return;

        _activeInstance.VersionDir = dir;
        SaveRegistry();
        ApplyActiveVersion();
        UpdateCommandPreview();
        UpdateInstanceDetailUi();
        RefreshVersionUi();
        AppendLog($"[版本] 实例「{_activeInstance.Name}」已绑定 dsh {_dshVersion}（{_appDir}）" + (IsRunning ? "，重启 DSH 后生效" : ""));
    }

    private void RescanVersions_Click(object sender, RoutedEventArgs e)
    {
        ApplyActiveVersion();
        RefreshVersionUi();
        UpdateInstanceDetailUi();
        AppendLog($"[版本] 已重新识别已安装的 dsh 版本（当前：{_dshVersion}）。");
    }

    private void InstallVersionBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            InstallVersion_Click(sender, e);
        }
    }

    private async void InstallVersion_Click(object sender, RoutedEventArgs e)
    {
        if (_versionInstalling) return;
        var spec = (InstallVersionBox.Text ?? "").Trim();
        if (spec.Length == 0)
        {
            AppendVersionLog("[提示] 请输入要安装的版本号，例如 0.4.0-rc.2 或 latest。");
            return;
        }
        if (spec.IndexOfAny(new[] { ' ', '"', '/', '\\', '&', '|', ';', '<', '>', '\t' }) >= 0)
        {
            AppendVersionLog($"[错误] 版本号包含非法字符：{spec}");
            return;
        }

        _versionInstalling = true;
        InstallVersionButton.IsEnabled = false;
        try
        {
            Directory.CreateDirectory(_versionsDir);
            var tempDir = Path.Combine(_versionsDir, ".installing_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"));
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);

            AppendVersionLog($"[安装] npm install --prefix \"{tempDir}\" \"@deepseek-ai/dsh@{spec}\" --prefer-online --no-audit --no-fund");
            AppendLog($"[版本] 开始安装 @deepseek-ai/dsh@{spec} ...");

            var (exitCode, _) = await RunNpmInstallAsync(tempDir, spec);
            if (exitCode != 0)
            {
                AppendVersionLog($"[失败] npm 退出码 {exitCode}，安装未完成。");
                AppendLog($"[版本] 安装 @deepseek-ai/dsh@{spec} 失败（退出码 {exitCode}）。");
                TryDeleteDir(tempDir);
                return;
            }

            var ver = ReadDshVersionInDir(tempDir);
            if (string.IsNullOrEmpty(ver))
            {
                AppendVersionLog("[失败] 安装完成但未找到 @deepseek-ai/dsh/package.json，目录已清理。");
                TryDeleteDir(tempDir);
                return;
            }

            var targetDir = Path.Combine(_versionsDir, ver);
            if (Directory.Exists(targetDir))
            {
                AppendVersionLog($"[提示] versions\\{ver} 已存在，保留已有版本目录。");
                TryDeleteDir(tempDir);
            }
            else
            {
                Directory.Move(tempDir, targetDir);
            }

            AppendVersionLog($"[完成] 已安装 @deepseek-ai/dsh@{ver} → {targetDir}");
            AppendLog($"[版本] 已安装 dsh {ver}，可在版本下拉框中为当前实例选择。");
            RefreshVersionUi();
        }
        catch (Exception ex)
        {
            AppendVersionLog($"[错误] {ex.Message}");
            AppendLog($"[版本] 安装失败: {ex.Message}");
        }
        finally
        {
            _versionInstalling = false;
            InstallVersionButton.IsEnabled = true;
        }
    }

    /// <summary>把指定版本安装到 versions\&lt;实际版本&gt;（下载页创建实例时复用）。</summary>
    private async Task<(bool Ok, string Version)> InstallDshVersionToVersionsAsync(string spec, Action<string> log)
    {
        try
        {
            Directory.CreateDirectory(_versionsDir);
            var tempDir = Path.Combine(_versionsDir, ".installing_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff"));
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);

            log($"[安装] npm install --prefix \"{tempDir}\" \"@deepseek-ai/dsh@{spec}\" --prefer-online --no-audit --no-fund");
            var (exitCode, _) = await RunNpmInstallAsync(tempDir, spec);
            if (exitCode != 0)
            {
                log($"[失败] npm 退出码 {exitCode}，安装未完成。");
                TryDeleteDir(tempDir);
                return (false, "");
            }

            var ver = ReadDshVersionInDir(tempDir);
            if (string.IsNullOrEmpty(ver))
            {
                log("[失败] 安装完成但未找到 @deepseek-ai/dsh/package.json，目录已清理。");
                TryDeleteDir(tempDir);
                return (false, "");
            }

            var targetDir = Path.Combine(_versionsDir, ver);
            if (Directory.Exists(targetDir))
            {
                log($"[提示] versions\\{ver} 已存在，保留已有版本目录。");
                TryDeleteDir(tempDir);
            }
            else
            {
                Directory.Move(tempDir, targetDir);
            }
            log($"[完成] 已安装 @deepseek-ai/dsh@{ver} → {targetDir}");
            return (true, ver);
        }
        catch (Exception ex)
        {
            log($"[错误] {ex.Message}");
            return (false, "");
        }
    }

    private static void TryDeleteDir(string dir)
    {
        try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { /* best effort */ }
    }

    private static string ResolveNpmCmd()
    {
        var fixedCmd = @"C:\Program Files\nodejs\npm.cmd";
        if (File.Exists(fixedCmd)) return fixedCmd;
        var path = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var part in path.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                var candidate = Path.Combine(part.Trim(), "npm.cmd");
                if (File.Exists(candidate)) return candidate;
            }
            catch { /* ignore malformed PATH entries */ }
        }
        return "npm.cmd";
    }

    private async Task<(int ExitCode, string Output)> RunNpmInstallAsync(string prefixDir, string versionSpec, string? proxyOverride = null)
    {
        var psi = new ProcessStartInfo
        {
            FileName = ResolveNpmCmd(),
            WorkingDirectory = _rootDir,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        psi.ArgumentList.Add("install");
        psi.ArgumentList.Add("--prefix");
        psi.ArgumentList.Add(prefixDir);
        psi.ArgumentList.Add($"@deepseek-ai/dsh@{versionSpec}");
        psi.ArgumentList.Add("--prefer-online");
        psi.ArgumentList.Add("--no-audit");
        psi.ArgumentList.Add("--no-fund");
        psi.Environment["NODE_OPTIONS"] = "";
        psi.Environment.Remove("NODE_PATH");
        var proxy = proxyOverride ?? _config.Proxy;
        if (!string.IsNullOrWhiteSpace(proxy))
        {
            psi.Environment["HTTP_PROXY"] = proxy.Trim();
            psi.Environment["HTTPS_PROXY"] = proxy.Trim();
        }

        var output = new StringBuilder();
        var proc = new Process { StartInfo = psi, EnableRaisingEvents = true };
        proc.OutputDataReceived += (_, e) =>
        {
            if (e.Data == null) return;
            lock (output) output.AppendLine(e.Data);
            _ = Dispatcher.BeginInvoke(new Action(() => AppendVersionLog(e.Data)));
        };
        proc.ErrorDataReceived += (_, e) =>
        {
            if (e.Data == null) return;
            lock (output) output.AppendLine(e.Data);
            _ = Dispatcher.BeginInvoke(new Action(() => AppendVersionLog("[err] " + e.Data)));
        };

        proc.Start();
        proc.BeginOutputReadLine();
        proc.BeginErrorReadLine();
        using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(10));
        try
        {
            await proc.WaitForExitAsync(cts.Token);
        }
        catch (OperationCanceledException)
        {
            try { proc.Kill(true); } catch { }
            AppendVersionLog("[超时] npm 安装超过 10 分钟，已终止。");
            return (-1, output.ToString());
        }
        return (proc.ExitCode, output.ToString());
    }
}
