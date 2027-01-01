using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace DSHLauncher;

public sealed class InstalledPluginRow
{
    public string Name { get; set; } = "";
    public string Version { get; set; } = "";
    public string Description { get; set; } = "";
    public string StatusText { get; set; } = "";
    public string UpdateLabel { get; set; } = "更新";
    public string RemoveLabel => "卸载";
    public Visibility UpdateVisibility { get; set; } = Visibility.Collapsed;
    public Visibility RemoveVisibility { get; set; } = Visibility.Collapsed;
    public string Spec { get; set; } = "";
    public bool IsNpmSource { get; set; }
    public string? LatestVersion { get; set; }
}

public sealed class MarketPluginRow
{
    public string Name { get; set; } = "";
    public string Owner { get; set; } = "";
    public string Npm { get; set; } = "";
    public string Tarball { get; set; } = "";
    public string Version { get; set; } = "";
    public string Category { get; set; } = "";
    public string Description { get; set; } = "";
    public string InstallSpec { get; set; } = "";
    public int Stars { get; set; }
    public long Downloads { get; set; }
    public string InstallButtonText { get; set; } = "安装";
    public string Title => !string.IsNullOrEmpty(Npm) ? Npm : Name;
    public string MetaText => $"★ {Stars:N0} · 下载 {(Downloads > 0 ? Downloads.ToString("N0") : "—")} · {Category} · 版本 {(string.IsNullOrEmpty(Version) ? "—" : Version)}";
}

public partial class MainWindow
{
    private List<InstalledPluginRow> _installedRows = new();
    private HashSet<string> _installedNames = new(StringComparer.OrdinalIgnoreCase);
    private bool _updatesChecking;

    private string ActiveProfileDir => Path.Combine(_homeDir, "profiles", string.IsNullOrWhiteSpace(_config.Profile) ? "web" : _config.Profile);

    private void OnPluginsTabActivated()
    {
        RefreshInstalledPlugins();
        _ = CheckPluginsUpdatesAsync();
        if (!_marketCatalogLoaded && !_marketLoading)
            _ = EnsureMarketCatalogAsync(false);
    }

    private static bool IsNpmDependency(string spec)
    {
        var s = spec.Trim();
        if (s.Length == 0) return false;
        if (s.StartsWith("file:", StringComparison.OrdinalIgnoreCase) || s.StartsWith("link:", StringComparison.OrdinalIgnoreCase) ||
            s.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || s.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
            s.StartsWith("git+", StringComparison.OrdinalIgnoreCase) || s.StartsWith("github:", StringComparison.OrdinalIgnoreCase) ||
            s.StartsWith("workspace:", StringComparison.OrdinalIgnoreCase) || s.StartsWith(".", StringComparison.Ordinal) || s.StartsWith("/", StringComparison.Ordinal))
            return false;
        if (s.Contains("://", StringComparison.Ordinal)) return false;
        return true;
    }

