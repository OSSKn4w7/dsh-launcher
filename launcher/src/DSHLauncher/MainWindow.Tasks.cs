using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Threading;

namespace DSHLauncher;

public enum LauncherTaskStatus { Running, Completed, Failed }

public enum TaskStepState { Pending, Active, Done }

/// <summary>任务里的一个步骤：进行中显示真实百分比，未开始显示省略号，完成显示 100%。</summary>
public sealed class TaskStep : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    public string Title { get; private set; }
    public double Weight { get; }
    public TaskStepState State { get; private set; } = TaskStepState.Pending;
    public double Percent { get; private set; }

    public string PercentText => State == TaskStepState.Done ? "100%" : State == TaskStepState.Active ? $"{Math.Floor(Percent)}%" : "•••";

    public TaskStep(string title, double weight)
    {
        Title = title;
        Weight = weight;
    }

    public void SetTitle(string title)
    {
        if (string.Equals(Title, title, StringComparison.Ordinal)) return;
        Title = title;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Title)));
    }

    public void Activate()
    {
        if (State == TaskStepState.Done) return;
        State = TaskStepState.Active;
        Raise();
    }

    /// <summary>写入真实进度（取最大值，避免依赖树仍在解析时数字来回跳）。</summary>
    public void SetPercent(double value)
    {
        if (State == TaskStepState.Done) return;
        State = TaskStepState.Active;
        Percent = Math.Max(Percent, Math.Clamp(value, 0, 100));
        Raise();
    }

    public void Complete()
    {
        State = TaskStepState.Done;
        Percent = 100;
        Raise();
    }

    internal double Effective => State == TaskStepState.Done ? 100 : State == TaskStepState.Active ? Percent : 0;

    private void Raise() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PercentText)));
}

/// <summary>任务卡片：标题 + 步骤列表 + 取消动作，进度只来自实测数据。</summary>
public sealed class LauncherTask : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    public event Action? Changed;

    public string Title { get; }
    public ObservableCollection<TaskStep> Steps { get; } = new();
    public LauncherTaskStatus Status { get; internal set; } = LauncherTaskStatus.Running;
    public Action? CancelAction { get; set; }
    internal bool CancelRequested { get; set; }
    internal string CacheDir { get; set; } = "";
    public double Overall { get; private set; }
    public double SpeedBps { get; internal set; }
    public int RemainingCount { get; internal set; } = -1;
    public Visibility CancelVisibility => Status == LauncherTaskStatus.Running && CancelAction != null ? Visibility.Visible : Visibility.Collapsed;

    public LauncherTask(string title) => Title = title;

    public TaskStep AddStep(string title, double weight)
    {
        var step = new TaskStep(title, weight);
        Steps.Add(step);
        return step;
    }

    internal void Recalculate()
    {
        var sum = 0.0;
        foreach (var s in Steps) sum += s.Weight;
        if (sum <= 0) { Overall = 0; return; }
        var acc = 0.0;
        foreach (var s in Steps) acc += s.Weight * s.Effective;
        Overall = acc / sum;
    }

    internal void NotifyChanged()
    {
        Recalculate();
        Changed?.Invoke();
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CancelVisibility)));
    }

    public void RequestCancel()
    {
        if (Status != LauncherTaskStatus.Running) return;
        var action = CancelAction;
        if (action == null) return;
        CancelAction = null;
        CancelRequested = true;
        try { action(); } catch { /* 取消失败由任务自身收尾 */ }
        NotifyChanged();
    }
}

public partial class MainWindow
{
    private readonly ObservableCollection<LauncherTask> _tasks = new();
    private DispatcherTimer? _toastTimer;
    private FrameworkElement? _taskReturnPage;
    private string _taskReturnTag = "home";
    private string _taskReturnTitle = "";

    private void InitTaskManager()
    {
        if (TaskList != null && !ReferenceEquals(TaskList.ItemsSource, _tasks))
        {
            TaskList.ItemsSource = _tasks;
            _tasks.CollectionChanged += (_, _) => RefreshTaskSummary();
        }
        RefreshTaskSummary();
    }

    private void TaskManager_Click(object sender, RoutedEventArgs e) => OpenTaskManager();

