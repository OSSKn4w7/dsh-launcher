using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace DSHLauncher;

public partial class MainWindow
{
    private sealed class DshVersionInfo
    {
        public string Version { get; set; } = "";
        public string DateText { get; set; } = "—";
        public string Subtitle { get; set; } = "";
        public bool IsInstalled { get; set; }
        public string? InstalledDir { get; set; }
        public string? ExistingInstanceId { get; set; }
        public DateTime DateValue { get; set; }
    }

    private const string NpmRegistryUrl = "https://registry.npmjs.org/@deepseek-ai/dsh";
    private const string NpmMirrorUrl = "https://registry.npmmirror.com/@deepseek-ai/dsh";

    private readonly List<DshVersionInfo> _downloadVersions = new();
    private string? _downloadLatestRelease;
    private string? _downloadLatestPrerelease;
    private bool _downloadLoaded;
    private bool _downloadLoading;
    private bool _downloadBusy;

    private void GoDownload_Click(object sender, RoutedEventArgs e) => NavDownload.IsChecked = true;

    private void OnDownloadTabActivated()
    {
        if (!_downloadLoaded && !_downloadLoading)
            _ = LoadDownloadVersionsAsync();
        else
            RenderDownloadLists();
    }

    private async Task LoadDownloadVersionsAsync()
    {
        if (_downloadLoading) return;
        _downloadLoading = true;
        try
        {
            DownloadStatusText.Text = "正在获取 @deepseek-ai/dsh 版本列表...";
            var proxy = _config.Proxy ?? "";
            // 镜像与官方源并行请求，取最先成功的结果；每个路由有 15 秒超时，不会无限等待。
            var pending = new List<Task<string?>>
            {
                DownloadTextAsync(NpmMirrorUrl, proxy),
                DownloadTextAsync(NpmRegistryUrl, proxy),
            };
            string? json = null;
            while (pending.Count > 0)
            {
                var done = await Task.WhenAny(pending);
                pending.Remove(done);
                var text = await done;
                if (!string.IsNullOrEmpty(text)) { json = text; break; }
            }
            if (json == null)
            {
                DownloadStatusText.Text = "获取版本列表失败（请检查网络或在「设置」页填写可用的 HTTP 代理）。";
                return;
            }

            var parsed = ParseRegistryVersions(json);
            _downloadVersions.Clear();
            _downloadVersions.AddRange(parsed.versions);
            _downloadLatestRelease = parsed.latest;
            _downloadLatestPrerelease = parsed.latestPre;
            _downloadLoaded = _downloadVersions.Count > 0;
            RenderDownloadLists();
            DownloadStatusText.Text = $"共 {_downloadVersions.Count} 个版本 · 点击版本即可安装到新的独立版本目录";
        }
        catch (Exception ex)
        {
            DownloadStatusText.Text = "获取版本列表失败: " + ex.Message;
        }
        finally
        {
            _downloadLoading = false;
        }
    }

    private (List<DshVersionInfo> versions, string? latest, string? latestPre) ParseRegistryVersions(string json)
    {
        var list = new List<DshVersionInfo>();
        string? latest = null;
        string? latestPre = null;
        var times = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        if (root.TryGetProperty("time", out var timeEl) && timeEl.ValueKind == JsonValueKind.Object)
        {
            foreach (var p in timeEl.EnumerateObject())
            {
                if (p.Name is "created" or "modified") continue;
                if (p.Value.ValueKind == JsonValueKind.String &&
                    DateTimeOffset.TryParse(p.Value.GetString(), out var dto))
                    times[p.Name] = dto.LocalDateTime;
            }
        }
        if (root.TryGetProperty("dist-tags", out var tagsEl) && tagsEl.ValueKind == JsonValueKind.Object)
        {
            foreach (var p in tagsEl.EnumerateObject())
            {
                var val = p.Value.GetString();
                if (string.IsNullOrWhiteSpace(val)) continue;
                if (string.Equals(p.Name, "latest", StringComparison.OrdinalIgnoreCase)) latest = val;
                else if (latestPre == null || !val.Contains('-')) latestPre ??= val;
            }
        }
        if (root.TryGetProperty("versions", out var versEl) && versEl.ValueKind == JsonValueKind.Object)
        {
            foreach (var p in versEl.EnumerateObject())
            {
                var ver = p.Name;
                var date = times.TryGetValue(ver, out var d) ? d : DateTime.MinValue;
                list.Add(new DshVersionInfo
                {
                    Version = ver,
                    DateValue = date,
                    DateText = date == DateTime.MinValue ? "—" : date.ToString("yyyy/MM/dd HH:mm"),
                });
            }
        }

        list = list.OrderByDescending(v => v.DateValue).ThenByDescending(v => v.Version, StringComparer.OrdinalIgnoreCase).ToList();

        if (latest == null) latest = list.FirstOrDefault(v => !v.Version.Contains('-'))?.Version;
        if (latestPre == null) latestPre = list.FirstOrDefault(v => v.Version.Contains('-'))?.Version;
        if (latestPre != null && !latestPre.Contains('-')) latestPre = list.FirstOrDefault(v => v.Version.Contains('-'))?.Version;

        return (list, latest, latestPre);
    }