    private void RefreshInstalledPlugins()
    {
        if (PluginOpLog == null) return;
        var rows = new List<InstalledPluginRow>();
        try
        {
            var pkgPath = Path.Combine(ActiveProfileDir, "package.json");
            if (File.Exists(pkgPath))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(pkgPath));
                if (doc.RootElement.TryGetProperty("dependencies", out var deps) && deps.ValueKind == JsonValueKind.Object)
                {
                    foreach (var dep in deps.EnumerateObject())
                    {
                        var name = dep.Name;
                        var spec = dep.Value.GetString() ?? "";
                        var version = "";
                        var desc = "";
                        var modPkg = Path.Combine(ActiveProfileDir, "node_modules", name.Replace('/', Path.DirectorySeparatorChar), "package.json");
                        if (File.Exists(modPkg))
                        {
                            try
                            {
                                using var pdoc = JsonDocument.Parse(File.ReadAllText(modPkg));
                                if (pdoc.RootElement.TryGetProperty("version", out var v)) version = v.GetString() ?? "";
                                if (pdoc.RootElement.TryGetProperty("description", out var d)) desc = d.GetString() ?? "";
                            }
                            catch { /* keep empty version */ }
                        }
                        var isNpm = IsNpmDependency(spec);
                        var row = new InstalledPluginRow
                        {
                            Name = name,
                            Version = string.IsNullOrEmpty(version) ? "?" : version,
                            Description = desc,
                            Spec = spec,
                            IsNpmSource = isNpm,
                            StatusText = isNpm ? "检查中..." : spec.StartsWith("file:", StringComparison.OrdinalIgnoreCase) ? "本地安装包（file:）" : "外部/链接来源",
                            RemoveVisibility = name.StartsWith("@deepseek-ai/", StringComparison.OrdinalIgnoreCase) ? Visibility.Collapsed : Visibility.Visible,
                        };
                        rows.Add(row);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            AppendPluginLog("[错误] 读取 profile 插件列表失败: " + ex.Message);
        }

        rows = rows.OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ToList();
        _installedRows = rows;
        _installedNames = rows.Select(r => r.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (InstalledList != null)
        {
            InstalledList.ItemsSource = null;
            InstalledList.ItemsSource = rows;
        }
        if (InstalledCountText != null) InstalledCountText.Text = $"{rows.Count} 个";
        if (PluginProfileBadge != null)
            PluginProfileBadge.Text = $"profile: {(_config.Profile ?? "web")} · {_homeDir}";
        UpdateMarketInstalledState();
    }

    private async Task CheckPluginsUpdatesAsync()
    {
        if (_updatesChecking) return;
        _updatesChecking = true;
        try
        {
            RefreshInstalledPlugins();
            var rows = _installedRows.ToList();
            var npmRows = rows.Where(r => r.IsNpmSource).ToList();
            var tasks = npmRows.Select(async r =>
            {
                var latest = await FetchNpmLatestVersionAsync(r.Name);
                r.LatestVersion = latest;
            }).ToList();
            await Task.WhenAll(tasks);

            var updatable = 0;
            foreach (var r in rows)
            {
                if (!r.IsNpmSource) continue;
                if (r.LatestVersion == null)
                {
                    r.StatusText = "检查更新失败（网络）";
                    continue;
                }
                if (r.Version == "?" || r.Version.Length == 0)
                {
                    r.StatusText = "未找到本地安装版本";
                    continue;
                }
                if (CompareSemver(r.LatestVersion, r.Version) > 0)
                {
                    updatable++;
                    r.StatusText = $"可更新 → v{r.LatestVersion}";
                    r.UpdateLabel = $"更新到 {r.LatestVersion}";
                    r.UpdateVisibility = Visibility.Visible;
                }
                else
                {
                    r.StatusText = "已是最新";
                    r.UpdateVisibility = Visibility.Collapsed;
                }
            }
            if (InstalledList != null)
            {
                InstalledList.ItemsSource = null;
                InstalledList.ItemsSource = rows;
            }
            AppendPluginLog($"[更新检查] 已检查 {rows.Count} 个插件，其中 {updatable} 个可更新。");
        }
        catch (Exception ex)
        {
            AppendPluginLog("[更新检查] 失败: " + ex.Message);
        }
        finally
        {
            _updatesChecking = false;
        }
    }

    private static int CompareSemver(string a, string b)
    {
        static (int[] core, string[] pre) Parse(string v)
        {
            v = v.Trim();
            if (v.StartsWith("v", StringComparison.OrdinalIgnoreCase)) v = v[1..];
            var build = v.IndexOf('+');
            if (build >= 0) v = v[..build];
            var dash = v.IndexOf('-');
            var coreStr = dash >= 0 ? v[..dash] : v;
            var preStr = dash >= 0 ? v[(dash + 1)..] : "";
            var core = coreStr.Split('.').Select(p => int.TryParse(new string(p.TakeWhile(char.IsDigit).ToArray()), out var n) ? n : 0).ToArray();
            var pre = preStr.Length == 0 ? Array.Empty<string>() : preStr.Split('.');
            return (core, pre);
        }

        var (ca, pa) = Parse(a);
        var (cb, pb) = Parse(b);
        for (var i = 0; i < Math.Max(ca.Length, cb.Length); i++)
        {
            var x = i < ca.Length ? ca[i] : 0;
            var y = i < cb.Length ? cb[i] : 0;
            if (x != y) return x.CompareTo(y);
        }
        if (pa.Length == 0 && pb.Length == 0) return 0;
        if (pa.Length == 0) return 1;
        if (pb.Length == 0) return -1;
        for (var i = 0; i < Math.Max(pa.Length, pb.Length); i++)
        {
            if (i >= pa.Length) return -1;
            if (i >= pb.Length) return 1;
            var na = int.TryParse(pa[i], out var x);
            var nb = int.TryParse(pb[i], out var y);
            if (na && nb) { if (x != y) return x.CompareTo(y); }
            else if (na) return -1;
            else if (nb) return 1;
            else
            {
                var c = string.CompareOrdinal(pa[i], pb[i]);
                if (c != 0) return c < 0 ? -1 : 1;
            }
        }
        return 0;
    }

    // ---------- UI handlers ----------
    private void PluginSpecBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            StartManualPluginInstall();
        }
    }

    private void PluginInstall_Click(object sender, RoutedEventArgs e) => StartManualPluginInstall();

    private void StartManualPluginInstall()
    {
        var spec = PluginSpecBox.Text.Trim();
        if (spec.Length == 0)
        {
            AppendPluginLog("[提示] 请输入 npm 包名、name@版本 或 GitHub tgz 链接。");
            return;
        }
        _ = ExecutePluginOperationAsync("add", spec, spec);
    }

    private void CheckUpdates_Click(object sender, RoutedEventArgs e)
    {
        AppendPluginLog("[更新检查] 开始检查已安装插件更新...");
        _ = CheckPluginsUpdatesAsync();
    }

    private void RefreshPlugins_Click(object sender, RoutedEventArgs e)
    {
        RefreshInstalledPlugins();
        _ = CheckPluginsUpdatesAsync();
        AppendPluginLog("[刷新] 已重新读取已安装插件列表。");
    }

    private void InstalledUpdate_Click(object sender, RoutedEventArgs e)
    {
        var name = (sender as FrameworkElement)?.Tag?.ToString();
        if (string.IsNullOrWhiteSpace(name)) return;
        var row = _installedRows.FirstOrDefault(r => string.Equals(r.Name, name, StringComparison.OrdinalIgnoreCase));
        if (row?.LatestVersion == null)
        {
            AppendPluginLog($"[提示] {name} 没有可用的更新目标版本。");
            return;
        }
        _ = ExecutePluginOperationAsync("add", $"{name}@{row.LatestVersion}", name);
    }

    private void InstalledRemove_Click(object sender, RoutedEventArgs e)
    {
        var name = (sender as FrameworkElement)?.Tag?.ToString();
        if (string.IsNullOrWhiteSpace(name)) return;
        var answer = MessageBox.Show($"确定要从当前实例的 {_config.Profile} profile 卸载插件 {name} 吗？\n\n卸载后需要重启 DSH 生效。", "卸载插件",
            MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes) return;
        _ = ExecutePluginOperationAsync("remove", name, name);
    }
}
