using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;

namespace DSHLauncher;

public partial class MainWindow
{
    private Process? _adoptedProc;
    private int _adoptedPort;
    private DateTime _adoptedStartedAt;
    private bool _scanningExternal;

    private sealed record ExternalDshInfo(int Pid, DateTime StartedAt, int Port);

    private sealed class RunState
    {
        public int Pid { get; set; }
        public string Url { get; set; } = "";
        public int Port { get; set; }
        public string InstanceId { get; set; } = "";
        public string SavedAt { get; set; } = "";
    }

    private string RunStatePath()
    {
        var id = string.IsNullOrWhiteSpace(_activeInstance.Id) ? "default" : _activeInstance.Id;
        foreach (var ch in Path.GetInvalidFileNameChars()) id = id.Replace(ch, '_');
        return Path.Combine(_launcherDir, $"running-{id}.json");
    }

    private void SaveRunState(int pid, string? url, int port)
    {
        if (pid <= 0) return;
        try
        {
            var st = new RunState
            {
                Pid = pid,
                Url = url ?? "",
                Port = port,
                InstanceId = _activeInstance.Id ?? "",
                SavedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
            };
            File.WriteAllText(RunStatePath(), JsonSerializer.Serialize(st, new JsonSerializerOptions { WriteIndented = true }), Encoding.UTF8);
        }
        catch { /* state file is best-effort */ }
    }

    private void ClearRunState()
    {
        try
        {
            var path = RunStatePath();
            if (File.Exists(path)) File.Delete(path);
        }
        catch { /* ignore */ }
    }