    private static string IconTextFor(string version)
    {
        if (version.Contains('-')) return "RC";
        var dot = version.IndexOf('.');
        return dot > 0 ? version[..dot] : "V";
    }

    private Button BuildVersionRow(DshVersionInfo info, bool showInstalledTag)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        var prerelease = info.Version.Contains('-');
        var icon = new Border
        {
            Width = 32,
            Height = 32,
            CornerRadius = new CornerRadius(8),
            Margin = new Thickness(0, 0, 10, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Background = new SolidColorBrush(prerelease ? Color.FromRgb(0x96, 0xC0, 0xF9) : Color.FromRgb(0x48, 0x90, 0xF5)),
        };
        icon.Child = new TextBlock
        {
            Text = IconTextFor(info.Version),
            Foreground = Brushes.White,
            FontWeight = FontWeights.Bold,
            FontSize = 10.5,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        sp.Children.Add(icon);

        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var titleRow = new StackPanel { Orientation = Orientation.Horizontal };
        titleRow.Children.Add(new TextBlock
        {
            Text = info.Version,
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Color.FromRgb(0x34, 0x3D, 0x4A)),
        });
        if (showInstalledTag && info.IsInstalled)
        {
            titleRow.Children.Add(new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(0xE8, 0xF7, 0xEF)),
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(6, 1, 6, 1),
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = "已安装", FontSize = 10.5, Foreground = new SolidColorBrush(Color.FromRgb(0x1F, 0xB2, 0x6F)) },
            });
        }
        texts.Children.Add(titleRow);
        texts.Children.Add(new TextBlock
        {
            Text = info.Subtitle,
            FontSize = 11.5,
            Foreground = new SolidColorBrush(Color.FromRgb(0x8C, 0x8C, 0x8C)),
            Margin = new Thickness(0, 1, 0, 0),
        });
        sp.Children.Add(texts);

        var btn = new Button
        {
            Style = (Style)FindResource("DownloadRowButton"),
            Content = sp,
            Tag = info,
            Margin = new Thickness(0, 1, 0, 1),
        };
        System.Windows.Automation.AutomationProperties.SetName(btn, $"dsh {info.Version} {info.Subtitle}");
        btn.Click += DownloadVersionRow_Click;
        return btn;
    }

    private void RenderDownloadLists()
    {
        if (DownloadLatestPanel == null) return;
        // 标记已安装（按当前版本管理中已有的 DSH 版本判断）
        var registeredVersions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var e in _registry.Instances)
        {
            var verOfEntry = ReadEntryDshVersion(e);
            if (!string.IsNullOrWhiteSpace(verOfEntry)) registeredVersions.Add(verOfEntry);
        }
        foreach (var v in _downloadVersions)
        {
            v.IsInstalled = registeredVersions.Contains(v.Version);
            v.Subtitle = $"发布于 {v.DateText}";
        }

        // PCL2 风格「已安装」：列出所有独立版本目录 + 默认实例，点击即可切换
        var installedInfos = _registry.Instances.OrderBy(e => e.CreatedAt, StringComparer.OrdinalIgnoreCase).Select(e => new DshVersionInfo
        {
            Version = ReadEntryDshVersion(e),
            IsInstalled = true,
            ExistingInstanceId = e.Id,
            InstalledDir = IsSelfContainedVersionDir(e.Dir) ? e.Dir : "默认实例（根目录）",
            Subtitle = $"{e.Name} · {(IsSelfContainedVersionDir(e.Dir) ? e.Dir : "默认实例")} · 点击切换",
        }).ToList();

        DownloadLatestPanel.Children.Clear();
        var latestRows = new List<DshVersionInfo>();
        if (_downloadLatestRelease != null)
        {
            var v = _downloadVersions.FirstOrDefault(x => x.Version == _downloadLatestRelease);
            if (v != null)
                latestRows.Add(new DshVersionInfo { Version = v.Version, IsInstalled = v.IsInstalled, InstalledDir = v.InstalledDir, Subtitle = $"最新正式版，发布于 {v.DateText}" });
        }
        if (_downloadLatestPrerelease != null && _downloadLatestPrerelease != _downloadLatestRelease)
        {
            var v = _downloadVersions.FirstOrDefault(x => x.Version == _downloadLatestPrerelease);
            if (v != null)
                latestRows.Add(new DshVersionInfo { Version = v.Version, IsInstalled = v.IsInstalled, InstalledDir = v.InstalledDir, Subtitle = $"最新预览版，发布于 {v.DateText}" });
        }
        foreach (var row in latestRows)
            DownloadLatestPanel.Children.Add(BuildVersionRow(row, true));
        if (latestRows.Count == 0)
            DownloadLatestPanel.Children.Add(new TextBlock { Text = "暂无数据", FontSize = 12, Foreground = new SolidColorBrush(Color.FromRgb(0x8C, 0x8C, 0x8C)) });
        DlLatestCard.Visibility = _downloadVersions.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        DownloadReleasePanel.Children.Clear();
        var releases = _downloadVersions.Where(v => !v.Version.Contains('-')).ToList();
        foreach (var v in releases) DownloadReleasePanel.Children.Add(BuildVersionRow(v, true));
        DlReleaseTitle.Text = $"正式版（{releases.Count}）";
        if (releases.Count == 0)
            DownloadReleasePanel.Children.Add(new TextBlock { Text = "暂无正式版", FontSize = 12, Foreground = new SolidColorBrush(Color.FromRgb(0x8C, 0x8C, 0x8C)) });

        DownloadPreviewPanel.Children.Clear();
        var previews = _downloadVersions.Where(v => v.Version.Contains('-')).ToList();
        foreach (var v in previews) DownloadPreviewPanel.Children.Add(BuildVersionRow(v, true));
        DlPreviewTitle.Text = $"预览版（{previews.Count}）";
        if (previews.Count == 0)
            DownloadPreviewPanel.Children.Add(new TextBlock { Text = "暂无预览版", FontSize = 12, Foreground = new SolidColorBrush(Color.FromRgb(0x8C, 0x8C, 0x8C)) });

        DownloadInstalledPanel.Children.Clear();
        foreach (var i in installedInfos) DownloadInstalledPanel.Children.Add(BuildVersionRow(i, false));
        DlInstalledTitle.Text = $"已安装（{installedInfos.Count}）";
        if (installedInfos.Count == 0)
            DownloadInstalledPanel.Children.Add(new TextBlock { Text = "暂无已安装版本", FontSize = 12, Foreground = new SolidColorBrush(Color.FromRgb(0x8C, 0x8C, 0x8C)) });

        ApplyDownloadCategory();
    }

    private string CurrentDownloadCategory()
    {
        if (DlCatRelease?.IsChecked == true) return "release";
        if (DlCatPreview?.IsChecked == true) return "preview";
        if (DlCatInstalled?.IsChecked == true) return "installed";
        return "all";
    }

    private void ApplyDownloadCategory()
    {
        var cat = CurrentDownloadCategory();
        if (DlReleaseCard == null) return;
        // 最新版本卡片：全部 / 正式版 / 预览版 显示
        DlLatestCard.Visibility = (_downloadVersions.Count > 0 && cat != "installed") ? Visibility.Visible : Visibility.Collapsed;
        DlReleaseCard.Visibility = (cat == "all" || cat == "release") ? Visibility.Visible : Visibility.Collapsed;
        DlPreviewCard.Visibility = (cat == "all" || cat == "preview") ? Visibility.Visible : Visibility.Collapsed;
        DlInstalledCard.Visibility = (cat == "all" || cat == "installed") ? Visibility.Visible : Visibility.Collapsed;
    }

    private void DownloadCategory_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return;
        ApplyDownloadCategory();
    }

    private static void ToggleCardBody(StackPanel panel, TextBlock chevron)
    {
        if (panel == null) return;
        var show = panel.Visibility != Visibility.Visible;
        panel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (chevron != null) chevron.Text = show ? "⌃" : "⌄";
    }

    private void DownloadToggleRelease_Click(object sender, RoutedEventArgs e) => ToggleCardBody(DownloadReleasePanel, DlReleaseChevron);
    private void DownloadTogglePreview_Click(object sender, RoutedEventArgs e) => ToggleCardBody(DownloadPreviewPanel, DlPreviewChevron);
    private void DownloadToggleInstalled_Click(object sender, RoutedEventArgs e) => ToggleCardBody(DownloadInstalledPanel, DlInstalledChevron);

    private void DownloadRefresh_Click(object sender, RoutedEventArgs e)
    {
        _downloadLoaded = false;
        _ = LoadDownloadVersionsAsync();
    }

    private void SetDownloadStatus(string text)
    {
        if (DownloadStatusText != null) DownloadStatusText.Text = text;
    }

    private void DownloadVersionRow_Click(object sender, RoutedEventArgs e)
    {
        if (_downloadBusy || _versionCreating) return;
        if (sender is not Button btn || btn.Tag is not DshVersionInfo info) return;

        // 「已安装」列表：点击直接切换到对应版本目录（PCL2 版本选择）
        if (!string.IsNullOrWhiteSpace(info.ExistingInstanceId))
        {
            SelectInstanceById(info.ExistingInstanceId);
            if (_activeInstance.Id == info.ExistingInstanceId)
            {
                SetDownloadStatus($"已切换到版本「{_activeInstance.Name}」");
                NavHome.IsChecked = true;
            }
            return;
        }

        if (IsRunning)
        {
            SetDownloadStatus("当前有版本正在运行，请先停止后再创建新版本。");
            return;
        }

        // PCL 风格：点击版本行后先弹出「输入版本名称」窗口，确认后再开始下载/安装
        var version = info.Version;
        var defaultName = string.IsNullOrWhiteSpace(DownloadInstanceNameBox?.Text)
            ? $"dsh {version}"
            : DownloadInstanceNameBox!.Text.Trim();
        ShowPclInputModal("输入版本名称", defaultName, name =>
        {
            _ = InstallDownloadVersionAsync(info, name);
        });
    }

    private async Task InstallDownloadVersionAsync(DshVersionInfo info, string versionName)
    {
        if (_downloadBusy || _versionCreating) return;
        var version = info.Version;
        _downloadBusy = true;
        try
        {
            SetDownloadStatus($"正在创建独立版本目录并安装 @deepseek-ai/dsh@{version} ...");
            var (ok, entry) = await CreateSelfContainedVersionAsync(versionName, version, msg =>
            {
                WriteLogFile("download", msg);
                if (msg.StartsWith("[安装]") || msg.StartsWith("[完成]") || msg.StartsWith("[失败]") || msg.StartsWith("[超时]"))
                    Dispatcher.BeginInvoke(new Action(() => SetDownloadStatus(msg)));
            });
            if (!ok || entry == null)
            {
                SetDownloadStatus($"创建 dsh {version} 独立版本失败，详情见日志。");
                return;
            }
            if (DownloadInstanceNameBox != null) DownloadInstanceNameBox.Text = "";
            RenderDownloadLists();
            SetDownloadStatus($"已创建独立版本「{entry.Name}」(dsh {entry.DshVersion})");
            NavHome.IsChecked = true;
        }
        catch (Exception ex)
        {
            SetDownloadStatus("创建版本失败: " + ex.Message);
        }
        finally
        {
            _downloadBusy = false;
        }
    }
}
