using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Windows;

namespace DSHLauncher;

public partial class MainWindow
{
    private Process? _pluginProc;
    private bool _pluginBusy;

    private static readonly HttpClient PluginHttp = CreateHttpClient();

    private static HttpClient CreateHttpClient()
    {
        var c = new HttpClient(CreateIpv4FirstHandler())
        {
            Timeout = Timeout.InfiniteTimeSpan,
        };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("DSH-Launcher/2.5.1");
        return c;
    }

    /// <summary>
    /// 优先 IPv4 的 HTTP 处理器：部分网络下 .NET 会先尝试不可达的 IPv6 地址并耗尽连接超时，
    /// 这里显式按 IPv4 → IPv6 顺序逐地址连接（每个地址最多 4 秒）。
    /// </summary>
    private static SocketsHttpHandler CreateIpv4FirstHandler()
    {
        return new SocketsHttpHandler
        {
            AutomaticDecompression = DecompressionMethods.All,
            AllowAutoRedirect = true,
            ConnectTimeout = TimeSpan.FromSeconds(8),
            ConnectCallback = async (context, cancellationToken) =>
            {
                var host = context.DnsEndPoint.Host;
                var port = context.DnsEndPoint.Port;
                var addresses = await Dns.GetHostAddressesAsync(host, cancellationToken);
                var ordered = addresses
                    .OrderBy(a => a.AddressFamily == AddressFamily.InterNetwork ? 0 : 1)
                    .ToList();
                Exception? lastError = null;
                foreach (var address in ordered)
                {
                    var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                    using var attemptCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                    attemptCts.CancelAfter(TimeSpan.FromSeconds(4));
                    try
                    {
                        await socket.ConnectAsync(new IPEndPoint(address, port), attemptCts.Token);
                        return new NetworkStream(socket, ownsSocket: true);
                    }
                    catch (Exception ex)
                    {
                        lastError = ex;
                        socket.Dispose();
                    }
                }
                throw lastError ?? new IOException($"无法连接到 {host}:{port}");
            },
        };
    }

    private void AppendPluginLog(string text)
    {
        if (!Dispatcher.CheckAccess())
        {
            _ = Dispatcher.BeginInvoke(new Action(() => AppendPluginLog(text)));
            return;
        }
        foreach (var raw in text.Replace("\r", "").Split('\n'))
        {
            var line = $"[{DateTime.Now:HH:mm:ss}] {raw}";
            PluginOpLog.AppendText(line + Environment.NewLine);
            WriteLogFile("plugin", raw);
        }
        if (PluginOpLog.Text.Length > 60_000)
            PluginOpLog.Text = PluginOpLog.Text[^60_000..];
        PluginOpLog.ScrollToEnd();
    }

    private void SetPluginBusy(bool busy, string status)
    {
        _pluginBusy = busy;
        if (PluginInstallButton != null) PluginInstallButton.IsEnabled = !busy;
        if (PluginSpecBox != null) PluginSpecBox.IsEnabled = !busy;
        if (PluginOpStatusText != null) PluginOpStatusText.Text = status;
    }

    private void StopPluginOperationOnClose()
    {
        try
        {
            if (_pluginProc != null && !_pluginProc.HasExited)
                _pluginProc.Kill(entireProcessTree: true);
        }
        catch { /* best effort */ }
    }

    private sealed record PluginRunResult(int ExitCode, string Output, bool TimedOut, double Seconds);

