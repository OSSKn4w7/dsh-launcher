using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace DSHLauncher;

public partial class MainWindow : Window
{
    private sealed class LauncherConfig
    {
        public string Profile { get; set; } = "web";
        public string Port { get; set; } = "0";
        public string ExtraArgs { get; set; } = "";
        public string Proxy { get; set; } = "";
        public bool AutoOpen { get; set; } = true;
        public bool StopOnClose { get; set; } = true;
        public bool ShortcutPromptShown { get; set; } = false;

        // ---- 主题状态源（PCL2 风格配色，跟随当前主题）----
        public int UiLauncherTheme { get; set; } = 0;
        public bool UiBackgroundColorful { get; set; } = true;
        public int UiLauncherHue { get; set; } = 210;
        public int UiLauncherSat { get; set; } = 85;
        public int UiLauncherLight { get; set; } = 20;
        public int UiLauncherDelta { get; set; } = 90;
    }

    private readonly string _rootDir;
    private string _appDir;
    private string _homeDir;
    private string _workspaceDir;
    private readonly string _launcherDir;
    private readonly string _logsDir;
    private readonly string _configPath;
    private readonly string _registryPath;
    private readonly string _instancesDir;
    private readonly string _versionsDir;
    private string _dshBin;
    private readonly string _nodeExe;
    private readonly string _logFile;

