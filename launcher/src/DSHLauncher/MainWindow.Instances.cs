using System.IO;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;

namespace DSHLauncher;

public sealed class InstanceListItem
{
    public string Id { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string FavoriteMark { get; set; } = "";
    public string DirText { get; set; } = "";
    public string VersionText { get; set; } = "";
    public Visibility RunningVisibility { get; set; } = Visibility.Collapsed;
}

public partial class MainWindow
{
    private sealed class InstanceEntry
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string Description { get; set; } = "";
        public string Dir { get; set; } = ".";
        public string Profile { get; set; } = "web";
        public string Port { get; set; } = "0";
        public string ExtraArgs { get; set; } = "";
        public bool AutoOpen { get; set; } = true;
        public bool Favorite { get; set; }
        public string CreatedAt { get; set; } = "";
        /// <summary>相对程序根目录的 dsh 程序目录：默认 "app"，独立版本目录为 "versions\&lt;id&gt;\dsh"。</summary>
        public string VersionDir { get; set; } = "app";
        /// <summary>记录的 DSH 版本号（写入 version.json 供版本管理显示）。</summary>
        public string DshVersion { get; set; } = "";
    }

    private bool _versionCreating;

    private static bool IsSelfContainedVersionDir(string? dir)
    {
        if (string.IsNullOrWhiteSpace(dir)) return false;
        var norm = dir.Replace('/', '\\').Trim();
        return norm.StartsWith("versions\\", StringComparison.OrdinalIgnoreCase) && !norm.Equals("versions", StringComparison.OrdinalIgnoreCase);
    }

    private string ReadEntryDshVersion(InstanceEntry entry)
    {
        if (!string.IsNullOrWhiteSpace(entry.DshVersion)) return entry.DshVersion;
        try
        {
            var versionDir = Path.GetFullPath(Path.Combine(_rootDir, string.IsNullOrWhiteSpace(entry.VersionDir) ? "app" : entry.VersionDir));
            return ReadDshVersionInDir(versionDir) ?? "未安装";
        }
        catch { return "未安装"; }
    }

    /// <summary>为独立版本目录写入 version.json（PCL2 风格的自描述版本元数据）。</summary>
    private void WriteVersionMetadata(InstanceEntry entry)
    {
        if (!IsSelfContainedVersionDir(entry.Dir)) return;
        try
        {
            var dir = ResolveInstanceDir(entry);
            if (!Directory.Exists(dir)) return;
            if (string.IsNullOrWhiteSpace(entry.DshVersion))
                entry.DshVersion = ReadEntryDshVersion(entry);
            File.WriteAllText(Path.Combine(dir, "version.json"), JsonSerializer.Serialize(entry, InstanceJsonOptions), Encoding.UTF8);
        }
        catch { /* metadata sync is best effort */ }
    }

    private sealed class InstanceRegistry
    {
        public string SelectedId { get; set; } = "default";
        public List<InstanceEntry> Instances { get; set; } = new();
    }

    private static readonly JsonSerializerOptions InstanceJsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private bool _refreshingInstances;

    private string ResolveInstanceDir(InstanceEntry entry)
    {
        var rel = string.IsNullOrWhiteSpace(entry.Dir) ? "." : entry.Dir;
        return Path.GetFullPath(Path.Combine(_rootDir, rel));
    }

