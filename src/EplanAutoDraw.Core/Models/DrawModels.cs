namespace EplanAutoDraw.Core.Models;

public enum CoordinateMode
{
    Absolute,
    Relative
}

public enum IdentifierRule
{
    Keep = 0,
    AutoNumber = 1,
    QuestionMark = 2,
    Ask = 3
}

public sealed record PageKey(
    string HighLevelCode,
    string LocationCode,
    string PageName,
    string PageType = "1",
    bool Protection = false)
{
    public string DisplayName => $"{HighLevelCode}+{LocationCode}/{PageName}";
}

public sealed record PlaceholderValue(string Key, string Value);

public sealed class MacroSlot
{
    public required string MacroPath { get; init; }
    public double InsertX { get; init; }
    public double InsertY { get; init; }
    public CoordinateMode CoordinateMode { get; init; } = CoordinateMode.Absolute;
    public IdentifierRule IdentifierRule { get; init; } = IdentifierRule.Keep;
    public string CellAddress { get; init; } = "";
    public List<PlaceholderValue> PlaceholderValues { get; } = new();
}

public sealed class PageGroup
{
    public required PageKey Page { get; init; }
    public List<MacroSlot> Slots { get; } = new();
}

public sealed class DrawPlan
{
    public string SourcePath { get; set; } = "";
    public List<PageGroup> Groups { get; } = new();
}

public enum IssueSeverity
{
    Info,
    Warning,
    Error
}

public sealed record CheckIssue(
    string CellAddress,
    string Message,
    IssueSeverity Severity = IssueSeverity.Warning);