    private void TaskCancel_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is LauncherTask task) task.RequestCancel();
    }

    private LauncherTask CreateInstallTask(string title)
    {
        var task = new LauncherTask(title);
        task.AddStep("解析依赖信息", 8);
        task.AddStep("下载并解压程序包", 88);
        task.AddStep("写入版本配置", 4);
        task.Steps[0].Activate();
        task.CacheDir = Path.Combine(_launcherDir, "cache", "npm", "task-" + Guid.NewGuid().ToString("N")[..10]);
        AddTask(task);
        return task;
    }

    private LauncherTask CreateDeleteTask(string title)
    {
        var task = new LauncherTask(title);
        task.AddStep("统计版本文件", 3);
        task.AddStep("删除版本文件", 95);
        task.AddStep("更新版本列表", 2);
        task.Steps[0].Activate();
        AddTask(task);
        return task;
    }

    private void AddTask(LauncherTask task)
    {
        task.Changed += RefreshTaskSummary;
        _tasks.Insert(0, task);
        RefreshTaskSummary();
    }

    // ---------- 安装进度 ----------

    /// <summary>解析 npm silly 日志：带 "OK for:" 的 placeDep 行（含 ROOT 与嵌套放置）即依赖树包总数，成功取回的 .tgz 去重计数为已下载包数。</summary>
    private sealed class NpmInstallProbe
    {
        private const string FetchOk = "http fetch GET 200 ";
        private readonly object _sync = new();
        private readonly HashSet<string> _tgz = new(StringComparer.OrdinalIgnoreCase);
        private int _placements;

        public string CacheDir { get; }
        public NpmInstallProbe(string cacheDir) => CacheDir = cacheDir;
        public int TotalPackages { get { lock (_sync) return _placements; } }
        public int FetchedPackages { get { lock (_sync) return _tgz.Count; } }

        public void Parse(string line)
        {
            if (string.IsNullOrEmpty(line)) return;
            if (line.Contains("silly placeDep ", StringComparison.Ordinal) && line.Contains(" OK for:", StringComparison.Ordinal))
            {
                lock (_sync) _placements++;
                return;
            }
            var at = line.IndexOf(FetchOk, StringComparison.Ordinal);
            if (at < 0) return;
            var start = at + FetchOk.Length;
            var end = line.IndexOf(".tgz", start, StringComparison.Ordinal);
            if (end < start) return;
            var url = line.Substring(start, end - start + 4);
            lock (_sync) _tgz.Add(url);
        }
    }

    private static long CalcDirBytes(string dir)
    {
        try
        {
            if (!Directory.Exists(dir)) return 0;
            long total = 0;
            foreach (var file in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
            {
                try { total += new FileInfo(file).Length; } catch { /* 文件可能正被写入 */ }
            }
            return total;
        }
        catch { return 0; }
    }

    private async Task MonitorInstallAsync(LauncherTask task, NpmInstallProbe probe, Process proc)
    {
        var sw = Stopwatch.StartNew();
        long lastBytes = 0;
        double lastT = 0, ema = 0;
        var downloadStarted = false;
        while (!proc.HasExited)
        {
            await Task.Delay(350).ConfigureAwait(false);
            if (proc.HasExited) break;
            var bytes = CalcDirBytes(Path.Combine(probe.CacheDir, "_cacache", "content-v2"));
            var t = sw.Elapsed.TotalSeconds;
            var total = probe.TotalPackages;
            var got = probe.FetchedPackages;
            if (!downloadStarted && got > 0)
            {
                // 第一个程序包开始取回：此前缓存里只有依赖元数据，不能算作下载速度的基数。
                downloadStarted = true;
                lastBytes = bytes;
                lastT = t;
                ema = 0;
            }
            else if (downloadStarted)
            {
                var dt = t - lastT;
                if (dt > 0.05)
                {
                    var inst = Math.Max(0, bytes - lastBytes) / dt;
                    ema = ema <= 0 ? inst : ema * 0.55 + inst * 0.45;
                    lastBytes = bytes;
                    lastT = t;
                }
            }
            try { await Dispatcher.InvokeAsync(() => ApplyInstallProgress(task, total, got, ema)); }
            catch { break; }
        }
    }

    private void ApplyInstallProgress(LauncherTask task, int total, int fetched, double speedBps)
    {
        if (task.Status != LauncherTaskStatus.Running) return;
        var resolve = task.Steps[0];
        var download = task.Steps[1];
        var finalize = task.Steps[2];

        // 依赖树解析阶段（尚未取回任何 .tgz）：包总数还在增长，不能当分母；只报告"已发现 N 个依赖"。
        if (fetched <= 0)
        {
            resolve.SetTitle(total > 0 ? $"解析依赖信息（已发现 {total} 个依赖）" : "解析依赖信息");
            task.SpeedBps = 0;
            task.RemainingCount = -1;
            task.Recalculate();
            RefreshTaskSummary();
            return;
        }

        if (resolve.State != TaskStepState.Done)
        {
            resolve.SetTitle("解析依赖信息");
            resolve.Complete();
            download.Activate();
        }
        if (total > 0)
        {
            if (fetched >= total)
            {
                if (download.State != TaskStepState.Done)
                {
                    download.Complete();
                    finalize.Activate();
                }
            }
            else if (download.State == TaskStepState.Active)
            {
                download.SetPercent(fetched * 100.0 / total);
            }
        }
        task.SpeedBps = speedBps;
        // 剩余文件在下载阶段只减不增；解析阶段不显示数字（RemainingCount = -1 → "…"）。
        var remain = total > 0 ? Math.Max(total - fetched, 0) : -1;
        if (remain >= 0 && task.RemainingCount >= 0) remain = Math.Min(remain, task.RemainingCount);
        task.RemainingCount = remain;
        task.Recalculate();
        RefreshTaskSummary();
    }

    // ---------- 删除进度 ----------

    /// <summary>后台线程逐文件删除并上报真实进度：先统计文件总数，再按已删除数回报。</summary>
    private static void DeleteDirectoryWithProgress(string dir, Action<int, int> report)
    {
        if (!Directory.Exists(dir))
        {
            report(0, 0);
            return;
        }
        var files = new List<string>();
        try { files.AddRange(Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories)); }
        catch { /* 枚举失败的残余由最终 Directory.Delete 兜底 */ }
        int total = files.Count, done = 0;
        report(done, total);
        var clock = Stopwatch.StartNew();
        foreach (var file in files)
        {
            try
            {
                var attr = File.GetAttributes(file);
                if ((attr & FileAttributes.ReadOnly) != 0) File.SetAttributes(file, attr & ~FileAttributes.ReadOnly);
            }
            catch { /* best effort */ }
            try
            {
                File.Delete(file);
                if (!File.Exists(file)) done++;
            }
            catch
            {
                try
                {
                    File.SetAttributes(file, FileAttributes.Normal);
                    File.Delete(file);
                    if (!File.Exists(file)) done++;
                }
                catch { /* 被占用的文件留给最终整目录删除重试 */ }
            }
            if (clock.ElapsedMilliseconds >= 120)
            {
                clock.Restart();
                report(done, total);
            }
        }
        report(done, total);

        try
        {
            foreach (var sub in Directory.EnumerateDirectories(dir, "*", SearchOption.AllDirectories).OrderByDescending(p => p.Length))
            {
                try { Directory.Delete(sub, false); } catch { /* 由下面整目录删除处理 */ }
            }
        }
        catch { /* ignore */ }
        try { Directory.Delete(dir, true); }
        catch { DeleteDirectoryRobust(dir); }
    }

    private void ApplyDeleteProgress(LauncherTask task, int done, int total)
    {
        if (task.Status != LauncherTaskStatus.Running) return;
        var scan = task.Steps[0];
        var remove = task.Steps[1];
        var update = task.Steps[2];
        if (scan.State == TaskStepState.Active)
        {
            scan.Complete();
            remove.Activate();
        }
        if (remove.State == TaskStepState.Active)
        {
            if (total <= 0) remove.SetPercent(100);
            else remove.SetPercent(done * 100.0 / total);
        }
        task.RemainingCount = Math.Max(total - done, 0);
        task.SpeedBps = 0;
        task.Recalculate();
        RefreshTaskSummary();
    }

    // ---------- 任务收尾 ----------

    private void CompleteTask(LauncherTask task, string? toast = null)
    {
        task.CancelAction = null;
        foreach (var step in task.Steps) step.Complete();
        task.Status = LauncherTaskStatus.Completed;
        task.SpeedBps = 0;
        task.RemainingCount = 0;
        task.Recalculate();
        task.NotifyChanged();
        RefreshTaskSummary();
        if (!string.IsNullOrEmpty(toast)) ShowToast(toast!);
    }

    private void FailTask(LauncherTask task, string? toast = null)
    {
        task.CancelAction = null;
        task.Status = LauncherTaskStatus.Failed;
        task.SpeedBps = 0;
        task.Recalculate();
        task.NotifyChanged();
        RefreshTaskSummary();
        if (!string.IsNullOrEmpty(toast)) ShowToast(toast!);
    }

    private void CancelTask(LauncherTask task)
    {
        task.CancelAction = null;
        task.Status = LauncherTaskStatus.Failed;
        _tasks.Remove(task);
        RefreshTaskSummary();
        ShowToast($"{task.Title} 已取消！");
    }

    private void ShowToast(string text)
    {
        if (ToastBorder == null || ToastText == null) return;
        ToastText.Text = text;
        ToastBorder.Visibility = Visibility.Visible;
        _toastTimer?.Stop();
        _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.2) };
        _toastTimer.Tick += (_, _) =>
        {
            _toastTimer?.Stop();
            ToastBorder.Visibility = Visibility.Collapsed;
        };
        _toastTimer.Start();
    }

    // ---------- 左侧汇总面板 ----------

    private void RefreshTaskSummary()
    {
        if (TaskTotalPercentText == null) return;
        var running = _tasks.FirstOrDefault(t => t.Status == LauncherTaskStatus.Running);
        var cur = running ?? _tasks.FirstOrDefault();
        TaskTotalPercentText.Text = cur == null ? "0.00 %" : $"{cur.Overall:F2} %";
        TaskSpeedText.Text = cur != null && cur.Status == LauncherTaskStatus.Running && cur.SpeedBps > 0 ? FormatSpeed(cur.SpeedBps) : "—";
        TaskRemainingText.Text = cur == null || cur.Status != LauncherTaskStatus.Running
            ? "0"
            : cur.RemainingCount >= 0 ? cur.RemainingCount.ToString() : "…";
        if (TaskEmptyText != null) TaskEmptyText.Visibility = _tasks.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private static string FormatSpeed(double bps)
    {
        if (bps >= 1024 * 1024) return $"{bps / 1048576:0.00} M/s";
        if (bps >= 1024) return $"{bps / 1024:0} K/s";
        return $"{bps:0} B/s";
    }

    // ---------- 任务管理页导航 ----------

    private void OpenTaskManager()
    {
        if (PageTasks == null) return;
        if (!ReferenceEquals(_currentPage, PageTasks))
        {
            if (ReferenceEquals(_currentPage, PageVersionSettings))
            {
                _taskReturnPage = PageVersionSettings;
                _taskReturnTag = "version";
                _taskReturnTitle = SubHeaderTitle?.Text ?? "";
            }
            else if (ReferenceEquals(_currentPage, PageInstance))
            {
                _taskReturnPage = PageInstance;
                _taskReturnTag = "instance";
                _taskReturnTitle = "版本选择";
            }
            else
            {
                _taskReturnPage = _currentPage ?? PageHome;
                _taskReturnTag = ReferenceEquals(_currentPage, PageDownload) ? "download"
                    : ReferenceEquals(_currentPage, PageSettings) ? "settings"
                    : ReferenceEquals(_currentPage, PageTools) ? "tools"
                    : "home";
                _taskReturnTitle = "";
            }
        }
        EnterSubMode("任务管理");
        ShowPage("tasks", PageTasks);
    }

    private void BackFromTaskManager()
    {
        var page = _taskReturnPage ?? PageHome;
        if (ReferenceEquals(page, PageVersionSettings))
        {
            // 任务期间可能已删除/新建/切换过版本，标题按当前实例重算。
            EnterSubMode($"版本设置 - {_activeInstance.Name}");
            ShowPage("version", PageVersionSettings);
            UpdateInstanceDetailUi();
            return;
        }
        if (ReferenceEquals(page, PageInstance))
        {
            EnterSubMode("版本选择");
            ShowPage("instance", PageInstance);
            return;
        }
        ExitSubMode();
        ShowPage(_taskReturnTag, page);
    }
}