    private void LoadRegistry()
    {
        InstanceRegistry? loaded = null;
        try
        {
            if (File.Exists(_registryPath))
                loaded = JsonSerializer.Deserialize<InstanceRegistry>(File.ReadAllText(_registryPath, Encoding.UTF8));
        }
        catch
        {
            loaded = null; // 损坏时按首次迁移处理，原有 home/workspace 仍是默认实例
        }

        _registry.Instances.Clear();
        if (loaded?.Instances is { Count: > 0 })
        {
            foreach (var e in loaded.Instances)
            {
                if (e == null || string.IsNullOrWhiteSpace(e.Id)) continue;
                e.Name = string.IsNullOrWhiteSpace(e.Name) ? e.Id : e.Name.Trim();
                e.Dir = string.IsNullOrWhiteSpace(e.Dir) ? "." : e.Dir;
                e.Profile = string.IsNullOrWhiteSpace(e.Profile) ? "web" : e.Profile;
                e.Port = string.IsNullOrWhiteSpace(e.Port) ? "0" : e.Port;
                e.ExtraArgs ??= "";
                e.VersionDir = string.IsNullOrWhiteSpace(e.VersionDir) ? "app" : e.VersionDir;
                if (IsSelfContainedVersionDir(e.Dir) && string.Equals(e.VersionDir, "app", StringComparison.OrdinalIgnoreCase))
                    e.VersionDir = Path.Combine(e.Dir, "dsh");
                _registry.Instances.Add(e);
            }
            _registry.SelectedId = loaded.SelectedId ?? "";
        }

        // 像 PCL2 一样：扫描 versions\*\version.json，自动识别独立版本目录（即使注册表缺失也能恢复）
        try
        {
            if (Directory.Exists(_versionsDir))
            {
                foreach (var dir in Directory.GetDirectories(_versionsDir))
                {
                    var folder = Path.GetFileName(dir);
                    if (folder.StartsWith(".")) continue;
                    var metaPath = Path.Combine(dir, "version.json");
                    if (!File.Exists(metaPath)) continue;
                    var rel = Path.Combine("versions", folder);
                    var relNorm = rel.Replace('/', '\\');
                    if (_registry.Instances.Any(i => string.Equals((i.Dir ?? "").Replace('/', '\\'), relNorm, StringComparison.OrdinalIgnoreCase)))
                        continue;
                    try
                    {
                        var meta = JsonSerializer.Deserialize<InstanceEntry>(File.ReadAllText(metaPath, Encoding.UTF8));
                        if (meta == null) continue;
                        meta.Dir = rel;
                        meta.Id = string.IsNullOrWhiteSpace(meta.Id) ? folder : meta.Id;
                        meta.Name = string.IsNullOrWhiteSpace(meta.Name) ? folder : meta.Name.Trim();
                        meta.Profile = NormalizeProfile(meta.Profile);
                        meta.Port = string.IsNullOrWhiteSpace(meta.Port) ? "0" : meta.Port;
                        meta.VersionDir = string.IsNullOrWhiteSpace(meta.VersionDir) ? Path.Combine(rel, "dsh") : meta.VersionDir;
                        meta.CreatedAt = string.IsNullOrWhiteSpace(meta.CreatedAt) ? DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") : meta.CreatedAt;
                        _registry.Instances.Add(meta);
                    }
                    catch { /* skip malformed version.json */ }
                }
            }
        }
        catch { /* directory scan is best effort */ }

        if (_registry.Instances.Count == 0)
        {
            // 首次升级：把已安装的根目录实例 (home/workspace) 注册为「默认实例」，沿用 config.json 里的启动设置
            _registry.Instances.Add(new InstanceEntry
            {
                Id = "default",
                Name = "默认实例",
                Dir = ".",
                Profile = _config.Profile,
                Port = _config.Port,
                ExtraArgs = _config.ExtraArgs,
                AutoOpen = _config.AutoOpen,
                Favorite = true,
                CreatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                VersionDir = "app",
            });
            _registry.SelectedId = "default";
            SaveRegistry();
        }

        _activeInstance = _registry.Instances.FirstOrDefault(i => string.Equals(i.Id, _registry.SelectedId, StringComparison.OrdinalIgnoreCase))
                          ?? _registry.Instances[0];
        _registry.SelectedId = _activeInstance.Id;
        LoadActiveInstanceSettings();
    }

    private void SaveRegistry()
    {
        try
        {
            Directory.CreateDirectory(_launcherDir);
            File.WriteAllText(_registryPath, JsonSerializer.Serialize(_registry, InstanceJsonOptions), Encoding.UTF8);
            foreach (var e in _registry.Instances) WriteVersionMetadata(e);
        }
        catch (Exception ex)
        {
            AppendLog($"[警告] 保存实例列表失败: {ex.Message}");
        }
    }

