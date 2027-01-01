using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Input;

namespace DSHLauncher;

public partial class MainWindow
{
    private Process? _termProc;
    private string _termCwd = "";
    private string _termCurrentCommand = "";
    private DateTime _termStartedAt;
    private readonly List<string> _termHistory = new();
    private int _termHistoryIndex = -1;
    private string? _termDraft;

    private void InitializeTerminal()
    {
        _termCwd = _workspaceDir;
        UpdateTerminalPrompt();
        UpdateTerminalUi();
        AppendTerminalLine("=== DSH-Clean 隔离终端 ===");
        AppendTerminalLine($"DSH_HOME = {_homeDir}");
        AppendTerminalLine($"dsh      = {Path.Combine(_appDir, "node_modules", ".bin", "dsh.cmd")}（已置于 PATH 最前）");
        AppendTerminalLine($"工作目录 = {_termCwd}");
        AppendTerminalLine("示例: dsh plugin --profile web list | dsh plugin --profile web add <包名> | dsh --version");
        AppendTerminalLine("提示: Enter 运行，↑/↓ 翻历史，cd <目录> 切换目录，clear 清屏");
        AppendTerminalLine("");
    }

    private string TerminalPrompt => _termCwd + ">";

    private void UpdateTerminalPrompt()
    {
        if (TerminalPromptText != null) TerminalPromptText.Text = TerminalPrompt;
    }

    private void UpdateTerminalUi()
    {
        var running = _termProc != null && !_termProc.HasExited;
        if (TerminalRunButton != null) TerminalRunButton.IsEnabled = !running;
        if (TerminalInput != null) TerminalInput.IsEnabled = !running;
        if (TerminalStopButton != null) TerminalStopButton.IsEnabled = running;
    }