    private readonly LauncherConfig _config = new();
    private readonly InstanceRegistry _registry = new();
    private InstanceEntry _activeInstance = new();
    private readonly object _fileLock = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };

    private Process? _proc;
    private DateTime _startedAt;
    private string? _webUrl;
    private bool _autoOpened;
    private bool _busy;
    private bool _loading;
    private bool _initializedOk = true;
    private bool _bootstrapping;
    private string _dshVersion = "0.4.0-rc.2";

    private static readonly Regex UrlRegex = new(@"https?://[^\s""'<>]+", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    // PCL 主题：这些画刷不再写死，跟随 ThemeManager（属性每次取当前主题色）
    private static Brush AccentBrush => new SolidColorBrush(ThemeManager.C3);
    private static Brush DangerBrush => new SolidColorBrush(Color.FromRgb(0xE0, 0x55, 0x55));
    private static Brush SuccessBrush => new SolidColorBrush(Color.FromRgb(0x1F, 0xB2, 0x6F));
    private static Brush MutedBrush => new SolidColorBrush(ThemeManager.Gray2.ToWpf());
    private static Brush RunningBg => new SolidColorBrush(Color.FromRgb(0xE8, 0xF7, 0xEF));
    private static Brush StoppedBg => new SolidColorBrush(Color.FromRgb(0xEE, 0xF2, 0xF8));

    public MainWindow()
    {
        InitializeComponent();

        _rootDir = ResolveRootDir();
        _appDir = Path.Combine(_rootDir, "app");
        _launcherDir = Path.Combine(_rootDir, "launcher");
        _logsDir = Path.Combine(_launcherDir, "logs");
        _configPath = Path.Combine(_launcherDir, "config.json");
        _registryPath = Path.Combine(_launcherDir, "instances.json");
        _instancesDir = Path.Combine(_rootDir, "instances");
        _versionsDir = Path.Combine(_rootDir, "versions");
        _homeDir = Path.Combine(_rootDir, "home");
        _workspaceDir = Path.Combine(_rootDir, "workspace");
        _dshBin = Path.Combine(_appDir, "node_modules", "@deepseek-ai", "dsh", "lib", "bin.js");
        _nodeExe = ResolveNode();

        // 单 EXE 模式：始终以 EXE 所在目录作为根目录；首次运行前先确认目录状态
        _initializedOk = PrepareRootDirectory();
        if (_initializedOk)
        {
            Directory.CreateDirectory(_logsDir);
            _logFile = Path.Combine(_logsDir, $"launcher_{DateTime.Now:yyyyMMdd_HHmmss}.log");
            LoadConfig();
            LoadRegistry();
            ApplyActiveInstancePaths();
            ApplyActiveVersion();
            _timer.Tick += (_, _) => OnTick();
            _timer.Start();
        }
        else
        {
            _logFile = "";
        }
    }

    private static string ResolveRootDir()
    {
        var exe = Environment.ProcessPath;
        if (!string.IsNullOrWhiteSpace(exe))
            return Path.GetDirectoryName(Path.GetFullPath(exe))!;
        return Path.GetDirectoryName(Path.GetFullPath(AppContext.BaseDirectory)) ?? AppContext.BaseDirectory;
    }

    private static string ResolveNode()
    {
        var fixedPath = @"C:\Program Files\nodejs\node.exe";
        if (File.Exists(fixedPath)) return fixedPath;
        var path = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var part in path.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                var candidate = Path.Combine(part.Trim(), "node.exe");
                if (File.Exists(candidate)) return candidate;
            }
            catch { /* ignore malformed PATH entries */ }
        }
        return "node.exe";
    }

    private void LoadConfig()
    {
        try
        {
            if (File.Exists(_configPath))
            {
                var loaded = JsonSerializer.Deserialize<LauncherConfig>(File.ReadAllText(_configPath, Encoding.UTF8));
                if (loaded != null)
                {
                    _config.Profile = NormalizeProfile(loaded.Profile);
                    _config.Port = string.IsNullOrWhiteSpace(loaded.Port) ? "0" : loaded.Port;
                    _config.ExtraArgs = loaded.ExtraArgs ?? "";
                    _config.Proxy = loaded.Proxy ?? "";
                    _config.AutoOpen = loaded.AutoOpen;
                    _config.StopOnClose = loaded.StopOnClose;
                    _config.ShortcutPromptShown = loaded.ShortcutPromptShown;
                    _config.UiLauncherTheme = Math.Clamp(loaded.UiLauncherTheme, 0, 14);
                    _config.UiBackgroundColorful = loaded.UiBackgroundColorful;
                    _config.UiLauncherHue = Math.Clamp(loaded.UiLauncherHue, 0, 360);
                    _config.UiLauncherSat = Math.Clamp(loaded.UiLauncherSat, 0, 100);
                    _config.UiLauncherLight = Math.Clamp(loaded.UiLauncherLight, 0, 100);
                    _config.UiLauncherDelta = Math.Clamp(loaded.UiLauncherDelta, 0, 180);
                }
            }
        }
        catch { /* fall back to defaults when config is corrupt */ }

        try
        {
            var pkg = Path.Combine(_appDir, "node_modules", "@deepseek-ai", "dsh", "package.json");
            if (File.Exists(pkg))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(pkg, Encoding.UTF8));
                if (doc.RootElement.TryGetProperty("version", out var v) && v.GetString() is { Length: > 0 } ver)
                    _dshVersion = ver;
            }
        }
        catch { /* keep default version label */ }
    }

    private void SaveConfig()
    {
        _config.Profile = NormalizeProfile(_config.Profile);
        _config.UiLauncherHue = ThemeManager.CustomHue;
        _config.UiLauncherSat = ThemeManager.CustomSat;
        _config.UiLauncherLight = ThemeManager.CustomLight;
        _config.UiLauncherDelta = ThemeManager.CustomDelta;
        SaveActiveInstanceSettings();
        try
        {
            Directory.CreateDirectory(_launcherDir);
            File.WriteAllText(_configPath, JsonSerializer.Serialize(_config, new JsonSerializerOptions { WriteIndented = true }), Encoding.UTF8);
        }
        catch (Exception ex)
        {
            AppendLog($"[警告] 保存设置失败: {ex.Message}");
        }
        SaveRegistry();
    }

    private void LoadSettingsToUi()
    {
        _loading = true;
        try
        {
            SideInstanceNameText.Text = _activeInstance.Name;
            SideVersionText.Text = $"DSH v{_dshVersion}";
            ChipApp.Text = $"安装目录  {_appDir}";
            ChipHome.Text = $"数据  {_homeDir}";
            ChipWorkspace.Text = $"工作区  {_workspaceDir}";
            InstAppText.Text = _appDir;
            InstHomeText.Text = _homeDir;
            InstWorkspaceText.Text = _workspaceDir;
            InstLogsText.Text = _logsDir;
            InstNodeText.Text = _nodeExe;
            SetProfilePills(_config.Profile);
            SelectComboByText(SettingsProfileCombo, _config.Profile);
            PortBox.Text = _config.Port;
            ExtraArgsBox.Text = _config.ExtraArgs;
            if (ProxyBox != null) ProxyBox.Text = _config.Proxy;
            AutoOpenCheck.IsChecked = _config.AutoOpen;
            StopOnCloseCheck.IsChecked = _config.StopOnClose;
            UpdateCommandPreview();
            UpdateUi();
            RefreshInstanceListUi();
            UpdateInstanceDetailUi();
            RefreshVersionUi();
            RefreshInstalledPlugins();
            InitThemeUi();
        }
        finally { _loading = false; }
    }

    private static void SelectComboByText(ComboBox combo, string text)
    {
        for (var i = 0; i < combo.Items.Count; i++)
        {
            if (combo.Items[i] is ComboBoxItem item && string.Equals(item.Content?.ToString(), text, StringComparison.OrdinalIgnoreCase))
            {
                combo.SelectedIndex = i;
                return;
            }
        }
        combo.SelectedIndex = 0;
    }

    private static string ComboText(ComboBox combo)
    {
        return combo.SelectedItem is ComboBoxItem item && item.Content != null ? item.Content.ToString() ?? "web" : "web";
    }

    // 启动器仅支持 web 启动模式：当前 dsh 0.4.x 无 tui profile，
    // headless 是一次性命令行任务模式（无网页界面，请在「终端」页手动执行）。
    // 旧配置/旧实例中残留的 tui/headless 一律归一化为 web，避免启动时报 profile 不存在。
    private static string NormalizeProfile(string? profile) => "web";

    private void SetProfilePills(string profile)
    {
        if (ProfileWebRadio == null) return;
        ProfileWebRadio.IsChecked = true;
    }

    private string BuildArguments()
    {
        var profile = string.IsNullOrWhiteSpace(_config.Profile) ? "web" : _config.Profile.Trim();
        var sb = new StringBuilder();
        sb.Append('"').Append(_dshBin).Append("\" --profile ").Append(profile);
        if (string.Equals(profile, "web", StringComparison.OrdinalIgnoreCase))
        {
            var port = int.TryParse(_config.Port, out var p) && p is >= 0 and <= 65535 ? p : 0;
            sb.Append(" --no-open --port ").Append(port);
        }
        if (!string.IsNullOrWhiteSpace(_config.ExtraArgs))
            sb.Append(' ').Append(_config.ExtraArgs.Trim());
        return sb.ToString();
    }

    private void UpdateCommandPreview()
    {
        var env = $"DSH_HOME={_homeDir}";
        CommandPreviewBox.Text = $"{env}{Environment.NewLine}cd \"{_workspaceDir}\"{Environment.NewLine}\"{_nodeExe}\" {BuildArguments()}";
        var label = $"{_activeInstance.Name} · {_config.Profile}";
        LogInstanceLabel.Text = label;
        LogPageInstanceLabel.Text = label;
        if (LaunchSubText != null) LaunchSubText.Text = $"{_activeInstance.Name} · {_config.Profile}";
    }

    private void AppendLog(string text)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(new Action(() => AppendLog(text)));
            return;
        }
        foreach (var raw in text.Replace("\r", "").Split('\n'))
        {
            var line = $"[{DateTime.Now:HH:mm:ss}] {raw}";
            LogBox.AppendText(line + "\n");
            LogPageBox.AppendText(line + "\n");
        }
        TrimLog(LogBox);
        TrimLog(LogPageBox);
        if (AutoScrollCheck.IsChecked == true) LogBox.ScrollToEnd();
        if (AutoScrollPageCheck.IsChecked == true) LogPageBox.ScrollToEnd();
    }

    private static void TrimLog(TextBox box)
    {
        const int max = 250_000;
        if (box.Text.Length > max)
            box.Text = box.Text[^max..];
    }

    private void WriteLogFile(string channel, string line)
    {
        try
        {
            lock (_fileLock)
                File.AppendAllText(_logFile, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [{channel}] {line}{Environment.NewLine}", Encoding.UTF8);
        }
        catch { /* logging must never crash the launcher */ }
    }

    private bool IsRunning => (_proc != null && !_proc.HasExited) || (_adoptedProc != null && !_adoptedProc.HasExited);

    private void UpdateUi()
    {
        var ownRunning = _proc != null && !_proc.HasExited;
        var adoptedRunning = _adoptedProc != null && !_adoptedProc.HasExited;
        var running = ownRunning || adoptedRunning;
        var pid = ownRunning ? _proc!.Id : adoptedRunning ? _adoptedProc!.Id : 0;
        var startedAt = ownRunning ? _startedAt : _adoptedStartedAt;

        string url;
        if (_webUrl != null) url = _webUrl;
        else if (adoptedRunning && _adoptedPort > 0) url = $"127.0.0.1:{_adoptedPort}（插件重启，token 由插件打开）";
        else if (adoptedRunning) url = "插件重启接管（端口未知）";
        else url = "—";

        SideStatusText.Text = running ? "运行中" : "已停止";
        SideStatusText.Foreground = running ? SuccessBrush : MutedBrush;
        SideStatusDot.Fill = running ? SuccessBrush : new SolidColorBrush(ThemeManager.Gray4.ToWpf());

        StatusBadgeText.Text = running ? (adoptedRunning ? "运行中 · 接管" : "运行中") : "已停止";
        StatusBadgeText.Foreground = running ? SuccessBrush : MutedBrush;
        StatusBadge.Background = running ? RunningBg : StoppedBg;

        StatusStateText.Text = running ? (adoptedRunning ? "运行中（插件重启接管）" : "运行中") : "已停止";
        PidText.Text = running ? pid.ToString() : "—";
        UptimeText.Text = running ? FormatUptime(DateTime.Now - startedAt) : "—";
        UrlText.Text = url;

        // PCL MyButton ColorType：运行中切换为 Red（#CE2111 边框文字 / 悬停 #FF4C4C / 背景 #80FBDDDD）
        PclAnim.SetColorType(MainActionButton, running ? PclBtnColor.Red : PclBtnColor.Highlight);
        LaunchMainText.Text = running ? "■  停止 DSH" : "▶  启动 DSH";
        LaunchMainText.Foreground = new SolidColorBrush(running ? ThemeManager.RedDark : ThemeManager.C3);
        LaunchSubText.Text = $"{_activeInstance.Name} · {_config.Profile}";

        PclAnim.SetColorType(HomeStartButton, running ? PclBtnColor.Red : PclBtnColor.Highlight);
        HomeStartButton.Content = running ? "停止 DSH" : "启动 DSH";
        HomeRestartButton.IsEnabled = running;
        HomeOpenWebButton.IsEnabled = _webUrl != null;
        RefreshInstanceListUi();
    }

    private static string FormatUptime(TimeSpan t)
    {
        return t.TotalHours >= 1 ? $"{(int)t.TotalHours}时{t.Minutes:00}分{t.Seconds:00}秒" : $"{t.Minutes:00}分{t.Seconds:00}秒";
    }

    private void OnTick()
    {
        if (_proc != null && _proc.HasExited)
        {
            HandleOwnProcessExit(_proc);
            return;
        }
        if (_adoptedProc != null)
        {
            if (_adoptedProc.HasExited)
            {
                _adoptedProc = null;
                _adoptedPort = 0;
                _webUrl = null;
                ClearRunState();
                AppendLog("[退出] 接管的 DSH 进程已结束。");
                UpdateUi();
                TryAdoptExternalAsync(2, 400);
                return;
            }
            UptimeText.Text = FormatUptime(DateTime.Now - _adoptedStartedAt);
            return;
        }
        if (_proc != null)
        {
            UptimeText.Text = FormatUptime(DateTime.Now - _startedAt);
            return;
        }
    }

    private static string SafeExitCode(Process p)
    {
        try { return p.ExitCode.ToString(); } catch { return "未知"; }
    }

    // ---------- window chrome / navigation ----------
    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        if (!_initializedOk)
        {
            Close();
            return;
        }
        ApplyThemeFromConfig();          // PCL2 主题引擎：启动时按保存的主题写资源
        LoadSettingsToUi();
        InitializeTerminal();
        if (!File.Exists(_dshBin))
            _ = BootstrapDshAsync();
        AppendLog($"[启动器] DSH Launcher NEO 2.6.0 · DSH 版本 v{_dshVersion}");
        AppendLog($"[启动器] 当前版本: {_activeInstance.Name} · DSH_HOME={_homeDir}");
        AppendLog($"[启动器] 日志文件: {_logFile}");
        WriteLogFile("launcher", $"DSH Launcher NEO 2.6.0 started, dsh v{_dshVersion}, version={_activeInstance.Name}");
        if (Environment.GetCommandLineArgs().Any(a => string.Equals(a, "--autostart", StringComparison.OrdinalIgnoreCase)))
            StartDsh();
        else
            OnStartupAdopt(); // 恢复/接管本目录下仍在运行的 DSH（只匹配本根目录，不碰其它目录）

        // 启动时自动安装/更新内置操作约定插件（已安装且内容一致时静默跳过）
        _ = EnsureContractPluginInstalledAsync();

        _currentPage = PageHome;
        AnimatePageIn(PageHome);

        CheckDesktopShortcutPrompt();
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2) return;
        if (e.LeftButton == MouseButtonState.Pressed && WindowState != WindowState.Maximized)
        {
            try { DragMove(); } catch { /* ignore drag interruption */ }
        }
    }

    // ---------- PCL 同款无边框自定义缩放 ----------
    private void Window_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (RootClip != null && RootBorder != null)
            RootClip.Rect = new Rect(0, 0, RootBorder.ActualWidth, RootBorder.ActualHeight);
    }

    private string? _resizeDir;
    private Point _resizeStartPt;
    private Rect _resizeStartBounds;

    private void Resize_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement fe) return;
        _resizeDir = fe.Tag?.ToString();
        _resizeStartPt = PointToScreen(e.GetPosition(this));
        _resizeStartBounds = new Rect(Left, Top, Width, Height);
        fe.CaptureMouse();
        e.Handled = true;
    }

    private void Resize_MouseMove(object sender, MouseEventArgs e)
    {
        if (_resizeDir == null) return;
        var dpi = VisualTreeHelper.GetDpi(this);
        var cur = PointToScreen(e.GetPosition(this));
        var dx = (cur.X - _resizeStartPt.X) / dpi.DpiScaleX;
        var dy = (cur.Y - _resizeStartPt.Y) / dpi.DpiScaleY;

        const double minW = 850, minH = 500;
        var dir = _resizeDir;
        var b = _resizeStartBounds;

        if (dir.Contains('R'))
        {
            Width = Math.Max(minW, b.Width + dx);
        }
        else if (dir.Contains('L'))
        {
            var newW = Math.Max(minW, b.Width - dx);
            Left = b.X + (b.Width - newW);
            Width = newW;
        }
        if (dir.Contains('B'))
        {
            Height = Math.Max(minH, b.Height + dy);
        }
        else if (dir.Contains('T'))
        {
            var newH = Math.Max(minH, b.Height - dy);
            Top = b.Y + (b.Height - newH);
            Height = newH;
        }
    }

    private void Resize_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        _resizeDir = null;
        if (sender is FrameworkElement fe) fe.ReleaseMouseCapture();
        e.Handled = true;
    }

    private void ToggleMaximize()
    {
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }

    private void Min_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void Max_Click(object sender, RoutedEventArgs e) => ToggleMaximize();
    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void Window_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        StopTerminalOnClose();
        StopPluginOperationOnClose();
        if (_config.StopOnClose && IsRunning)
        {
            try { StopDsh(); } catch { /* best effort on shutdown */ }
        }
        WriteLogFile("launcher", "DSH Launcher NEO closed");
    }

    // ===== 页面切换动画：进入 / 退场（PCL2 风格时间与缓动参数）=====
    private FrameworkElement? _currentPage;
    private int _navGeneration;

    private static List<FrameworkElement> GetAllAnimControls(FrameworkElement root, bool ignoreInvisibility = false)
    {
        var list = new List<FrameworkElement>();
        CollectAnimControls(root, list, ignoreInvisibility);
        return list;
    }

    // 收集参与动画的控件：卡片 / 按钮 / 文本块作为叶子节点（整体做动画，不再下钻）
    private static void CollectAnimControls(FrameworkElement el, List<FrameworkElement> list, bool ignoreInvisibility)
    {
        if (!ignoreInvisibility && el.Visibility == Visibility.Collapsed) return;
        if (el is TextBlock || el is System.Windows.Controls.Primitives.ButtonBase || el is Border) { list.Add(el); return; }
        if (el is ContentControl cc)
        {
            if (cc.Content is FrameworkElement fe) CollectAnimControls(fe, list, ignoreInvisibility);
            return;
        }
        if (el is Panel p)
        {
            foreach (FrameworkElement c in p.Children) CollectAnimControls(c, list, ignoreInvisibility);
            return;
        }
        if (el is Decorator d && d.Child is FrameworkElement ch) CollectAnimControls(ch, list, ignoreInvisibility);
    }

    /// <summary>页面进入动画：Opacity 0→1(100ms, EaseOutFluent Weak) + Y -16→-11(250ms, EaseOutFluent) →0(350ms, EaseOutBack)，每个控件延迟 +25ms。
    /// 滚动条横向位移动画未实现（DSH 使用原生 ScrollViewer，没有独立的滚动条对象可平移）。</summary>
    private void AnimatePageIn(FrameworkElement? page)
    {
        if (page == null) return;
        page.Visibility = Visibility.Visible;
        var controls = GetAllAnimControls(page, ignoreInvisibility: true);
        foreach (var c in controls) c.IsHitTestVisible = true;

        var list = new List<PclAniData>();
        var delay = 0;
        foreach (var c in controls.Where(k => k.Visibility == Visibility.Visible))
        {
            PclAni.Prepare(c, 0, 0, -16);
            list.Add(new PclAniData { Element = c, Kind = PclAniKind.Opacity, Delta = 1, Duration = 100, Delay = delay, Ease = PclAnim.EaseOutFluent(2) });
            list.Add(new PclAniData { Element = c, Kind = PclAniKind.TranslateY, Delta = 5, Duration = 250, Delay = delay, Ease = PclAnim.EaseOutFluent() });
            list.Add(new PclAniData { Element = c, Kind = PclAniKind.TranslateY, Delta = 11, Duration = 350, Delay = delay, Ease = PclAnim.EaseOutBack() });
            delay += 25;
        }
        PclAni.AniStart(list, "PageRight PageChange " + _navGeneration);
    }

    /// <summary>页面退场动画：每个控件 Opacity -1 / Y -6 各 70ms，延迟 +15ms；全部结束后 Collapsed 再回调。</summary>
    private void AnimatePageOut(FrameworkElement page, Action onDone)
    {
        var controls = GetAllAnimControls(page);
        var list = new List<PclAniData>();
        var delay = 0;
        foreach (var c in controls)
        {
            c.IsHitTestVisible = false;
            list.Add(new PclAniData { Element = c, Kind = PclAniKind.Opacity, Delta = -1, Duration = 70, Delay = delay });
            list.Add(new PclAniData { Element = c, Kind = PclAniKind.TranslateY, Delta = -6, Duration = 70, Delay = delay });
            delay += 15;
        }
        list.Add(new PclAniData
        {
            Kind = PclAniKind.Code,
            After = true,
            Code = () =>
            {
                page.Visibility = Visibility.Collapsed;
                onDone();
            }
        });
        PclAni.AniStart(list, "PageRight PageChange " + _navGeneration + " Out");
    }
    private void SwitchPage(string tag, FrameworkElement shown)
    {
        PageHome.Visibility = shown == PageHome ? Visibility.Visible : Visibility.Collapsed;
        PageInstance.Visibility = shown == PageInstance ? Visibility.Visible : Visibility.Collapsed;
        PageDownload.Visibility = shown == PageDownload ? Visibility.Visible : Visibility.Collapsed;
        PageLogs.Visibility = shown == PageLogs ? Visibility.Visible : Visibility.Collapsed;
        PageTerminal.Visibility = shown == PageTerminal ? Visibility.Visible : Visibility.Collapsed;
        PagePlugins.Visibility = shown == PagePlugins ? Visibility.Visible : Visibility.Collapsed;
        PageSettings.Visibility = shown == PageSettings ? Visibility.Visible : Visibility.Collapsed;
        PageTools.Visibility = shown == PageTools ? Visibility.Visible : Visibility.Collapsed;
        if (PageVersionSettings != null) PageVersionSettings.Visibility = shown == PageVersionSettings ? Visibility.Visible : Visibility.Collapsed;
        AnimatePageIn(shown);
        if (tag == "plugins") OnPluginsTabActivated();
        if (tag == "download") OnDownloadTabActivated();
    }

    /// <summary>切到指定页面：旧页先退场再切，代际号防止快速切换串台。</summary>
    private void ShowPage(string tag, FrameworkElement shown)
    {
        if (ReferenceEquals(shown, _currentPage)) return;
        var old = _currentPage;
        _currentPage = shown;
        var gen = ++_navGeneration;
        if (old != null && old.Visibility == Visibility.Visible)
        {
            AnimatePageOut(old, () =>
            {
                if (gen != _navGeneration) return;
                SwitchPage(tag, shown);
            });
        }
        else
        {
            SwitchPage(tag, shown);
        }
    }

    /// <summary>进入子页面模式：隐藏主导航栏与主侧栏，显示「返回 + 标题」头部。</summary>
    private void EnterSubMode(string title)
    {
        if (MainHeaderBorder != null) MainHeaderBorder.Visibility = Visibility.Collapsed;
        if (SubHeaderBorder != null) SubHeaderBorder.Visibility = Visibility.Visible;
        if (SubHeaderTitle != null) SubHeaderTitle.Text = title;
        if (MainSidebar != null) MainSidebar.Visibility = Visibility.Collapsed;
        if (SidebarColumn != null) SidebarColumn.Width = new GridLength(0);
    }

    private void ExitSubMode()
    {
        if (SubHeaderBorder != null) SubHeaderBorder.Visibility = Visibility.Collapsed;
        if (MainHeaderBorder != null) MainHeaderBorder.Visibility = Visibility.Visible;
        if (MainSidebar != null) MainSidebar.Visibility = Visibility.Visible;
        if (SidebarColumn != null) SidebarColumn.Width = new GridLength(300);
    }

    /// <summary>进入「版本选择」子页面（启动页左下的版本选择按钮入口）。</summary>
    private void ShowInstancesPage()
    {
        EnterSubMode("版本选择");
        ShowPage("instance", PageInstance);
    }

    private void GoHome()
    {
        if (NavHome.IsChecked != true) { NavHome.IsChecked = true; return; }
        ExitSubMode();
        ShowPage("home", PageHome);
    }

    private void SubHeaderBack_Click(object sender, RoutedEventArgs e)
    {
        if (PageVersionSettings != null && PageVersionSettings.Visibility == Visibility.Visible)
        {
            EnterSubMode("版本选择");
            ShowPage("instance", PageInstance);
            return;
        }
        GoHome();
    }

    private void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || PageHome == null) return;
        var tag = (sender as FrameworkElement)?.Tag?.ToString() ?? "home";
        FrameworkElement? shown = tag switch
        {
            "download" => PageDownload,
            "settings" => PageSettings,
            "tools" => PageTools,
            _ => PageHome,
        };
        if (shown == null) return;
        ExitSubMode();
        ShowPage(tag, shown);
    }
}