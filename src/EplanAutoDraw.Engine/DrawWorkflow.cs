using EplanAutoDraw.Core.Models;
using EplanAutoDraw.Core.PageSyntax;
using EplanAutoDraw.Eplan;
using EplanAutoDraw.Excel.Config;
using System.Diagnostics;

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
            foreach (var page in PageSyntaxExpander.Expand(group.Page))
            {
                var cell = group.Slots.Count > 0 ? group.Slots[0].CellAddress : "";
                if (!IsValidStructureCode(page.HighLevelCode))
                {
                    issues.Add(new CheckIssue(
                        cell,
                        $"高层代号包含 EPLAN 不支持的字符：{page.HighLevelCode}",
                        IssueSeverity.Error));
                }

                if (!IsValidStructureCode(page.LocationCode))
                {
                    issues.Add(new CheckIssue(
                        cell,
                        $"位置代号包含 EPLAN 不支持的字符：{page.LocationCode}",
                        IssueSeverity.Error));
                }

                if (!page.PageName.Any(char.IsDigit))
                {
                    issues.Add(new CheckIssue(
                        cell,
                        $"页名必须包含数字：{page.PageName}",
                        IssueSeverity.Error));
                }
            }

            foreach (var samePosition in group.Slots
                         .GroupBy(slot => (slot.InsertX, slot.InsertY, slot.CoordinateMode))
                         .Where(g => g.Count() > 1))
            {
                var cell = samePosition.First().CellAddress;
                issues.Add(new CheckIssue(
                    cell,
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

    private static bool IsValidStructureCode(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        return value.All(ch => char.IsAsciiLetterOrDigit(ch) || ch == '_' || ch == '-');
    }

    public IReadOnlyList<CheckIssue> Preflight(
        DrawPlan plan,
        string projectPath,
        string? backupRoot = null,
        bool checkEplanProcess = true)
    {
        var issues = MacroCheck(plan).ToList();

        if (plan.Groups.Count == 0)
        {
            issues.Add(new CheckIssue("", "配置中没有可执行的页。", IssueSeverity.Error));
        }

        if (string.IsNullOrWhiteSpace(projectPath))
        {
            issues.Add(new CheckIssue("", "EPLAN 项目路径不能为空。", IssueSeverity.Error));
        }
        else if (!File.Exists(projectPath))
        {
            issues.Add(new CheckIssue("", $"EPLAN 项目文件不存在：{projectPath}", IssueSeverity.Error));
        }

        if (checkEplanProcess
            && (Process.GetProcessesByName("EPLAN").Length > 0
                || Process.GetProcessesByName("W3u").Length > 0))
        {
            issues.Add(new CheckIssue(
                "",
                "EPLAN 正在运行，请先关闭 EPLAN 后再执行。",
                IssueSeverity.Error));
        }

        if (backupRoot != null)
        {
            try
            {
                Directory.CreateDirectory(backupRoot);
            }
            catch (Exception ex)
            {
                issues.Add(new CheckIssue(
                    "",
                    $"备份目录不可写：{backupRoot}，{ex.Message}",
                    IssueSeverity.Error));
            }
        }

        return issues;
    }

    public ExecutionReport RunFull(
        DrawPlan plan,
        string projectPath,
        ExecutionOptions? options = null)
    {
        options ??= new ExecutionOptions();
        var report = new ExecutionReport
        {
            RunId = Guid.NewGuid().ToString("N"),
            ProjectPath = Path.GetFullPath(projectPath)
        };

        var preflight = Preflight(
            plan,
            projectPath,
            options.BackupRoot,
            checkEplanProcess: !options.SkipEplanProcessCheck);
        report.PreflightErrorCount = preflight.Count(issue => issue.Severity == IssueSeverity.Error);
        report.PreflightWarningCount = preflight.Count(issue => issue.Severity == IssueSeverity.Warning);
        foreach (var issue in preflight)
        {
            _log.Info($"{issue.Severity}：{issue.Message}");
            report.LogLines.Add($"{issue.Severity}：{issue.Message}");
        }

        if (report.PreflightErrorCount > 0)
        {
            report.Succeeded = false;
            return report;
        }

        var backupPath = report.BackupPath;
        if (options.BackupEnabled)
        {
            var backup = new ProjectBackupService().CreateBackup(projectPath, options.BackupRoot);
            report.BackupPath = backup.BackupPath;
            backupPath = backup.BackupPath;
            _log.Info($"项目备份完成：{backup.BackupPath}");
            report.LogLines.Add($"项目备份完成：{backup.BackupPath}");
        }

        var manifest = new ExecutionManifest
        {
            ConfigPath = plan.SourcePath,
            ConfigHash = ExecutionManifestStore.ComputeConfigHash(plan.SourcePath),
            ProjectPath = report.ProjectPath,
            BackupPath = backupPath,
            Marker = options.Marker
        };
        var manifestStore = new ExecutionManifestStore();
        manifestStore.Save(manifest);

        var groups = PageSyntaxExpander.ExpandGroups(plan.Groups).ToList();
        var allPages = groups.Select(group => group.Page).Distinct().ToList();

        try
        {
            _eplan.Connect(projectPath);
            var generatedExisting = new HashSet<string>(
                _eplan.FindGeneratedPages(options.Marker).Select(page => page.DisplayName),
                StringComparer.OrdinalIgnoreCase);

            if (options.CleanGeneratedPages)
            {
                var generatedPages = _eplan.FindGeneratedPages(options.Marker);
                report.CleanedPageCount = generatedPages.Count;
                _log.Info($"清理旧工具生成页：{generatedPages.Count} 页");
                report.LogLines.Add($"清理旧工具生成页：{generatedPages.Count} 页");
                _eplan.RemoveGeneratedPages(options.Marker);
            }
            else if (options.Resume)
            {
                var previous = manifestStore.LoadLatest(projectPath, plan.SourcePath);
                if (previous != null)
                {
                    manifest.CompletedPages.AddRange(previous.CompletedPages);
                    manifest.CompletedSlots.AddRange(previous.CompletedSlots);
                }
            }

            var completedPages = new HashSet<string>(
                manifest.CompletedPages,
                StringComparer.OrdinalIgnoreCase);
            var completedSlots = new HashSet<string>(
                manifest.CompletedSlots,
                StringComparer.OrdinalIgnoreCase);
            var skippedPages = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            var checkCount = 0;
            if (!options.AllowExistingPages)
            {
                foreach (var page in allPages)
                {
                    // EPLAN 单会话连续 API 操作约 8 次后会卡死（见 EPLAN排障手册 1.3），
                    // 页面存在性检查也按批次重连，避免清理阶段触发会话卡死。
                    if (checkCount > 0 && checkCount % options.BatchSize == 0)
                    {
                        _eplan.Disconnect();
                        _eplan.Connect(projectPath);
                        _log.Info("页面检查批次重连");
                        report.LogLines.Add("页面检查批次重连");
                    }

                    checkCount++;
                    if (_eplan.PageExists(page)
                        && !generatedExisting.Contains(page.DisplayName))
                    {
                        report.SkippedExistingPageCount++;
                        skippedPages.Add(page.DisplayName);
                        _log.Warn($"页面已存在且非本工具生成，已跳过：{page.DisplayName}");
                        report.LogLines.Add($"页面已存在且非本工具生成，已跳过：{page.DisplayName}");
                    }
                }
            }

            var pageCreateCount = 0;
            foreach (var page in allPages)
            {
                if (skippedPages.Contains(page.DisplayName))
                {
                    continue;
                }

                var pageSlots = groups
                    .Where(group => string.Equals(group.Page.DisplayName, page.DisplayName, StringComparison.OrdinalIgnoreCase))
                    .SelectMany(group => group.Slots)
                    .ToList();
                if (pageSlots.Count == 0)
                {
                    continue;
                }

                var hasPendingSlots = pageSlots
                    .Select((_, index) => $"{page.DisplayName}|{index}")
                    .Any(key => !completedSlots.Contains(key));
                if (completedPages.Contains(page.DisplayName) && !hasPendingSlots)
                {
                    continue;
                }

                // 建页阶段同样受 EPLAN 单会话约 8 次操作限制，按批次重连。
                if (pageCreateCount > 0 && pageCreateCount % options.BatchSize == 0)
                {
                    _eplan.Disconnect();
                    _eplan.Connect(projectPath);
                    _log.Info("建页批次重连");
                    report.LogLines.Add("建页批次重连");
                }

                pageCreateCount++;
                if (!_eplan.PageExists(page))
                {
                    _eplan.CreatePage(page);
                    report.CreatedPageCount++;
                    _log.Info($"生成页 {page.DisplayName}");
                    report.LogLines.Add($"生成页 {page.DisplayName}");
                }
                else
                {
                    _log.Info($"页面已存在，继续使用 {page.DisplayName}");
                    report.LogLines.Add($"页面已存在，继续使用 {page.DisplayName}");
                }
            }

            var count = 0;
            foreach (var group in groups)
            {
                var page = group.Page;
                if (skippedPages.Contains(page.DisplayName))
                {
                    continue;
                }

                for (var index = 0; index < group.Slots.Count; index++)
                {
                    var slot = group.Slots[index];
                    var slotKey = $"{page.DisplayName}|{index}";
                    if (completedSlots.Contains(slotKey))
                    {
                        continue;
                    }

                    if (count > 0 && count % options.BatchSize == 0)
                    {
                        _eplan.Disconnect();
                        _eplan.Connect(projectPath);
                        _log.Info($"插入宏批次重连 count={count}");
                        report.LogLines.Add($"插入宏批次重连 count={count}");
                    }

                    _eplan.InsertWindowMacro(page, slot);
                    count++;
                    report.InsertedMacroCount++;
                    _log.Info($"插入宏 {Path.GetFileName(slot.MacroPath)} 到 {page.DisplayName}");
                    report.LogLines.Add($"插入宏 {Path.GetFileName(slot.MacroPath)} 到 {page.DisplayName}");

                    if (slot.PlaceholderValues.Count > 0)
                    {
                        _eplan.ReplacePlaceholders(page, slot);
                        count++;
                        var values = string.Join(", ", slot.PlaceholderValues.Select(value => $"{value.Key}={value.Value}"));
                        _log.Info($"替换占位符 {values}");
                        report.LogLines.Add($"替换占位符 {values}");
                    }

                    manifest.CompletedSlots.Add(slotKey);
                    manifestStore.Save(manifest);
                }

                var allCompleted = true;
                for (var index = 0; index < group.Slots.Count; index++)
                {
                    if (!completedSlots.Contains($"{page.DisplayName}|{index}"))
                    {
                        allCompleted = false;
                        break;
                    }
                }

                if (allCompleted)
                {
                    manifest.CompletedPages.Add(page.DisplayName);
                }
                manifestStore.Save(manifest);
            }

            report.Succeeded = true;
            manifest.Status = "Success";
            manifestStore.Save(manifest);
            _log.Info($"完整出图完成：新建 {report.CreatedPageCount} 页，清理 {report.CleanedPageCount} 页，插入 {report.InsertedMacroCount} 个宏。");
            report.LogLines.Add($"完整出图完成：新建 {report.CreatedPageCount} 页，清理 {report.CleanedPageCount} 页，插入 {report.InsertedMacroCount} 个宏。");
        }
        catch (Exception ex)
        {
            report.Succeeded = false;
            report.FailedCount = 1;
            manifest.Status = "Failed";
            manifest.ErrorMessage = ex.Message;
            manifestStore.Save(manifest);
            _log.Error($"完整出图失败：{ex.Message}");
            report.LogLines.Add($"完整出图失败：{ex.Message}");
        }
        finally
        {
            try
            {
                _eplan.Disconnect();
            }
            catch
            {
            }
        }

        return report;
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