    private void AppendTerminalText(string text)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(new Action(() => AppendTerminalText(text)));
            return;
        }
        TerminalOutput.AppendText(text);
        if (TerminalOutput.Text.Length > 200_000)
            TerminalOutput.Text = TerminalOutput.Text[^200_000..];
        TerminalOutput.ScrollToEnd();
    }

    private void AppendTerminalLine(string line)
    {
        AppendTerminalText(line + Environment.NewLine);
        WriteLogFile("term", line);
    }

    private void TerminalQuickFill_Click(object sender, RoutedEventArgs e)
    {
        if (_termProc != null && !_termProc.HasExited) return;
        var text = (sender as FrameworkElement)?.Tag?.ToString() ?? "";
        TerminalInput.Text = text;
        TerminalInput.Focus();
        TerminalInput.CaretIndex = TerminalInput.Text.Length;
    }

    private void TerminalQuickRun_Click(object sender, RoutedEventArgs e)
    {
        var text = (sender as FrameworkElement)?.Tag?.ToString();
        if (!string.IsNullOrWhiteSpace(text)) RunTerminalCommand(text);
    }

    private void RunTerminal_Click(object sender, RoutedEventArgs e) => SubmitTerminalInput();

    private void SubmitTerminalInput()
    {
        if (_termProc != null && !_termProc.HasExited) return;
        var cmd = TerminalInput.Text.Trim();
        if (cmd.Length == 0) return;
        TerminalInput.Clear();
        RunTerminalCommand(cmd);
    }

    private void TerminalInput_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            SubmitTerminalInput();
            return;
        }
        if (e.Key == Key.Up)
        {
            e.Handled = true;
            if (_termHistory.Count == 0) return;
            if (_termHistoryIndex == -1)
            {
                _termDraft = TerminalInput.Text;
                _termHistoryIndex = _termHistory.Count - 1;
            }
            else if (_termHistoryIndex > 0)
            {
                _termHistoryIndex--;
            }
            TerminalInput.Text = _termHistory[_termHistoryIndex];
            TerminalInput.CaretIndex = TerminalInput.Text.Length;
            return;
        }
        if (e.Key == Key.Down)
        {
            e.Handled = true;
            if (_termHistoryIndex == -1) return;
            if (_termHistoryIndex < _termHistory.Count - 1)
            {
                _termHistoryIndex++;
                TerminalInput.Text = _termHistory[_termHistoryIndex];
            }
            else
            {
                _termHistoryIndex = -1;
                TerminalInput.Text = _termDraft ?? "";
            }
            TerminalInput.CaretIndex = TerminalInput.Text.Length;
        }
    }

    private void RunTerminalCommand(string raw)
    {
        var cmd = raw.Trim();
        if (cmd.Length == 0) return;
        if (_termProc != null && !_termProc.HasExited)
        {
            AppendTerminalLine("[提示] 当前有命令正在运行，请等待完成或点击「停止」。");
            return;
        }

        _termHistory.Add(cmd);
        _termHistoryIndex = -1;
        _termDraft = null;
        AppendTerminalLine($"{TerminalPrompt} {cmd}");

        if (cmd.Equals("clear", StringComparison.OrdinalIgnoreCase) || cmd.Equals("cls", StringComparison.OrdinalIgnoreCase))
        {
            TerminalOutput.Clear();
            return;
        }
        if (cmd.Equals("pwd", StringComparison.OrdinalIgnoreCase))
        {
            AppendTerminalLine(_termCwd);
            return;
        }
        if (cmd.Equals("help", StringComparison.OrdinalIgnoreCase))
        {
            AppendTerminalLine("内置命令: cd [目录] | pwd | clear/cls | help");
            AppendTerminalLine("外部命令在隔离环境中执行: DSH_HOME=" + _homeDir);
            AppendTerminalLine("示例: dsh plugin --profile web add <包名>；dsh plugin --profile web list；dsh --version");
            return;
        }
        if (cmd.Equals("cd", StringComparison.OrdinalIgnoreCase) || cmd.StartsWith("cd ", StringComparison.OrdinalIgnoreCase) || cmd.StartsWith("cd\t", StringComparison.OrdinalIgnoreCase))
        {
            ChangeTerminalDirectory(cmd.Length <= 2 ? "" : cmd[2..].Trim());
            return;
        }
        StartTerminalProcess(cmd);
    }

    private void ChangeTerminalDirectory(string rawArg)
    {
        try
        {
            var arg = rawArg.Trim().Trim('"');
            if (arg.Length == 0)
            {
                _termCwd = _workspaceDir;
            }
            else
            {
                if (arg == "~" || arg.StartsWith("~\\") || arg.StartsWith("~/"))
                    arg = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + arg[1..];
                arg = Environment.ExpandEnvironmentVariables(arg);
                var target = Path.IsPathRooted(arg) ? arg : Path.Combine(_termCwd, arg);
                target = Path.GetFullPath(target);
                if (!Directory.Exists(target))
                {
                    AppendTerminalLine($"[错误] 目录不存在: {target}");
                    return;
                }
                _termCwd = target;
            }
            UpdateTerminalPrompt();
            AppendTerminalLine($"[目录] {_termCwd}");
        }
        catch (Exception ex)
        {
            AppendTerminalLine($"[错误] cd 失败: {ex.Message}");
        }
    }

    private void StartTerminalProcess(string cmd)
    {
        try
        {
            var comspec = Environment.GetEnvironmentVariable("COMSPEC") ?? "cmd.exe";
            var psi = new ProcessStartInfo
            {
                FileName = comspec,
                Arguments = "/d /s /c \"chcp 65001>nul & " + cmd + "\"",
                WorkingDirectory = _termCwd,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            };

            // 隔离环境：只指向 DSH-Clean 自己的数据目录与干净版 dsh
            psi.Environment["DSH_HOME"] = _homeDir;
            psi.Environment["NODE_OPTIONS"] = "";
            psi.Environment.Remove("NODE_PATH");
            psi.Environment["DSH_LAUNCHER"] = "1";
            var binDir = Path.Combine(_appDir, "node_modules", ".bin");
            var oldPath = psi.Environment["PATH"] ?? "";
            psi.Environment["PATH"] = binDir + ";" + oldPath;

            _termCurrentCommand = cmd;
            _termStartedAt = DateTime.Now;
            var proc = new Process { StartInfo = psi, EnableRaisingEvents = true };
            proc.OutputDataReceived += (_, e) =>
            {
                if (e.Data != null) Dispatcher.BeginInvoke(new Action(() => AppendTerminalLine(e.Data)));
            };
            proc.ErrorDataReceived += (_, e) =>
            {
                if (e.Data != null) Dispatcher.BeginInvoke(new Action(() => AppendTerminalLine("[err] " + e.Data)));
            };
            proc.Exited += (_, _) => OnTerminalProcessExited(proc);
            _termProc = proc;
            proc.Start();
            proc.BeginOutputReadLine();
            proc.BeginErrorReadLine();
            UpdateTerminalUi();
        }
        catch (Exception ex)
        {
            _termProc = null;
            AppendTerminalLine($"[错误] 启动命令失败: {ex.Message}");
            UpdateTerminalUi();
        }
    }

    private void OnTerminalProcessExited(Process proc)
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (!ReferenceEquals(proc, _termProc)) return;
            var code = SafeExitCode(proc);
            var cost = (DateTime.Now - _termStartedAt).TotalSeconds;
            AppendTerminalLine($"[命令结束] 退出码 {code} · 耗时 {cost:0.0}s");
            var lower = _termCurrentCommand.ToLowerInvariant();
            if (lower.Contains("plugin") && (lower.Contains(" add ") || lower.Contains(" remove ") || lower.Contains(" update ") || lower.Contains(" install ")))
                AppendTerminalLine("[提示] 插件/依赖已变更，请重启 DSH 使改动生效。");
            AppendTerminalLine("");
            _termProc = null;
            try { proc.Dispose(); } catch { }
            UpdateTerminalUi();
            UpdateTerminalPrompt();
        }));
    }

    private void StopTerminal_Click(object sender, RoutedEventArgs e)
    {
        var proc = _termProc;
        if (proc == null) return;
        try
        {
            if (!proc.HasExited)
            {
                AppendTerminalLine($"[停止] 正在结束命令进程树 PID {proc.Id} ...");
                proc.Kill(entireProcessTree: true);
            }
        }
        catch (Exception ex)
        {
            AppendTerminalLine($"[警告] 停止命令失败: {ex.Message}");
        }
    }

    private void CopyTerminal_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(TerminalOutput.Text ?? "");
        }
        catch (Exception ex)
        {
            AppendTerminalLine($"[警告] 复制失败: {ex.Message}");
        }
    }

    private void ClearTerminal_Click(object sender, RoutedEventArgs e) => TerminalOutput.Clear();

    private void StopTerminalOnClose()
    {
        try
        {
            if (_termProc != null && !_termProc.HasExited)
                _termProc.Kill(entireProcessTree: true);
        }
        catch { /* best effort */ }
    }
}
