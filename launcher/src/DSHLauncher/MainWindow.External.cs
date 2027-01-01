using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;

namespace DSHLauncher;

public partial class MainWindow
{
    private Process? _adoptedProc;
    private int _adoptedPort;
    private DateTime _adoptedStartedAt;
    private bool _scanningExternal;

    private sealed record ExternalDshInfo(int Pid, DateTime StartedAt, int Port);

    private void HandleOwnProcessExit(Process proc)
    {
        if (!ReferenceEquals(proc, _proc)) return;
        _proc = null;
        _webUrl = null;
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
        var script = @"
$ErrorActionPreference = 'SilentlyContinue'
$list = Get-CimInstance Win32_Process -Filter ""Name='node.exe'"" | Where-Object {
  $_.CommandLine -match '@deepseek-ai\\dsh\\lib\\bin\.js' -and
  $_.CommandLine -match '--profile\s+web(\s|$)' -and
  $_.CommandLine -notmatch '\splugin\s'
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
            _webUrl = null;
            var portText = info.Port > 0 ? $"，监听端口 {info.Port}" : "，端口未知";
            AppendLog($"[接管] 检测到 Clean DSH 进程 PID {p.Id}{portText}；这通常是插件重启后的新进程，新的 token 页面已由插件在浏览器打开，启动器停止/重启仍可作用于它。");
            WriteLogFile("launcher", $"adopted external DSH PID {p.Id} port {info.Port}");
            UpdateUi();
        }
        catch
        {
            // process vanished between scan and adopt
        }
    }
}
