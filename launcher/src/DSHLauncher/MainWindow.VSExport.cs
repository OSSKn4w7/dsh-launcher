using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;

namespace DSHLauncher;

public partial class MainWindow
{
    private string ResolveExportsDir() => Path.Combine(ResolveInstanceDir(_activeInstance), "exports");

    private void EditVersionDesc_Click(object sender, RoutedEventArgs e)
    {
        ShowPclInputModal("修改版本描述", _activeInstance.Description ?? "", desc =>
        {
            _activeInstance.Description = (desc ?? "").Trim();
            SaveRegistry();
            UpdateInstanceDetailUi();
            AppendLog($"[版本] 已更新版本描述：{_activeInstance.Name}");
        });
    }

    private void ExportStartScript_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var dir = ResolveExportsDir();
            Directory.CreateDirectory(dir);
            var file = Path.Combine(dir, $"launch-{_activeInstance.Id}.bat");
            var sb = new StringBuilder();
            sb.AppendLine("@echo off");
            sb.AppendLine("chcp 65001 >nul");
            sb.AppendLine($"set \"DSH_HOME={_homeDir}\"");
            sb.AppendLine("set \"NODE_OPTIONS=\"");
            sb.AppendLine($"cd /d \"{_workspaceDir}\"");
            sb.AppendLine($"\"{_nodeExe}\" {BuildArguments()}");
            File.WriteAllText(file, sb.ToString(), new UTF8Encoding(false));
            if (ExportLogBox != null)
                ExportLogBox.Text = $"[完成] 已导出启动脚本：{file}{System.Environment.NewLine}";
            AppendLog($"[导出] 启动脚本 → {file}");
        }
        catch (Exception ex)
        {
            if (ExportLogBox != null)
                ExportLogBox.Text = $"[失败] 导出启动脚本: {ex.Message}{System.Environment.NewLine}";
        }
    }

    private void ExportInstanceInfo_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var dir = ResolveExportsDir();
            Directory.CreateDirectory(dir);
            var file = Path.Combine(dir, $"instance-{_activeInstance.Id}.json");
            var info = new Dictionary<string, object>
            {
                ["name"] = _activeInstance.Name,
                ["description"] = _activeInstance.Description ?? "",
                ["id"] = _activeInstance.Id,
                ["dshVersion"] = ReadEntryDshVersion(_activeInstance),
                ["profile"] = _config.Profile,
                ["port"] = _config.Port,
                ["extraArgs"] = _config.ExtraArgs ?? "",
                ["autoOpen"] = _config.AutoOpen,
                ["favorite"] = _activeInstance.Favorite,
                ["createdAt"] = _activeInstance.CreatedAt,
                ["instanceDir"] = ResolveInstanceDir(_activeInstance),
                ["dshHome"] = _homeDir,
                ["workspace"] = _workspaceDir,
                ["exportedAt"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
            };
            File.WriteAllText(file, JsonSerializer.Serialize(info, new JsonSerializerOptions
            {
                WriteIndented = true,
                Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            }), new UTF8Encoding(false));
            if (ExportLogBox != null)
                ExportLogBox.Text += $"[完成] 已导出实例信息：{file}{System.Environment.NewLine}";
            AppendLog($"[导出] 实例信息 → {file}");
        }
        catch (Exception ex)
        {
            if (ExportLogBox != null)
                ExportLogBox.Text += $"[失败] 导出实例信息: {ex.Message}{System.Environment.NewLine}";
        }
    }

    private void OpenExports_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var dir = ResolveExportsDir();
            Directory.CreateDirectory(dir);
            OpenDir(dir);
        }
        catch (Exception ex)
        {
            AppendLog($"[警告] 打开导出目录失败: {ex.Message}");
        }
    }
}