    private async Task<PluginRunResult> RunDshPluginRawAsync(List<string> pluginArgs, int timeoutSeconds = 600)
    {
        var psi = new ProcessStartInfo
        {
            FileName = _nodeExe,
            WorkingDirectory = _workspaceDir,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        psi.ArgumentList.Add(_dshBin);
        psi.ArgumentList.Add("plugin");
        psi.ArgumentList.Add("--profile");
        psi.ArgumentList.Add(string.IsNullOrWhiteSpace(_config.Profile) ? "web" : _config.Profile);
        foreach (var a in pluginArgs) psi.ArgumentList.Add(a);

        psi.Environment["DSH_HOME"] = _homeDir;
        psi.Environment["NODE_OPTIONS"] = "";
        psi.Environment.Remove("NODE_PATH");
        psi.Environment["CI"] = "true";
        psi.Environment["DSH_LAUNCHER"] = "1";
        var binDir = Path.Combine(_appDir, "node_modules", ".bin");
        var oldPath = psi.Environment["PATH"] ?? "";
        psi.Environment["PATH"] = binDir + ";" + oldPath;

        var output = new StringBuilder();
        var started = DateTime.Now;
        var proc = new Process { StartInfo = psi, EnableRaisingEvents = true };
        proc.OutputDataReceived += (_, e) =>
        {
            if (e.Data == null) return;
            lock (output) output.AppendLine(e.Data);
            _ = Dispatcher.BeginInvoke(new Action(() => AppendPluginLog(e.Data)));
        };
        proc.ErrorDataReceived += (_, e) =>
        {
            if (e.Data == null) return;
            lock (output) output.AppendLine(e.Data);
            _ = Dispatcher.BeginInvoke(new Action(() => AppendPluginLog("[err] " + e.Data)));
        };

        var exited = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        proc.Exited += (_, _) =>
        {
            try { exited.TrySetResult(proc.ExitCode); } catch { exited.TrySetResult(-1); }
        };

        try
        {
            proc.Start();
            _pluginProc = proc;
            proc.BeginOutputReadLine();
            proc.BeginErrorReadLine();
        }
        catch (Exception ex)
        {
            proc.Dispose();
            _pluginProc = null;
            return new PluginRunResult(-1, "启动命令失败: " + ex.Message, false, 0);
        }

        var finished = await Task.WhenAny(exited.Task, Task.Delay(TimeSpan.FromSeconds(timeoutSeconds)));
        var timedOut = finished != exited.Task;
        if (timedOut)
        {
            try { proc.Kill(entireProcessTree: true); } catch { }
            exited.TrySetResult(-999);
        }
        var code = await exited.Task;
        try { proc.WaitForExit(3000); } catch { }
        try { proc.CancelErrorRead(); proc.CancelOutputRead(); } catch { }
        _pluginProc = null;
        try { proc.Dispose(); } catch { }
        var secs = (DateTime.Now - started).TotalSeconds;
        string text;
        lock (output) text = output.ToString();
        return new PluginRunResult(code, text, timedOut, secs);
    }

    private async Task<bool> ExecutePluginOperationAsync(string verb, string rawSpec, string displayName)
    {
        if (_pluginBusy || _contractAutoInstalling)
        {
            AppendPluginLog("[提示] 当前已有插件操作正在运行，请等待完成。");
            return false;
        }

        var spec = (rawSpec ?? "").Trim().Trim('"');
        if (spec.Length == 0 || spec.Any(char.IsControl))
        {
            AppendPluginLog("[错误] 插件规格为空或包含非法字符。");
            return false;
        }

        SetPluginBusy(true, verb == "remove" ? "正在卸载..." : "正在安装/更新...");
        var success = false;
        try
        {
            if (verb == "add" && (spec.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || spec.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
            {
                AppendPluginLog($"[下载] {spec}");
                var local = await DownloadPluginPackageAsync(spec);
                if (local == null)
                {
                    AppendPluginLog("[错误] 下载插件包失败（请检查网络或在「设置」页填写可用的 HTTP 代理）。");
                    return false;
                }
                spec = "file:" + local.Replace('\\', '/');
                AppendPluginLog($"[下载] 已保存到 {local}");
            }

            AppendPluginLog($"[操作] {displayName} → {verb} {spec}");
            var args = new List<string> { verb, spec };
            if (verb == "remove") args = new List<string> { "remove", spec };
            var res = await RunDshPluginRawAsync(args);

            if (res.ExitCode != 0 && verb == "add" && LooksLikeReleaseAgeBlock(res.Output))
            {
                AppendPluginLog("[重试] 遇到 pnpm 新发布冷却限制，使用 --config.minimum-release-age=0 重试一次 ...");
                res = await RunDshPluginRawAsync(new List<string> { "add", "--config.minimum-release-age=0", spec });
            }
            if (res.ExitCode != 0 && LooksLikeLockfileMajorMismatch(res.Output))
            {
                AppendPluginLog("[重试] 检测到 pnpm 版本/锁文件不一致，先执行修复 install 再重试一次 ...");
                await RunDshPluginRawAsync(new List<string> { "install" });
                res = await RunDshPluginRawAsync(args);
            }

            if (res.TimedOut)
            {
                AppendPluginLog($"[失败] 操作超时（{res.Seconds:0.0}s），已终止进程树。");
            }
            else if (res.ExitCode == 0)
            {
                AppendPluginLog($"[完成] 操作成功，耗时 {res.Seconds:0.0}s。");
                var verified = true;
                if (verb == "add" && TryGetExplicitNpmTarget(spec, out var pkgName, out var targetVersion))
                {
                    var actual = ReadInstalledVersion(pkgName);
                    if (actual != null && CompareSemver(actual, targetVersion) < 0)
                    {
                        AppendPluginLog($"[校验] pnpm 返回成功，但 {pkgName} 当前版本为 {actual}（目标 {targetVersion}），使用 --force 重新应用 ...");
                        var forced = await RunDshPluginRawAsync(new List<string> { "add", "--force", spec });
                        actual = ReadInstalledVersion(pkgName);
                        if (forced.ExitCode == 0 && actual != null && CompareSemver(actual, targetVersion) >= 0)
                        {
                            AppendPluginLog($"[校验] --force 重新应用成功，当前版本 {actual}。");
                        }
                        else
                        {
                            verified = false;
                            AppendPluginLog($"[失败] 目标版本 {targetVersion} 未生效，当前磁盘版本为 {actual ?? "未知"}。");
                        }
                    }
                }
                if (verified)
                {
                    success = true;
                    AppendPluginLog($"[提示] 插件变更已写入 {ActiveProfileDir}，请重启 DSH 使其生效。");
                    await ReportInstalledVersionAsync(verb, spec, displayName);
                }
            }
            else
            {
                AppendPluginLog($"[失败] 退出码 {res.ExitCode}，耗时 {res.Seconds:0.0}s。");
            }
        }
        catch (Exception ex)
        {
            AppendPluginLog("[错误] " + ex.Message);
        }
        finally
        {
            SetPluginBusy(false, success ? "完成 · 需重启 DSH" : "空闲 / 上次操作失败");
        }

        if (success)
        {
            RefreshInstalledPlugins();
            await CheckPluginsUpdatesAsync();
        }
        else
        {
            RefreshInstalledPlugins();
        }
        return success;
    }

    private static bool LooksLikeReleaseAgeBlock(string output)
    {
        return output.Contains("MINIMUM_RELEASE_AGE", StringComparison.OrdinalIgnoreCase)
            || output.Contains("minimumReleaseAge", StringComparison.OrdinalIgnoreCase)
            || output.Contains("RELEASE_TOO_FRESH", StringComparison.OrdinalIgnoreCase);
    }

    private static bool LooksLikeLockfileMajorMismatch(string output)
    {
        return output.Contains("different pnpm major", StringComparison.OrdinalIgnoreCase)
            || output.Contains("ERR_PNPM_LOCKFILE", StringComparison.OrdinalIgnoreCase);
    }

    private async Task ReportInstalledVersionAsync(string verb, string spec, string displayName)
    {
        try
        {
            if (verb == "remove")
            {
                AppendPluginLog($"[校验] 已卸载 {displayName}。");
                return;
            }
            var name = ExtractPackageName(spec);
            if (name == null)
            {
                AppendPluginLog("[校验] 已写入本地安装包依赖，稍后刷新列表确认版本。");
                return;
            }
            var pkgJson = Path.Combine(_homeDir, "profiles", string.IsNullOrWhiteSpace(_config.Profile) ? "web" : _config.Profile, "node_modules", name, "package.json");
            if (File.Exists(pkgJson))
            {
                using var doc = JsonDocument.Parse(await File.ReadAllTextAsync(pkgJson));
                var ver = doc.RootElement.TryGetProperty("version", out var v) ? v.GetString() : null;
                AppendPluginLog($"[校验] 当前已安装: {name}@{ver ?? "未知"}");
            }
            else
            {
                AppendPluginLog($"[警告] 未在 node_modules 中找到 {name}，请检查输出。");
            }
        }
        catch (Exception ex)
        {
            AppendPluginLog("[校验] 读取安装版本失败: " + ex.Message);
        }
    }

    private string? ReadInstalledVersion(string packageName)
    {
        try
        {
            var pkgJson = Path.Combine(ActiveProfileDir, "node_modules", packageName.Replace('/', Path.DirectorySeparatorChar), "package.json");
            if (!File.Exists(pkgJson)) return null;
            using var doc = JsonDocument.Parse(File.ReadAllText(pkgJson));
            return doc.RootElement.TryGetProperty("version", out var v) ? v.GetString() : null;
        }
        catch { return null; }
    }

    private static bool TryGetExplicitNpmTarget(string spec, out string name, out string version)
    {
        name = "";
        version = "";
        if (spec.Contains("://", StringComparison.Ordinal) || spec.StartsWith("file:", StringComparison.OrdinalIgnoreCase) ||
            spec.StartsWith("git+", StringComparison.OrdinalIgnoreCase) || spec.StartsWith("github:", StringComparison.OrdinalIgnoreCase) ||
            spec.StartsWith("link:", StringComparison.OrdinalIgnoreCase) || spec.StartsWith("workspace:", StringComparison.OrdinalIgnoreCase))
            return false;
        int at;
        if (spec.StartsWith("@"))
        {
            var slash = spec.IndexOf('/');
            if (slash < 0) return false;
            at = spec.IndexOf('@', slash + 1);
        }
        else
        {
            at = spec.IndexOf('@');
        }
        if (at <= 0) return false;
        name = spec[..at];
        version = spec[(at + 1)..].Trim();
        if (version.Length == 0) return false;
        // Only exact semver-like targets (no ranges/tags) can be verified against disk.
        return System.Text.RegularExpressions.Regex.IsMatch(version, @"^v?\d+\.\d+\.\d+([\-+][0-9A-Za-z.\-+]+)?$");
    }

    private static string? ExtractPackageName(string spec)
    {
        if (spec.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                var path = spec[5..];
                return Path.GetFileNameWithoutExtension(path);
            }
            catch { return null; }
        }
        if (spec.StartsWith("http", StringComparison.OrdinalIgnoreCase) || spec.Contains(':') && !spec.StartsWith("@"))
            return null;
        if (spec.StartsWith("@"))
        {
            var slash = spec.IndexOf('/');
            if (slash < 0) return null;
            var at = spec.IndexOf('@', slash);
            return at > 0 ? spec[..at] : spec;
        }
        var idx = spec.IndexOf('@');
        return idx > 0 ? spec[..idx] : spec;
    }

    private async Task<string?> DownloadPluginPackageAsync(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || (uri.Scheme != "http" && uri.Scheme != "https"))
            return null;

        var fileName = Path.GetFileName(uri.AbsolutePath);
        if (string.IsNullOrWhiteSpace(fileName) || !fileName.Contains('.'))
            fileName = "plugin-package.tgz";
        foreach (var ch in Path.GetInvalidFileNameChars())
            fileName = fileName.Replace(ch, '_');
        var dir = Path.Combine(_workspaceDir, "files", "plugins");
        Directory.CreateDirectory(dir);
        var dest = Path.Combine(dir, fileName);
        var tmp = dest + ".download";

        var proxies = new List<string?>();
        if (!string.IsNullOrWhiteSpace(_config.Proxy)) proxies.Add(_config.Proxy.Trim());
        proxies.Add(null); // direct

        foreach (var proxy in proxies)
        {
            try
            {
                using var handler = CreateIpv4FirstHandler();
                if (proxy != null) handler.Proxy = new WebProxy(proxy);
                else handler.UseProxy = false;
                using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(proxy == null ? 30 : 180) };
                client.DefaultRequestHeaders.UserAgent.ParseAdd("DSH-Launcher/1.3.0");
                using var resp = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
                resp.EnsureSuccessStatusCode();
                await using (var fs = File.Create(tmp))
                    await resp.Content.CopyToAsync(fs);
                if (File.Exists(dest)) File.Delete(dest);
                File.Move(tmp, dest);
                AppendPluginLog($"[下载] 成功（{(proxy == null ? "直连" : "代理 " + proxy)}，{new FileInfo(dest).Length / 1024} KB）");
                return dest;
            }
            catch (Exception ex)
            {
                AppendPluginLog($"[下载] {(proxy == null ? "直连" : "代理 " + proxy)} 失败: {ex.Message}");
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            }
        }
        return null;
    }

    private async Task<string?> FetchNpmLatestVersionAsync(string packageName)
    {
        var encoded = packageName.Replace("/", "%2F");
        var urls = new[]
        {
            $"https://registry.npmjs.org/{encoded}/latest",
            $"https://registry.npmmirror.com/{encoded}/latest",
        };
        foreach (var url in urls)
        {
            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                using var resp = await PluginHttp.GetAsync(url, cts.Token);
                if (!resp.IsSuccessStatusCode) continue;
                await using var stream = await resp.Content.ReadAsStreamAsync(cts.Token);
                using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cts.Token);
                if (doc.RootElement.TryGetProperty("version", out var v) && v.GetString() is { Length: > 0 } ver)
                    return ver;
            }
            catch { /* try next registry */ }
        }
        return null;
    }
}
