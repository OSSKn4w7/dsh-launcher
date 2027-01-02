using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;

namespace DSHLauncher;

public partial class MainWindow
{
    private void StartDsh()
    {
        if (IsRunning) return;
        if (!File.Exists(_dshBin))
        {
            AppendLog($"[错误] 找不到 DSH 入口: {_dshBin}（请检查当前实例绑定的版本是否已安装）");
            UpdateUi();
            return;
        }
        if (!Directory.Exists(_homeDir)) Directory.CreateDirectory(_homeDir);
        if (!Directory.Exists(_workspaceDir)) Directory.CreateDirectory(_workspaceDir);
        MigrateLegacyDefaultWorkspace();

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = _nodeExe,
                Arguments = BuildArguments(),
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
            psi.Environment["DSH_LAUNCHER"] = "1";

            _webUrl = null;
            _autoOpened = false;
            _startedAt = DateTime.Now;

            var proc = new Process { StartInfo = psi, EnableRaisingEvents = true };
            proc.OutputDataReceived += (_, e) => { if (e.Data != null) OnProcessLine(e.Data, "out"); };
            proc.ErrorDataReceived += (_, e) => { if (e.Data != null) OnProcessLine(e.Data, "err"); };
            proc.Exited += OnProcessExited;

            proc.Start();
            _proc = proc;
            SaveRunState(proc.Id, null, 0);
            proc.BeginOutputReadLine();
            proc.BeginErrorReadLine();

            AppendLog($"[启动] PID {proc.Id} · profile={_config.Profile}");
            AppendLog($"[启动] DSH_HOME={_homeDir}");
            AppendLog($"[启动] 工作目录={_workspaceDir}");
            AppendLog($"[启动] 命令: \"{_nodeExe}\" {BuildArguments()}");
            WriteLogFile("launcher", $"started PID {proc.Id}: \"{_nodeExe}\" {BuildArguments()}");
            UpdateUi();
        }
        catch (Exception ex)
        {
            _proc = null;
            AppendLog($"[错误] 启动失败: {ex.Message}");
            WriteLogFile("launcher", $"start failed: {ex}");
            UpdateUi();
        }
    }

    private void StopDsh()
    {
        var adopted = _adoptedProc;
        if (adopted != null)
        {
            _adoptedProc = null;
            _adoptedPort = 0;
            _webUrl = null;
            ClearRunState();
            try
            {
                if (!adopted.HasExited)
                {
                    AppendLog($"[停止] 正在结束接管的 DSH 进程树 PID {adopted.Id} ...");
                    adopted.Kill(entireProcessTree: true);
                    adopted.WaitForExit(3000);
                    AppendLog("[停止] 接管的 DSH 已停止。");
                    WriteLogFile("launcher", $"stopped adopted PID {adopted.Id}");
                }
            }
            catch (Exception ex)
            {
                AppendLog($"[警告] 停止接管进程时出现问题: {ex.Message}");
            }
            finally
            {
                try { adopted.Dispose(); } catch { /* ignore */ }
            }
            UpdateUi();
            return;
        }

        var proc = _proc;
        if (proc == null) return;
        _proc = null;
        _webUrl = null;
        ClearRunState();
        try
        {
            if (!proc.HasExited)
            {
                AppendLog($"[停止] 正在结束 DSH 进程树 PID {proc.Id} ...");
                proc.Kill(entireProcessTree: true);
                proc.WaitForExit(3000);
                AppendLog("[停止] DSH 已停止。");
                WriteLogFile("launcher", $"stopped PID {proc.Id}");
            }
        }
        catch (Exception ex)
        {
            AppendLog($"[警告] 停止进程时出现问题: {ex.Message}");
            WriteLogFile("launcher", $"stop failed: {ex.Message}");
        }
        finally
        {
            try { proc.Dispose(); } catch { /* ignore */ }
        }
        UpdateUi();
    }

    private void OnProcessLine(string line, string channel)
    {
        var clean = line.TrimEnd('\r');
        WriteLogFile(channel, clean);

        string? foundUrl = null;
        var match = UrlRegex.Match(clean);
        if (match.Success)
        {
            var candidate = match.Value.TrimEnd('.', ',', ')', ']', ';');
            if (candidate.Contains("127.0.0.1") || candidate.Contains("localhost"))
                foundUrl = candidate;
        }

        Dispatcher.BeginInvoke(new Action(() =>
        {
            var prefix = channel == "err" ? "[err] " : "";
            AppendLog(prefix + clean);
            if (foundUrl != null && _webUrl != foundUrl)
            {
                _webUrl = foundUrl;
                if (_proc != null) SaveRunState(_proc.Id, foundUrl, ParsePortFromUrl(foundUrl));
                AppendLog($"[就绪] 网页界面: {foundUrl}");
                UpdateUi();
                if (_config.AutoOpen && !_autoOpened)
                {
                    _autoOpened = true;
                    OpenUrl(foundUrl);
                }
            }
        }));
    }

    private void OnProcessExited(object? sender, EventArgs e)
    {
        var proc = sender as Process;
        if (proc == null) return;
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (!ReferenceEquals(proc, _proc)) return; // stale event after manual stop
            HandleOwnProcessExit(proc);
        }));
    }

    private void RestartDsh()
    {
        if (_busy) return;
        _busy = true;
        try
        {
            if (_proc != null)
            {
                StopDsh();
                Thread.Sleep(500);
            }
            StartDsh();
        }
        finally
        {
            _busy = false;
            UpdateUi();
        }
    }

    private void StartStop_Click(object sender, RoutedEventArgs e)
    {
        if (IsRunning) StopDsh();
        else StartDsh();
    }

    private void Restart_Click(object sender, RoutedEventArgs e)
    {
        if (!IsRunning)
        {
            StartDsh();
            return;
        }
        RestartDsh();
    }

    private void OpenWeb_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrEmpty(_webUrl))
        {
            OpenUrl(_webUrl);
            return;
        }
        if (_adoptedProc != null && !_adoptedProc.HasExited)
        {
            AppendLog("[提示] 当前 DSH 由插件重启接管，新 token 链接只由插件在浏览器中打开；如果浏览器标签已关闭，请点「重启」由启动器重新拉起并打开新界面。");
        }
        else if (IsRunning)
        {
            AppendLog("[提示] DSH 正在启动，网页地址尚未输出，请稍候。");
        }
        else
        {
            AppendLog("[提示] 尚未启动 DSH，没有可打开的网页界面。");
        }
    }

    private void OpenUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            AppendLog($"[打开] {url}");
        }
        catch (Exception ex)
        {
            AppendLog($"[警告] 无法打开浏览器: {ex.Message}");
        }
    }
}
