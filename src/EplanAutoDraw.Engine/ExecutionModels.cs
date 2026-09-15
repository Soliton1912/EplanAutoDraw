namespace EplanAutoDraw.Engine;

public sealed class ExecutionOptions
{
    public bool CleanGeneratedPages { get; set; } = true;
    public bool AllowExistingPages { get; set; }
    public bool BackupEnabled { get; set; } = true;
    public bool Resume { get; set; }
    public bool SkipEplanProcessCheck { get; set; }
    public string? BackupRoot { get; set; }
    public int BatchSize { get; set; } = 4;
    public string Marker { get; set; } = "EplanAutoDraw:v1";
}

public sealed class ExecutionReport
{
    public string RunId { get; set; } = "";
    public string ProjectPath { get; set; } = "";
    public string? BackupPath { get; set; }
    public int PreflightErrorCount { get; set; }
    public int PreflightWarningCount { get; set; }
    public int CleanedPageCount { get; set; }
    public int CreatedPageCount { get; set; }
    public int InsertedMacroCount { get; set; }
    public int SkippedExistingPageCount { get; set; }
    public int FailedCount { get; set; }
    public bool Succeeded { get; set; }
    public List<string> LogLines { get; } = new();
}

public sealed class ProjectBackupInfo
{
    public string ProjectPath { get; set; } = "";
    public string BackupPath { get; set; } = "";
    public string ElkFile { get; set; } = "";
    public string EdbDirectory { get; set; } = "";
    public DateTime CreatedAt { get; set; }
}