    private static int ParsePortFromUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return 0;
        var m = Regex.Match(url, @":(\d{1,5})/");
        return m.Success && int.TryParse(m.Groups[1].Value, out var p) && p is > 0 and <= 65535 ? p : 0;
    }

    /// <summary>从本根目录最近的启动器日志中，按端口找回 DSH 启动时输出的带 token 网页地址。</summary>
    private string? TryFindUrlForPort(int port)
    {
        if (port <= 0) return null;
        try
        {
            var files = Directory.GetFiles(_logsDir, "launcher_*.log")
                .OrderByDescending(f => File.GetLastWriteTimeUtc(f))
                .Take(12)
                .ToList();
            var rx = new Regex(@"dsh web:\s*(https?://(?:127\.0\.0\.1|localhost):" + port + @"/[^\s]+)");
            foreach (var f in files)
            {
                string[] lines;
                try { lines = File.ReadAllLines(f, Encoding.UTF8); }
                catch { continue; }
                for (var i = lines.Length - 1; i >= 0; i--)
                {
                    var m = rx.Match(lines[i]);
                    if (m.Success) return m.Groups[1].Value.Trim();
                }
            }
        }
        catch { /* best effort */ }
        return null;
    }

    private static string? GetProcessCommandLine(int pid)
    {
        try
        {
            var script = "$ErrorActionPreference='SilentlyContinue'; (Get-CimInstance Win32_Process -Filter 'ProcessId=" + pid + "' | Select-Object -First 1).CommandLine";
            var encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
            var ps = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe");
            if (!File.Exists(ps)) ps = "powershell.exe";
            var psi = new ProcessStartInfo
            {
                FileName = ps,
                Arguments = "-NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + encoded,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            };
            using var p = Process.Start(psi);
            if (p == null) return null;
            var stdout = p.StandardOutput.ReadToEnd();
            p.WaitForExit(6000);
            var s = stdout.Trim();
            return s.Length == 0 ? null : s;
        }
        catch { return null; }
    }

    /// <summary>启动器启动时恢复上次运行、当前仍存活的同根目录 DSH 进程。</summary>
    private void OnStartupAdopt()
    {
        if (TryAdoptFromRunState()) return;
        TryAdoptExternalAsync(1, 300);
    }

    private bool TryAdoptFromRunState()
    {
        try
        {
            var path = RunStatePath();
            if (!File.Exists(path)) return false;
            var st = JsonSerializer.Deserialize<RunState>(File.ReadAllText(path, Encoding.UTF8));
            if (st == null || st.Pid <= 0) { ClearRunState(); return false; }

            Process p;
            try { p = Process.GetProcessById(st.Pid); }
            catch { ClearRunState(); return false; }
            if (p.HasExited) { ClearRunState(); return false; }

            var cmd = GetProcessCommandLine(st.Pid);
            var isOurs = cmd != null &&
                         cmd.Contains(_rootDir, StringComparison.OrdinalIgnoreCase) &&
                         (cmd.Contains("@deepseek-ai\\dsh\\lib\\bin.js", StringComparison.OrdinalIgnoreCase) ||
                          cmd.Contains("@deepseek-ai/dsh/lib/bin.js", StringComparison.OrdinalIgnoreCase)) &&
                         cmd.Contains("--profile", StringComparison.OrdinalIgnoreCase);
            if (!isOurs)
            {
                ClearRunState();
                return false;
            }

            _adoptedProc = p;
            _adoptedStartedAt = DateTime.Now;
            _adoptedPort = st.Port > 0 ? st.Port : ParsePortFromUrl(st.Url);
            _webUrl = string.IsNullOrWhiteSpace(st.Url) ? TryFindUrlForPort(_adoptedPort) : st.Url;
            if (string.IsNullOrWhiteSpace(st.Url) && !string.IsNullOrWhiteSpace(_webUrl))
                SaveRunState(p.Id, _webUrl, _adoptedPort);

            var portText = _adoptedPort > 0 ? $"，端口 {_adoptedPort}" : "";
            var urlText = _webUrl != null ? "，已恢复网页地址" : "";
            AppendLog($"[接管] 检测到上次启动的 DSH 仍在运行：PID {p.Id}{portText}{urlText}，已恢复接管。点击「停止」可结束它，点击「打开网页界面」可重新打开。");
            WriteLogFile("launcher", $"restored running DSH PID {p.Id} port {_adoptedPort}");
            UpdateUi();
            return true;
        }
        catch
        {
            return false;
        }
    }

    private void HandleOwnProcessExit(Process proc)
    {
        if (!ReferenceEquals(proc, _proc)) return;
        _proc = null;
        _webUrl = null;
        ClearRunState();
        var code = SafeExitCode(proc);
        AppendLog($"[退出] DSH 进程已结束，退出码 {code}；正在检测是否由插件重启接管了新进程 ...");
        WriteLogFile("launcher", $"process exited code {code}; scanning for adopted process");
        try { proc.Dispose(); } catch { /* ignore */ }
        UpdateUi();
        TryAdoptExternalAsync(4, 500, true);
    }

    private void TryAdoptExternalAsync(int attempts, int delayMs, bool notifyNone = false)
    {
        if (_scanningExternal) return;
        if (_proc != null || _adoptedProc != null) return;
        _scanningExternal = true;
        _ = Task.Run(async () =>
        {
            try
            {
                for (var i = 0; i < attempts; i++)
                {
                    await Task.Delay(delayMs + i * 150);
                    List<ExternalDshInfo> found;
                    try { found = ScanExternalDsh(); }
                    catch { found = new List<ExternalDshInfo>(); }

                    if (found.Count > 0)
                    {
                        var info = found[0];
                        _ = Dispatcher.BeginInvoke(new Action(() => AdoptExternal(info)));
                        return;
                    }
                }
                if (notifyNone)
                {
                    _ = Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (_proc == null && _adoptedProc == null)
                        {
                            AppendLog("[退出] 未检测到可接管的 DSH 进程，实例已停止。");
                            UpdateUi();
                        }
                    }));
                }
            }
            finally
            {
                _scanningExternal = false;
            }
        });
    }

    private List<ExternalDshInfo> ScanExternalDsh()
    {
        var result = new List<ExternalDshInfo>();
        var rootPs = _rootDir.Replace("'", "''");
        var script = @"
$ErrorActionPreference = 'SilentlyContinue'
$rootRx = [regex]::Escape('__ROOT__')
$list = Get-CimInstance Win32_Process -Filter ""Name='node.exe'"" | Where-Object {
  $_.CommandLine -match '@deepseek-ai\\dsh\\lib\\bin\.js' -and
  $_.CommandLine -match '--profile\s+web(\s|$)' -and
  $_.CommandLine -notmatch '\splugin\s' -and
  $_.CommandLine -match $rootRx
}
$out = foreach ($p in $list) {
  $ports = @(Get-NetTCPConnection -OwningProcess $p.ProcessId -State Listen | Select-Object -ExpandProperty LocalPort)
  [pscustomobject]@{
    Pid = [int]$p.ProcessId
    Start = $p.CreationDate.ToUniversalTime().ToString('o')
    Ports = $ports
  }
}
if ($out) { ConvertTo-Json -InputObject @($out) -Compress -Depth 4 } else { '[]' }
";
        script = script.Replace("__ROOT__", rootPs);
        var encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
        var ps = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe");
        if (!File.Exists(ps)) ps = "powershell.exe";

        var psi = new ProcessStartInfo
        {
            FileName = ps,
            Arguments = "-NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + encoded,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        using var p = Process.Start(psi);
        if (p == null) return result;
        var stdout = p.StandardOutput.ReadToEnd();
        p.WaitForExit(6000);
        var trimmed = stdout.Trim();
        if (trimmed.Length == 0) return result;

        using var doc = JsonDocument.Parse(trimmed);
        if (doc.RootElement.ValueKind == JsonValueKind.Array)
        {
            foreach (var el in doc.RootElement.EnumerateArray()) AddParsed(result, el);
        }
        else if (doc.RootElement.ValueKind == JsonValueKind.Object)
        {
            AddParsed(result, doc.RootElement);
        }
        return result;
    }

    private static void AddParsed(List<ExternalDshInfo> result, JsonElement el)
    {
        if (!el.TryGetProperty("Pid", out var pidEl)) return;
        var pid = pidEl.GetInt32();
        if (pid <= 0 || pid == Environment.ProcessId) return;
        var started = DateTime.Now;
        if (el.TryGetProperty("Start", out var startEl) && startEl.ValueKind == JsonValueKind.String)
        {
            if (DateTimeOffset.TryParse(startEl.GetString(), out var dto))
                started = dto.LocalDateTime;
        }
        var port = 0;
        if (el.TryGetProperty("Ports", out var portsEl))
        {
            if (portsEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var pe in portsEl.EnumerateArray())
                {
                    if (pe.ValueKind == JsonValueKind.Number && pe.GetInt32() is > 0 and <= 65535)
                    {
                        port = pe.GetInt32();
                        break;
                    }
                }
            }
            else if (portsEl.ValueKind == JsonValueKind.Number)
            {
                port = portsEl.GetInt32();
            }
        }
        result.Add(new ExternalDshInfo(pid, started, port));
    }

    private void AdoptExternal(ExternalDshInfo info)
    {
        if (_proc != null || _adoptedProc != null) return;
        try
        {
            var p = Process.GetProcessById(info.Pid);
            if (p.HasExited) return;
            _adoptedProc = p;
            _adoptedStartedAt = info.StartedAt;
            _adoptedPort = info.Port;
            _webUrl = TryFindUrlForPort(info.Port);
            SaveRunState(p.Id, _webUrl, info.Port);
            var portText = info.Port > 0 ? $"，监听端口 {info.Port}" : "，端口未知";
            var urlText = _webUrl != null ? "，已从日志恢复网页地址" : "";
            AppendLog($"[接管] 检测到本目录已运行的 DSH 进程 PID {p.Id}{portText}{urlText}；启动器停止/重启仍可作用于它。");
            WriteLogFile("launcher", $"adopted external DSH PID {p.Id} port {info.Port}");
            UpdateUi();
        }
        catch
        {
            // process vanished between scan and adopt
        }
    }
}
