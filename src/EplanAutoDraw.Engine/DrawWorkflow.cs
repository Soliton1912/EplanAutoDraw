using EplanAutoDraw.Core.Models;
using EplanAutoDraw.Core.PageSyntax;
using EplanAutoDraw.Eplan;
using EplanAutoDraw.Excel.Config;

namespace EplanAutoDraw.Engine;

public sealed class DrawWorkflow
{
    private readonly IEplanAdapter _eplan;
    private readonly IWorkflowLogger _log;

    public DrawWorkflow(IEplanAdapter eplan, IWorkflowLogger log)
    {
        _eplan = eplan;
        _log = log;
    }

    public DrawPlan Load(string path, string? macroRoot = null)
    {
        return ConfigParser.Parse(path, macroRoot);
    }

    public IReadOnlyList<CheckIssue> MacroCheck(DrawPlan plan)
    {
        var issues = new List<CheckIssue>();
        foreach (var group in plan.Groups)
        {
            foreach (var samePosition in group.Slots
                         .GroupBy(slot => (slot.InsertX, slot.InsertY, slot.CoordinateMode))
                         .Where(g => g.Count() > 1))
            {
                issues.Add(new CheckIssue(
                    "",
                    $"同页宏坐标重叠：X={samePosition.Key.InsertX}, Y={samePosition.Key.InsertY}",
                    IssueSeverity.Warning));
            }

            foreach (var slot in group.Slots)
            {
                if (!File.Exists(slot.MacroPath))
                {
                    issues.Add(new CheckIssue(
                        slot.CellAddress,
                        $"宏文件不存在：{slot.MacroPath}",
                        IssueSeverity.Error));
                }
            }
        }

        return issues;
    }

    public IReadOnlyList<PageKey> GeneratePages(DrawPlan plan, string? projectPath = null, int batchSize = 4)
    {
        var pages = PageSyntaxExpander.ExpandGroups(plan.Groups)
            .Select(group => group.Page)
            .Distinct()
            .ToList();

        for (var i = 0; i < pages.Count; i++)
        {
            if (i > 0 && i % batchSize == 0 && !string.IsNullOrWhiteSpace(projectPath))
            {
                _eplan.Disconnect();
                _eplan.Connect(projectPath!);
                _log.Info($"生成页批次重连 i={i}");
            }

            _eplan.CreatePage(pages[i]);
            _log.Info($"生成页 {pages[i].DisplayName}");
        }

        return pages;
    }

    public void Create(DrawPlan plan, string? projectPath = null, int batchSize = 4)
    {
        var groups = PageSyntaxExpander.ExpandGroups(plan.Groups);
        var count = 0;
        foreach (var group in groups)
        {
            foreach (var slot in group.Slots)
            {
                if (count > 0 && count % batchSize == 0 && !string.IsNullOrWhiteSpace(projectPath))
                {
                    _eplan.Disconnect();
                    _eplan.Connect(projectPath!);
                    _log.Info($"插入宏批次重连 count={count}");
                }

                _eplan.InsertWindowMacro(group.Page, slot);
                _log.Info($"插入宏 {Path.GetFileName(slot.MacroPath)} 到 {group.Page.DisplayName}");

                if (slot.PlaceholderValues.Count > 0)
                {
                    _eplan.ReplacePlaceholders(group.Page, slot);
                    var values = string.Join(", ", slot.PlaceholderValues.Select(v => $"{v.Key}={v.Value}"));
                    _log.Info($"替换占位符 {values}");
                }

                count++;
            }
        }
    }
}
