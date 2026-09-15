using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace EplanAutoDraw.Engine;

public sealed class ExecutionManifest
{
    public string RunId { get; set; } = Guid.NewGuid().ToString("N");
    public string ConfigPath { get; set; } = "";
    public string ConfigHash { get; set; } = "";
    public string ProjectPath { get; set; } = "";
    public string? BackupPath { get; set; }
    public string Marker { get; set; } = "EplanAutoDraw:v1";
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public string Status { get; set; } = "InProgress";
    public List<string> CompletedPages { get; set; } = new();
    public List<string> CompletedSlots { get; set; } = new();
    public string? ErrorMessage { get; set; }
}

public sealed class ExecutionManifestStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public static string ManifestDirectory =>
        Path.Combine(ProjectBackupService.DefaultBackupRoot, "manifests");

    public static string ComputeConfigHash(string configPath)
    {
        using var stream = File.OpenRead(configPath);
        using var sha256 = SHA256.Create();
        var hash = sha256.ComputeHash(stream);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    public string Save(ExecutionManifest manifest)
    {
        Directory.CreateDirectory(ManifestDirectory);
        var path = Path.Combine(ManifestDirectory, manifest.RunId + ".json");
        File.WriteAllText(path, JsonSerializer.Serialize(manifest, JsonOptions));
        return path;
    }

    public ExecutionManifest? LoadLatest(string projectPath, string configPath)
    {
        if (!Directory.Exists(ManifestDirectory))
        {
            return null;
        }

        var configHash = ComputeConfigHash(configPath);
        return Directory.GetFiles(ManifestDirectory, "*.json")
            .Select(path => Load(path))
            .Where(manifest => manifest != null
                && string.Equals(manifest.ProjectPath, Path.GetFullPath(projectPath), StringComparison.OrdinalIgnoreCase)
                && string.Equals(manifest.ConfigHash, configHash, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(manifest => manifest!.CreatedAt)
            .FirstOrDefault();
    }

    private static ExecutionManifest? Load(string path)
    {
        try
        {
            return JsonSerializer.Deserialize<ExecutionManifest>(File.ReadAllText(path), JsonOptions);
        }
        catch
        {
            return null;
        }
    }
}