    private void LoadActiveInstanceSettings()
    {
        _config.Profile = NormalizeProfile(_activeInstance.Profile);
        _config.Port = string.IsNullOrWhiteSpace(_activeInstance.Port) ? "0" : _activeInstance.Port;
        _config.ExtraArgs = _activeInstance.ExtraArgs ?? "";
        _config.AutoOpen = _activeInstance.AutoOpen;
    }

    private void SaveActiveInstanceSettings()
    {
        if (_activeInstance == null || string.IsNullOrWhiteSpace(_activeInstance.Id)) return;
        _activeInstance.Profile = NormalizeProfile(_config.Profile);
        _activeInstance.Port = string.IsNullOrWhiteSpace(_config.Port) ? "0" : _config.Port;
        _activeInstance.ExtraArgs = _config.ExtraArgs ?? "";
        _activeInstance.AutoOpen = _config.AutoOpen;
    }

    private void ApplyActiveInstancePaths()
    {
        var dir = ResolveInstanceDir(_activeInstance);
        _homeDir = Path.GetFullPath(Path.Combine(dir, "home"));
        _workspaceDir = Path.GetFullPath(Path.Combine(dir, "workspace"));
    }

    private static readonly string[] WorkspaceSubDirs = { "projects", "documents", "data", "outputs", "files", "temp" };

    private static void EnsureInstanceDirectories(string instanceDir)
    {
        Directory.CreateDirectory(Path.Combine(instanceDir, "home"));
        foreach (var sub in WorkspaceSubDirs)
            Directory.CreateDirectory(Path.Combine(instanceDir, "workspace", sub));
    }

