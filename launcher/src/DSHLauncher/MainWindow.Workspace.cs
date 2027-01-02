using System.IO;
using System.Text;
using System.Text.Json.Nodes;

namespace DSHLauncher;

public partial class MainWindow
{
    /// <summary>每个实例一份 DSH 启动覆盖配置：把 DSH 首次使用创建的默认工作区限制在实例自己的 workspace 目录下。</summary>
    private string EnsureWorkspacePatchFile()
    {
        var patchDir = Path.Combine(_launcherDir, "patches");
        Directory.CreateDirectory(patchDir);
        var instanceId = _activeInstance?.Id ?? "default";
        var safeId = string.Concat(instanceId.Select(ch => char.IsLetterOrDigit(ch) || ch == '-' || ch == '_' ? ch : '_'));
        var file = Path.Combine(patchDir, $"workspace-{safeId}.yml");
        var documentsDirectory = _workspaceDir.Replace("'", "''");
        var sb = new StringBuilder();
        sb.AppendLine("# DSH Launcher 生成：将本实例的 DSH 默认工作区隔离到 <workspace>\\deepseek-harness\\default-workspace");
        sb.AppendLine("- id: workspace-controller");
        sb.AppendLine("  name: \"@deepseek-ai/dsh-api-workspace-controller\"");
        sb.AppendLine("  config:");
        sb.AppendLine($"    documentsDirectory: '{documentsDirectory}'");
        File.WriteAllText(file, sb.ToString(), new UTF8Encoding(false));
        return file;
    }

    /// <summary>旧版启动器运行过的实例：默认工作区注册在系统“文档”下，启动前改到本实例的隔离目录（仅在 DSH 未运行时调用）。</summary>
    private void MigrateLegacyDefaultWorkspace()
    {
        try
        {
            var storage = Path.Combine(_homeDir, "storages", "workspace.json");
            if (!File.Exists(storage)) return;
            var legacy = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "deepseek-harness", "default-workspace");
            var isolated = Path.Combine(_workspaceDir, "deepseek-harness", "default-workspace");
            if (PathsEqual(legacy, isolated)) return;
            if (JsonNode.Parse(File.ReadAllText(storage, Encoding.UTF8)) is not JsonObject root) return;
            var wsId = root["global"]?["defaultWorkspaceId"]?.GetValue<string>();
            if (string.IsNullOrEmpty(wsId)) return;
            var ws = root["tables"]?["workspaces"]?[wsId] as JsonObject;
            var envId = ws?["defaultEnvironmentId"]?.GetValue<string>();
            if (string.IsNullOrEmpty(envId)) return;
            var env = root["tables"]?["environments"]?[envId] as JsonObject;
            if (env?["resources"] is not JsonArray resources) return;
            var changed = false;
            foreach (var node in resources)
            {
                if (node is not JsonObject resource) continue;
                var path = resource["path"]?.GetValue<string>();
                if (string.IsNullOrEmpty(path) || !PathsEqual(path, legacy)) continue;
                resource["path"] = isolated;
                changed = true;
            }
            if (!changed) return;
            Directory.CreateDirectory(isolated);
            File.WriteAllText(storage, root.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
            AppendLog($"[工作区] 已把默认工作区迁移到实例目录：{isolated}");
            WriteLogFile("launcher", $"[工作区] 已把默认工作区迁移到实例目录：{isolated}");
        }
        catch (Exception ex)
        {
            AppendLog($"[警告] 迁移默认工作区失败: {ex.Message}");
            WriteLogFile("launcher", $"[警告] 迁移默认工作区失败: {ex.Message}");
        }
    }

    private static bool PathsEqual(string a, string b)
    {
        try
        {
            return string.Equals(Path.GetFullPath(a).TrimEnd('\\', '/'), Path.GetFullPath(b).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }
}
