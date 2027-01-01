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
    public Visibility RunningVisibility { get; set; } = Visibility.Collapsed;
}

public partial class MainWindow
{
    private sealed class InstanceEntry
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string Dir { get; set; } = ".";
        public string Profile { get; set; } = "web";
        public string Port { get; set; } = "0";
        public string ExtraArgs { get; set; } = "";
        public bool AutoOpen { get; set; } = true;
        public bool Favorite { get; set; }
        public string CreatedAt { get; set; } = "";
        /// <summary>相对项目根目录的 dsh 程序目录：默认 "app"，新版本为 "versions\&lt;版本&gt;"。</summary>
        public string VersionDir { get; set; } = "app";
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
                _registry.Instances.Add(e);
            }
            _registry.SelectedId = loaded.SelectedId ?? "";
        }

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
               Directory.Exists(Path.Combine(_instancesDir, id)))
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
        if (_pluginBusy || _contractAutoInstalling || (_termProc != null && !_termProc.HasExited))
        {
            AppendLog("[实例] 有插件操作或终端命令正在运行，请等待完成后再切换实例。");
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

    /// <summary>PCL 下载页点击版本后调用：按指定 dsh 版本目录创建新实例并切换过去。</summary>
    private void CreateInstanceForVersion(string desiredName, string versionDir, string version)
    {
        if (IsRunning)
        {
            AppendLog("[实例] 当前有实例正在运行，请先停止后再创建并切换。");
            return;
        }
        if (_pluginBusy || _contractAutoInstalling)
        {
            AppendLog("[实例] 当前有插件操作正在进行，请稍后再创建实例。");
            return;
        }

        var baseName = (desiredName ?? "").Trim();
        if (baseName.Length == 0) baseName = $"dsh {version}";
        if (baseName.Length > 40) baseName = baseName[..40];
        var name = baseName;
        var n = 2;
        while (_registry.Instances.Any(i => string.Equals(i.Name, name, StringComparison.OrdinalIgnoreCase)))
            name = $"{baseName} ({n++})";

        var id = MakeUniqueInstanceId(name);
        var relDir = Path.Combine("instances", id);
        var fullDir = Path.Combine(_rootDir, relDir);
        try
        {
            EnsureInstanceDirectories(fullDir);
        }
        catch (Exception ex)
        {
            AppendLog($"[实例] 创建目录失败: {ex.Message}");
            return;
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
            VersionDir = string.IsNullOrWhiteSpace(versionDir) ? "app" : versionDir,
        };
        _registry.Instances.Add(entry);
        SaveRegistry();
        SelectInstanceById(id, false);
        AppendLog($"[实例] 已创建实例「{name}」(dsh {version})：{fullDir}");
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

    private void DeleteSelectedInstance()
    {
        if (IsRunning)
        {
            AppendLog("[实例] 当前有实例正在运行，请先停止后再删除。");
            return;
        }
        if (_registry.Instances.Count <= 1)
        {
            AppendLog("[实例] 至少需要保留一个实例。");
            return;
        }
        if (string.Equals(_activeInstance.Dir?.Trim(), ".", StringComparison.Ordinal))
        {
            AppendLog("[实例] 默认实例使用根目录下的 home / workspace，启动器不会删除它；如需清理请手动处理。");
            return;
        }

        var full = ResolveInstanceDir(_activeInstance);
        var instancesRoot = Path.GetFullPath(_instancesDir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (!full.StartsWith(instancesRoot, StringComparison.OrdinalIgnoreCase))
        {
            AppendLog($"[实例] 拒绝删除：目录不在 instances 下 ({full})。");
            return;
        }

        var confirm = MessageBox.Show(
            $"确定删除实例「{_activeInstance.Name}」吗？\n\n将永久删除整个目录：\n{full}\n\n该操作不可恢复。",
            "删除实例", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (confirm != MessageBoxResult.Yes) return;

        var name = _activeInstance.Name;
        try
        {
            Directory.Delete(full, true);
        }
        catch (Exception ex)
        {
            AppendLog($"[实例] 删除失败: {ex.Message}");
            return;
        }

        _registry.Instances.Remove(_activeInstance);
        _activeInstance = _registry.Instances[0];
        _registry.SelectedId = _activeInstance.Id;
        ApplyActiveInstancePaths();
        ApplyActiveVersion();
        LoadActiveInstanceSettings();
        SaveConfig();
        _termCwd = _workspaceDir;
        UpdateTerminalPrompt();
        LoadSettingsToUi();
        AppendLog($"[实例] 已删除实例「{name}」并切换到「{_activeInstance.Name}」");
    }

    private void RefreshInstanceListUi()
    {
        if (InstanceListBox == null || _registry.Instances.Count == 0) return;
        var running = IsRunning;
        var items = _registry.Instances.Select(e => new InstanceListItem
        {
            Id = e.Id,
            DisplayName = e.Name,
            FavoriteMark = e.Favorite ? "★" : "",
            DirText = ResolveInstanceDir(e),
            RunningVisibility = running && ReferenceEquals(e, _activeInstance) ? Visibility.Visible : Visibility.Collapsed,
        }).ToList();

        _refreshingInstances = true;
        try
        {
            InstanceListBox.ItemsSource = items;
            InstanceListBox.SelectedItem = items.FirstOrDefault(x => x.Id == _activeInstance.Id);
        }
        finally
        {
            _refreshingInstances = false;
        }
        if (InstanceCountText != null) InstanceCountText.Text = $"{items.Count} 个";
    }

    private void UpdateInstanceDetailUi()
    {
        if (SelectedInstanceNameText == null) return;
        SelectedInstanceNameText.Text = _activeInstance.Name;
        SelectedInstancePathText.Text = ResolveInstanceDir(_activeInstance);
        SelectedInstanceMetaText.Text = $"DSH_HOME: {_homeDir}    ·    Profile: {_config.Profile}    ·    dsh {_dshVersion}";
        InstanceNameBox.Text = _activeInstance.Name;
        FavoriteInstanceButton.Content = _activeInstance.Favorite ? "★ 已收藏" : "☆ 收藏";
    }

    // ---------- UI handlers ----------
    private void InstanceListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_refreshingInstances || !IsLoaded) return;
        if (InstanceListBox.SelectedItem is InstanceListItem item)
            SelectInstanceById(item.Id);
    }

    private void RenameInstance_Click(object sender, RoutedEventArgs e) => RenameSelectedInstance();

    private void ToggleFavorite_Click(object sender, RoutedEventArgs e) => ToggleFavoriteInstance();

    private void DeleteInstance_Click(object sender, RoutedEventArgs e) => DeleteSelectedInstance();

    private void GoInstances_Click(object sender, RoutedEventArgs e) => NavInstance.IsChecked = true;

    private void InstanceNameBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Enter)
        {
            e.Handled = true;
            RenameSelectedInstance();
        }
    }
}