    private string MakeUniqueInstanceId(string name)
    {
        var sb = new StringBuilder();
        foreach (var ch in name.ToLowerInvariant())
        {
            if ((ch >= 'a' && ch <= 'z') || (ch >= '0' && ch <= '9') || ch == '-' || ch == '_')
                sb.Append(ch);
        }
        var baseId = sb.Length == 0 ? "inst_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") : sb.ToString();
        if (baseId.Length > 28) baseId = baseId[..28];
        var id = baseId;
        var n = 2;
        while (_registry.Instances.Any(i => string.Equals(i.Id, id, StringComparison.OrdinalIgnoreCase)) ||
               Directory.Exists(Path.Combine(_instancesDir, id)) ||
               Directory.Exists(Path.Combine(_versionsDir, id)))
        {
            id = baseId + "_" + n++;
        }
        return id;
    }

    private void SelectInstanceById(string id, bool announce = true)
    {
        var entry = _registry.Instances.FirstOrDefault(i => string.Equals(i.Id, id, StringComparison.OrdinalIgnoreCase));
        if (entry == null) return;
        if (ReferenceEquals(entry, _activeInstance))
        {
            RefreshInstanceListUi();
            return;
        }
        if (IsRunning)
        {
            AppendLog($"[实例] 当前有实例正在运行，无法切换到「{entry.Name}」；请先停止 DSH。");
            RefreshInstanceListUi();
            return;
        }
        if (_versionCreating || _pluginBusy || _contractAutoInstalling || (_termProc != null && !_termProc.HasExited))
        {
            AppendLog("[版本] 有版本创建、插件操作或终端命令正在运行，请等待完成后再切换版本。");
            RefreshInstanceListUi();
            return;
        }

        SaveActiveInstanceSettings();
        var oldName = _activeInstance.Name;
        _activeInstance = entry;
        _registry.SelectedId = entry.Id;
        ApplyActiveInstancePaths();
        ApplyActiveVersion();
        LoadActiveInstanceSettings();
        SaveConfig();

        _termCwd = _workspaceDir;
        UpdateTerminalPrompt();
        AppendTerminalLine($"[实例] 终端已切换到「{entry.Name}」· DSH_HOME={_homeDir}");

        LoadSettingsToUi();
        if (announce)
            AppendLog($"[实例] 已从「{oldName}」切换到「{entry.Name}」(DSH_HOME={_homeDir})");
        _ = EnsureContractPluginInstalledAsync();
    }

    /// <summary>
    /// PCL2 风格版本管理：创建一个自包含的独立版本目录
    /// versions\&lt;id&gt;\{dsh\, home\, workspace\, version.json}，并切换过去。
    /// </summary>
    private async Task<(bool Ok, InstanceEntry? Entry)> CreateSelfContainedVersionAsync(string desiredName, string versionSpec, Action<string>? log = null)
    {
        if (IsRunning)
        {
            log?.Invoke("[版本] 当前有版本正在运行，请先停止后再创建。");
            return (false, null);
        }
        if (_versionCreating || _pluginBusy || _contractAutoInstalling || (_termProc != null && !_termProc.HasExited))
        {
            log?.Invoke("[版本] 当前有其他操作正在进行，请稍后再创建版本。");
            return (false, null);
        }

        var spec = (versionSpec ?? "").Trim();
        if (spec.Length == 0) spec = "latest";
        var baseName = (desiredName ?? "").Trim();
        if (baseName.Length == 0) baseName = $"dsh {spec}";
        if (baseName.Length > 40) baseName = baseName[..40];
        var name = baseName;
        var n = 2;
        while (_registry.Instances.Any(i => string.Equals(i.Name, name, StringComparison.OrdinalIgnoreCase)))
            name = $"{baseName} ({n++})";

        var id = MakeUniqueInstanceId(name);
        var relDir = Path.Combine("versions", id);
        var fullDir = Path.Combine(_rootDir, relDir);
        var programDir = Path.Combine(fullDir, "dsh");

        var task = CreateInstallTask($"DSH 版本安装: {name}");
        OpenTaskManager();

        _versionCreating = true;
        try
        {
            EnsureInstanceDirectories(fullDir);
            Directory.CreateDirectory(programDir);
            log?.Invoke($"[安装] 正在创建独立版本目录：{fullDir}");
            log?.Invoke($"[安装] 正在安装 @deepseek-ai/dsh@{spec} 到 dsh\\ ...");

            var (exitCode, _) = await RunNpmInstallAsync(programDir, spec, null, task);
            if (exitCode != 0)
            {
                log?.Invoke($"[失败] npm 退出码 {exitCode}，版本创建未完成。");
                TryDeleteDirectorySafe(fullDir);
                if (task.CancelRequested)
                {
                    log?.Invoke("[取消] 已取消安装并清理未完成的版本目录。");
                    CancelTask(task);
                }
                else
                {
                    FailTask(task, $"{task.Title} 失败，详情见运行日志");
                }
                return (false, null);
            }

            var ver = ReadDshVersionInDir(programDir);
            if (string.IsNullOrEmpty(ver))
            {
                log?.Invoke("[失败] 安装完成但未找到 @deepseek-ai/dsh/package.json，目录已清理。");
                TryDeleteDirectorySafe(fullDir);
                FailTask(task, $"{task.Title} 失败，详情见运行日志");
                return (false, null);
            }

            var entry = new InstanceEntry
            {
                Id = id,
                Name = name,
                Dir = relDir,
                Profile = "web",
                Port = "0",
                ExtraArgs = "",
                AutoOpen = true,
                Favorite = false,
                CreatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                VersionDir = Path.Combine(relDir, "dsh"),
                DshVersion = ver,
            };
            _registry.Instances.Add(entry);
            SaveRegistry();
            _versionCreating = false;
            SelectInstanceById(id, false);
            AppendLog($"[版本] 已创建独立版本「{name}」(dsh {ver})：{fullDir}");
            CompleteTask(task, $"版本「{name}」安装完成！");
            return (true, entry);
        }
        catch (Exception ex)
        {
            log?.Invoke($"[失败] 创建独立版本异常: {ex.Message}");
            AppendLog($"[版本] 创建独立版本失败: {ex.Message}");
            TryDeleteDirectorySafe(fullDir);
            if (task.CancelRequested) CancelTask(task);
            else FailTask(task, $"{task.Title} 失败，详情见运行日志");
            return (false, null);
        }
        finally
        {
            _versionCreating = false;
        }
    }

    private static void TryDeleteDirectorySafe(string dir)
    {
        try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { /* best effort */ }
    }

    private void RenameSelectedInstance()
    {
        var text = (InstanceNameBox.Text ?? "").Trim();
        if (text.Length == 0)
        {
            AppendLog("[实例] 实例名称不能为空。");
            return;
        }
        if (text.Length > 40) text = text[..40];
        if (_registry.Instances.Any(i => !ReferenceEquals(i, _activeInstance) && string.Equals(i.Name, text, StringComparison.OrdinalIgnoreCase)))
        {
            AppendLog($"[实例] 已存在同名实例：{text}");
            return;
        }
        var old = _activeInstance.Name;
        if (string.Equals(old, text, StringComparison.Ordinal))
        {
            UpdateInstanceDetailUi();
            return;
        }
        _activeInstance.Name = text;
        SaveRegistry();
        LoadSettingsToUi();
        AppendLog($"[实例] 已重命名「{old}」→「{text}」");
    }

    private void ToggleFavoriteInstance()
    {
        _activeInstance.Favorite = !_activeInstance.Favorite;
        SaveRegistry();
        RefreshInstanceListUi();
        UpdateInstanceDetailUi();
        AppendLog($"[实例] 「{_activeInstance.Name}」{( _activeInstance.Favorite ? "已加入收藏" : "已取消收藏")}。");
    }

    private async void DeleteSelectedInstance()
    {
        if (IsRunning)
        {
            AppendLog("[实例] 当前有版本正在运行，请先停止后再删除。");
            return;
        }
        if (_versionCreating || _pluginBusy || _contractAutoInstalling)
        {
            AppendLog("[实例] 当前有其他操作正在进行，请稍后再删除版本。");
            return;
        }
        if (_registry.Instances.Count <= 1)
        {
            AppendLog("[实例] 至少需要保留一个版本。");
            return;
        }
        if (string.Equals(_activeInstance.Dir?.Trim(), ".", StringComparison.Ordinal))
        {
            AppendLog("[实例] 默认实例使用根目录下的 home / workspace，启动器不会删除它；如需清理请手动处理。");
            return;
        }

        var full = ResolveInstanceDir(_activeInstance);
        var instancesRoot = Path.GetFullPath(_instancesDir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var versionsRoot = Path.GetFullPath(_versionsDir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (!full.StartsWith(instancesRoot, StringComparison.OrdinalIgnoreCase) &&
            !full.StartsWith(versionsRoot, StringComparison.OrdinalIgnoreCase))
        {
            AppendLog($"[实例] 拒绝删除：目录不在 instances 或 versions 下 ({full})。");
            return;
        }

        var confirm = MessageBox.Show(
            $"确定删除版本「{_activeInstance.Name}」吗？\n\n将永久删除整个版本目录（含 dsh、home、workspace）：\n{full}\n\n该操作不可恢复。",
            "删除版本", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (confirm != MessageBoxResult.Yes) return;

        var name = _activeInstance.Name;
        var task = CreateDeleteTask($"DSH 版本删除: {name}");
        OpenTaskManager();
        _versionCreating = true;
        try
        {
            AppendLog($"[版本] 正在删除版本目录（含 node_modules，可能需要几秒）：{full}");
            // 版本目录包含完整 dsh\node_modules，必须在后台线程逐文件删除并上报真实进度，避免界面“未响应”
            await Task.Run(() => DeleteDirectoryWithProgress(full, (done, total) =>
            {
                Dispatcher.BeginInvoke(new Action(() => ApplyDeleteProgress(task, done, total)));
            }));
            AppendLog($"[版本] 版本目录已删除：{full}");
        }
        catch (Exception ex)
        {
            _versionCreating = false;
            FailTask(task, $"版本「{name}」删除失败！");
            AppendLog($"[版本] 删除版本目录失败: {ex.Message}");
            return;
        }
        finally
        {
            _versionCreating = false;
        }

        _registry.Instances.Remove(_activeInstance);
        _activeInstance = _registry.Instances[0];
        _registry.SelectedId = _activeInstance.Id;
        ApplyActiveInstancePaths();
        ApplyActiveVersion();
        LoadActiveInstanceSettings();
        SaveRegistry();
        SaveConfig();
        _termCwd = _workspaceDir;
        UpdateTerminalPrompt();
        LoadSettingsToUi();
        AppendLog($"[版本] 已删除版本「{name}」并切换到「{_activeInstance.Name}」");
        CompleteTask(task, $"版本「{name}」已删除！");
        _ = EnsureContractPluginInstalledAsync();
    }

    /// <summary>递归删除目录：清除只读属性并带重试，供后台线程调用。</summary>
    private static void DeleteDirectoryRobust(string dir)
    {
        if (!Directory.Exists(dir)) return;
        try
        {
            foreach (var file in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
            {
                try
                {
                    var attr = File.GetAttributes(file);
                    if ((attr & FileAttributes.ReadOnly) != 0)
                        File.SetAttributes(file, attr & ~FileAttributes.ReadOnly);
                }
                catch { /* best effort */ }
            }
        }
        catch { /* best effort; Directory.Delete will report real failure */ }

        Exception? last = null;
        for (var attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                if (!Directory.Exists(dir)) return;
                Directory.Delete(dir, true);
                return;
            }
            catch (Exception ex)
            {
                last = ex;
                Thread.Sleep(300 * (attempt + 1));
            }
        }
        if (last != null) throw last;
    }

    private void RefreshInstanceListUi()
    {
        if (InstanceListBox == null) return;
        var running = IsRunning;
        var keyword = (InstanceSearchBox?.Text ?? "").Trim();
        var items = _registry.Instances
            .Where(e => keyword.Length == 0
                        || (e.Name ?? "").Contains(keyword, StringComparison.OrdinalIgnoreCase)
                        || (e.DshVersion ?? "").Contains(keyword, StringComparison.OrdinalIgnoreCase)
                        || ResolveInstanceDir(e).Contains(keyword, StringComparison.OrdinalIgnoreCase))
            .Select(e => new InstanceListItem
            {
                Id = e.Id,
                DisplayName = e.Name,
                FavoriteMark = e.Favorite ? "★" : "",
                DirText = ResolveInstanceDir(e),
                VersionText = $"dsh {ReadEntryDshVersion(e)} · {(string.IsNullOrWhiteSpace(e.Profile) ? "web" : e.Profile)} · {(running && ReferenceEquals(e, _activeInstance) ? "运行中" : "未运行")}",
                RunningVisibility = running && ReferenceEquals(e, _activeInstance) ? Visibility.Visible : Visibility.Collapsed,
            }).ToList();

        _refreshingInstances = true;
        try
        {
            InstanceListBox.ItemsSource = items;
            InstanceListBox.SelectedItem = items.FirstOrDefault(x => x.Id == _activeInstance.Id);
            if (FolderPathText != null) FolderPathText.Text = _rootDir;
        }
        finally
        {
            _refreshingInstances = false;
        }
        if (InstanceCountText != null) InstanceCountText.Text = $"{items.Count} 个";
        if (InstanceEmptyPanel != null) InstanceEmptyPanel.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }
    private void UpdateInstanceDetailUi()
    {
        if (SelectedInstanceNameText == null) return;
        SelectedInstanceNameText.Text = _activeInstance.Name;
        SelectedInstancePathText.Text = ResolveInstanceDir(_activeInstance);
        SelectedInstanceMetaText.Text = $"DSH_HOME: {_homeDir}    ·    Profile: {_config.Profile}    ·    dsh {_dshVersion}";
        if (SelectedInstanceDescText != null) SelectedInstanceDescText.Text = string.IsNullOrWhiteSpace(_activeInstance.Description) ? "暂无描述" : _activeInstance.Description;
        InstanceNameBox.Text = _activeInstance.Name;
        FavoriteInstanceButton.Content = _activeInstance.Favorite ? "★ 已收藏" : "☆ 收藏";
        if (PageVersionSettings != null && PageVersionSettings.Visibility == Visibility.Visible && SubHeaderTitle != null)
            SubHeaderTitle.Text = $"版本设置 - {_activeInstance.Name}";
    }

    // ---------- UI handlers ----------
    private void InstanceListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_refreshingInstances || !IsLoaded) return;
        if (InstanceListBox.SelectedItem is InstanceListItem item)
        {
            SelectInstanceById(item.Id);
            GoHome();
        }
    }

    private void RowSettings_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.Tag is string id)
        {
            SelectInstanceById(id, false);
            OpenCurrentVersionSettings("instance");
        }
    }

    private void InstanceSearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!IsLoaded) return;
        RefreshInstanceListUi();
    }
    private void OpenVersionSettings_Click(object sender, RoutedEventArgs e) => OpenCurrentVersionSettings("home");

    private void OpenCurrentVersionSettings(string returnTo = "home")
    {
        if (PageVersionSettings == null || _activeInstance == null) return;
        _versionSettingsReturn = returnTo == "instance" ? "instance" : "home";
        EnterSubMode($"版本设置 - {_activeInstance.Name}");
        ShowPage("version", PageVersionSettings);
        UpdateInstanceDetailUi();
    }

    private void RenameVersionFromSettings_Click(object sender, RoutedEventArgs e)
    {
        ShowPclInputModal("修改版本名称", _activeInstance.Name, name =>
        {
            if (string.IsNullOrWhiteSpace(name)) return;
            InstanceNameBox.Text = name;
            RenameSelectedInstance();
        });
    }

    private void OpenInstanceDir_Click(object sender, RoutedEventArgs e)
    {
        OpenDir(ResolveInstanceDir(_activeInstance));
    }

    private void VersionSettingsNav_Checked(object sender, RoutedEventArgs e)
    {
        if (VSOverviewPanel == null || !IsLoaded) return;
        var tag = (sender as FrameworkElement)?.Tag?.ToString() ?? "overview";
        VSOverviewPanel.Visibility = tag == "overview" ? Visibility.Visible : Visibility.Collapsed;
        VSSettingsPanel.Visibility = tag == "settings" ? Visibility.Visible : Visibility.Collapsed;
        VSModifyPanel.Visibility = tag == "modify" ? Visibility.Visible : Visibility.Collapsed;
        VSModPanel.Visibility = tag == "mod" ? Visibility.Visible : Visibility.Collapsed;
        VSExportPanel.Visibility = tag == "export" ? Visibility.Visible : Visibility.Collapsed;
        if (tag == "mod") OnPluginsTabActivated();
    }

    private void SettingsNav_Checked(object sender, RoutedEventArgs e)
    {
        if (SettingsNetworkPanel == null || !IsLoaded) return;
        var tag = (sender as FrameworkElement)?.Tag?.ToString() ?? "network";
        SettingsNetworkPanel.Visibility = tag == "network" ? Visibility.Visible : Visibility.Collapsed;
        SettingsAppearancePanel.Visibility = tag == "appearance" ? Visibility.Visible : Visibility.Collapsed;
        SettingsOtherPanel.Visibility = tag == "other" ? Visibility.Visible : Visibility.Collapsed;
    }


    private void ToolsNav_Checked(object sender, RoutedEventArgs e)
    {
        if (ToolsBoxPanel == null || !IsLoaded) return;
        var tag = (sender as FrameworkElement)?.Tag?.ToString() ?? "box";
        ToolsBoxPanel.Visibility = tag == "box" ? Visibility.Visible : Visibility.Collapsed;
        ToolsAboutPanel.Visibility = tag == "about" ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SaveProxy_Click(object sender, RoutedEventArgs e)
    {
        _config.Proxy = ProxyBox.Text.Trim();
        SaveConfig();
        SettingsHintText.Foreground = SuccessBrush;
        SettingsHintText.Text = "代理已保存 ✓";
    }
    private void RenameInstance_Click(object sender, RoutedEventArgs e) => RenameSelectedInstance();

    private void ToggleFavorite_Click(object sender, RoutedEventArgs e) => ToggleFavoriteInstance();

    private void DeleteInstance_Click(object sender, RoutedEventArgs e) => DeleteSelectedInstance();

    private void GoInstances_Click(object sender, RoutedEventArgs e) => ShowInstancesPage();

    private void InstanceNameBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Enter)
        {
            e.Handled = true;
            RenameSelectedInstance();
        }
    }
}
