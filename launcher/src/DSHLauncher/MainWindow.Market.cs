using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace DSHLauncher;

public partial class MainWindow
{
    private const string MarketCatalogUrl = "https://awesome-dsh-plugin.com/plugins.json";
    private List<MarketPluginRow> _marketCatalog = new();
    private bool _marketCatalogLoaded;
    private bool _marketLoading;
    private string _marketCatalogUpdated = "";

    private string MarketCacheDir => Path.Combine(_launcherDir, "cache");
    private string MarketCachePath => Path.Combine(MarketCacheDir, "market-catalog.json");

    private async Task EnsureMarketCatalogAsync(bool force)
    {
        if (_marketLoading) return;
        _marketLoading = true;
        try
        {
            if (MarketStatusText != null) MarketStatusText.Text = "正在加载插件市场目录...";
            var proxy = _config.Proxy ?? "";
            var cachePath = MarketCachePath;
            var cacheText = File.Exists(cachePath) ? await File.ReadAllTextAsync(cachePath) : null;

            List<MarketPluginRow>? rows = null;
            var updated = "";
            if (!force && cacheText != null)
            {
                var parsed = await Task.Run(() => ParseMarketCatalog(cacheText));
                if (parsed.rows.Count > 0)
                {
                    rows = parsed.rows;
                    updated = parsed.updated + "（本地缓存）";
                    AppendPluginLog($"[市场] 已加载本地缓存目录：{rows.Count} 条（刷新目录可获取最新）。");
                }
            }

            if (rows == null)
            {
                AppendPluginLog("[市场] 正在下载插件市场目录（约 27MB）...");
                var json = await DownloadTextAsync(MarketCatalogUrl, proxy);
                if (json == null)
                {
                    AppendPluginLog("[市场] 下载目录失败（请检查网络或在「设置」页填写可用的 HTTP 代理）。");
                    if (cacheText != null)
                    {
                        var parsed = await Task.Run(() => ParseMarketCatalog(cacheText));
                        if (parsed.rows.Count > 0)
                        {
                            rows = parsed.rows;
                            updated = parsed.updated + "（本地缓存）";
                            AppendPluginLog("[市场] 已回退到本地缓存目录。");
                        }
                    }
                    if (rows == null)
                    {
                        if (MarketStatusText != null) MarketStatusText.Text = "目录加载失败";
                        return;
                    }
                }
                else
                {
                    var parsed = await Task.Run(() => ParseMarketCatalog(json));
                    rows = parsed.rows;
                    updated = string.IsNullOrEmpty(parsed.updated) ? DateTime.Now.ToString("yyyy-MM-dd") : parsed.updated;
                    try
                    {
                        Directory.CreateDirectory(MarketCacheDir);
                        await File.WriteAllTextAsync(cachePath, json, Encoding.UTF8);
                    }
                    catch { /* cache write is best effort */ }
                    AppendPluginLog($"[市场] 目录下载完成：{rows.Count} 条，更新日期 {updated}。");
                }
            }

            _marketCatalog = rows ?? new List<MarketPluginRow>();
            _marketCatalogUpdated = updated;
            _marketCatalogLoaded = _marketCatalog.Count > 0;
            ApplyMarketFilter();
        }
        catch (Exception ex)
        {
            AppendPluginLog("[市场] 加载目录失败: " + ex.Message);
            if (MarketStatusText != null) MarketStatusText.Text = "目录加载失败";
        }
        finally
        {
            _marketLoading = false;
        }
    }

