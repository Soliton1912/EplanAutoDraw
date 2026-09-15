using System.Text.Json;

namespace EplanAutoDraw.Engine;

public sealed class ProjectBackupService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public static string DefaultBackupRoot => @"D:\EplanAutoDraw\backups";

    public ProjectBackupInfo CreateBackup(string projectPath, string? backupRoot = null)
    {
        if (string.IsNullOrWhiteSpace(projectPath))
        {
            throw new InvalidOperationException("EPLAN 项目路径不能为空。");
        }

        var fullPath = Path.GetFullPath(projectPath);
        if (!File.Exists(fullPath))
        {
            throw new InvalidOperationException($"EPLAN 项目文件不存在：{fullPath}");
        }

        var edbPath = Path.Combine(
            Path.GetDirectoryName(fullPath) ?? "",
            Path.GetFileNameWithoutExtension(fullPath) + ".edb");
        if (!Directory.Exists(edbPath))
        {
            throw new InvalidOperationException($"EPLAN 项目数据库目录不存在：{edbPath}");
        }

        var root = string.IsNullOrWhiteSpace(backupRoot)
            ? DefaultBackupRoot
            : Path.GetFullPath(backupRoot);
        var projectName = Path.GetFileNameWithoutExtension(fullPath);
        var timestamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
        var backupPath = Path.Combine(root, projectName, timestamp);
        Directory.CreateDirectory(backupPath);

        var elkTarget = Path.Combine(backupPath, Path.GetFileName(fullPath));
        File.Copy(fullPath, elkTarget, overwrite: true);

        var edbTarget = Path.Combine(backupPath, Path.GetFileName(edbPath));
        CopyDirectory(edbPath, edbTarget);

        var info = new ProjectBackupInfo
        {
            ProjectPath = fullPath,
            BackupPath = backupPath,
            ElkFile = elkTarget,
            EdbDirectory = edbTarget,
            CreatedAt = DateTime.Now
        };
        File.WriteAllText(
            Path.Combine(backupPath, "backup-info.json"),
            JsonSerializer.Serialize(info, JsonOptions));

        Prune(root, projectName, keepCount: 10);
        return info;
    }

    public void Restore(ProjectBackupInfo info)
    {
        if (!File.Exists(info.ElkFile))
        {
            throw new InvalidOperationException($"备份中的项目文件不存在：{info.ElkFile}");
        }

        if (!Directory.Exists(info.EdbDirectory))
        {
            throw new InvalidOperationException($"备份中的项目数据库不存在：{info.EdbDirectory}");
        }

        var targetElk = info.ProjectPath;
        var targetEdb = Path.Combine(
            Path.GetDirectoryName(targetElk) ?? "",
            Path.GetFileNameWithoutExtension(targetElk) + ".edb");

        if (Directory.Exists(targetEdb))
        {
            DeleteDirectoryIfUnder(Path.GetDirectoryName(targetElk) ?? "", targetEdb);
        }

        File.Copy(info.ElkFile, targetElk, overwrite: true);
        CopyDirectory(info.EdbDirectory, targetEdb);
    }

    private static void Prune(string root, string projectName, int keepCount)
    {
        var projectRoot = Path.Combine(root, projectName);
        if (!Directory.Exists(projectRoot))
        {
            return;
        }

        var backups = Directory.GetDirectories(projectRoot)
            .OrderByDescending(path => path)
            .ToList();
        foreach (var path in backups.Skip(keepCount))
        {
            DeleteDirectoryIfUnder(root, path);
        }
    }

    private static void CopyDirectory(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (var file in Directory.GetFiles(source))
        {
            File.Copy(file, Path.Combine(target, Path.GetFileName(file)), overwrite: true);
        }

        foreach (var directory in Directory.GetDirectories(source))
        {
            CopyDirectory(directory, Path.Combine(target, Path.GetFileName(directory)));
        }
    }

    private static void DeleteDirectoryIfUnder(string parent, string target)
    {
        var resolvedParent = Path.GetFullPath(parent);
        var resolvedTarget = Path.GetFullPath(target);
        if (!resolvedTarget.StartsWith(resolvedParent, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"拒绝删除备份目录之外的内容：{resolvedTarget}");
        }

        Directory.Delete(resolvedTarget, recursive: true);
    }
}