    private static async Task<string?> DownloadTextAsync(string url, string proxySetting)
    {
        // 每个路由单独限时：显式代理（若配置）→ 系统默认代理 → 直连。
        // 必须给连接和读取都加超时，避免某个路由无响应时页面长时间停在“正在获取”。
        var routes = new List<string?>();
        if (!string.IsNullOrWhiteSpace(proxySetting)) routes.Add(proxySetting.Trim());
        routes.Add(null);      // 系统默认代理设置（无代理时等同直连）
        routes.Add("DIRECT");

        foreach (var proxy in routes)
        {
            try
            {
                using var handler = new SocketsHttpHandler
                {
                    AllowAutoRedirect = true,
                    AutomaticDecompression = DecompressionMethods.All,
                    ConnectTimeout = TimeSpan.FromSeconds(8),
                };
                if (proxy == "DIRECT") handler.UseProxy = false;
                else if (proxy != null) handler.Proxy = new WebProxy(proxy);
                using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(15) };
                client.DefaultRequestHeaders.UserAgent.ParseAdd("DSH-Launcher/2.4.1");
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                using var resp = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cts.Token);
                resp.EnsureSuccessStatusCode();
                return await resp.Content.ReadAsStringAsync(cts.Token);
            }
            catch { /* try next route */ }
        }
        return null;
    }

    private static (List<MarketPluginRow> rows, string updated) ParseMarketCatalog(string json)
    {
        var list = new List<MarketPluginRow>();
        var updated = "";
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.TryGetProperty("updated", out var up) && up.ValueKind == JsonValueKind.String)
            updated = up.GetString() ?? "";
        if (!root.TryGetProperty("plugins", out var plugins) || plugins.ValueKind != JsonValueKind.Array)
            return (list, updated);

        foreach (var el in plugins.EnumerateArray())
        {
            if (el.ValueKind != JsonValueKind.Object) continue;
            var name = GetString(el, "name");
            var npm = GetString(el, "npm");
            var tarball = GetString(el, "tarball");
            var installRaw = GetString(el, "install");
            var target = !string.IsNullOrEmpty(npm) ? npm : !string.IsNullOrEmpty(tarball) ? tarball : ParseInstallTarget(installRaw);
            if (string.IsNullOrEmpty(target)) continue;

            var desc = "";
            if (el.TryGetProperty("description", out var d))
            {
                if (d.ValueKind == JsonValueKind.Object)
                {
                    var zh = GetString(d, "zh");
                    var en = GetString(d, "en");
                    desc = !string.IsNullOrEmpty(zh) ? zh : en;
                }
                else if (d.ValueKind == JsonValueKind.String) desc = d.GetString() ?? "";
            }

            var stars = 0;
            if (el.TryGetProperty("stars", out var se) && se.ValueKind == JsonValueKind.Number && se.TryGetInt32(out var s)) stars = s;
            long downloads = 0;
            if (el.TryGetProperty("downloads", out var de) && de.ValueKind == JsonValueKind.Number && de.TryGetInt64(out var dl)) downloads = dl;

            list.Add(new MarketPluginRow
            {
                Name = name,
                Owner = GetString(el, "owner"),
                Npm = npm,
                Tarball = tarball,
                Version = GetString(el, "version"),
                Category = GetString(el, "category"),
                Description = desc,
                InstallSpec = target,
                Stars = stars,
                Downloads = downloads,
            });
        }
        return (list, updated);
    }

    private static string GetString(JsonElement el, string name)
    {
        if (el.ValueKind == JsonValueKind.Object && el.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String)
            return v.GetString() ?? "";
        return "";
    }

    private static string ParseInstallTarget(string installRaw)
    {
        if (string.IsNullOrWhiteSpace(installRaw)) return "";
        if (!installRaw.Contains(" plugin ", StringComparison.OrdinalIgnoreCase) && !installRaw.TrimStart().StartsWith("plugin ", StringComparison.OrdinalIgnoreCase))
            return "";
        var m = Regex.Match(installRaw, @"\badd\s+(?:--?[^\s]+\s+)*(?:""([^""]+)""|'([^']+)'|(\S+))");
        if (!m.Success) return "";
        var value = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Success ? m.Groups[2].Value : m.Groups[3].Value;
        value = value.Trim().Trim('"', '\'');
        if (value.Length == 0 || value.StartsWith("-", StringComparison.Ordinal)) return "";
        return value;
    }

    private void UpdateMarketInstalledState()
    {
        if (!_marketCatalogLoaded || MarketList == null) return;
        ApplyMarketFilter();
    }

    private void ApplyMarketFilter()
    {
        if (!_marketCatalogLoaded || MarketList == null) return;
        var query = (MarketSearchBox?.Text ?? "").Trim();
        var terms = query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        IEnumerable<MarketPluginRow> seq = _marketCatalog;
        if (terms.Length > 0)
        {
            seq = seq.Where(r => terms.All(t =>
                r.Name.Contains(t, StringComparison.OrdinalIgnoreCase) ||
                r.Owner.Contains(t, StringComparison.OrdinalIgnoreCase) ||
                r.Npm.Contains(t, StringComparison.OrdinalIgnoreCase) ||
                r.Category.Contains(t, StringComparison.OrdinalIgnoreCase) ||
                r.Description.Contains(t, StringComparison.OrdinalIgnoreCase)));
        }

        var sortIdx = MarketSortCombo?.SelectedIndex ?? 0;
        var filtered = sortIdx switch
        {
            1 => seq.OrderByDescending(r => r.Downloads).ThenByDescending(r => r.Stars).ToList(),
            2 => seq.OrderBy(r => r.Title, StringComparer.OrdinalIgnoreCase).ToList(),
            _ => seq.OrderByDescending(r => r.Stars).ThenByDescending(r => r.Downloads).ToList(),
        };
        var matched = filtered.Count;
        var view = filtered.Take(60).ToList();
        foreach (var r in view)
            r.InstallButtonText = !string.IsNullOrEmpty(r.Npm) && _installedNames.Contains(r.Npm) ? "已安装" : "安装";
        MarketList.ItemsSource = null;
        MarketList.ItemsSource = view;
        if (MarketStatusText != null)
            MarketStatusText.Text = $"显示 {view.Count}/{matched} · 目录 {_marketCatalog.Count} 条 · {_marketCatalogUpdated}";
    }

    // ---------- UI handlers ----------
    private void MarketSearchBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            ApplyMarketFilter();
        }
    }

    private void MarketSearch_Click(object sender, RoutedEventArgs e) => ApplyMarketFilter();

    private void MarketFilter_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || MarketList == null) return;
        ApplyMarketFilter();
    }

    private void MarketRefresh_Click(object sender, RoutedEventArgs e)
    {
        _ = EnsureMarketCatalogAsync(true);
    }

    private void MarketInstall_Click(object sender, RoutedEventArgs e)
    {
        var row = (sender as FrameworkElement)?.Tag as MarketPluginRow;
        if (row == null || string.IsNullOrWhiteSpace(row.InstallSpec))
        {
            AppendPluginLog("[提示] 该条目没有可用的安装地址。");
            return;
        }
        _ = ExecutePluginOperationAsync("add", row.InstallSpec, row.Title);
    }
}
