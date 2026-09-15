using EplanAutoDraw.Core.Models;
using EplanAutoDraw.Core.PageSyntax;
using EplanAutoDraw.Engine;
using EplanAutoDraw.Eplan;
using EplanAutoDraw.Excel.Config;

var failures = new List<string>();
var tempDir = Path.Combine(Path.GetTempPath(), "EplanAutoDraw.SelfCheck");
Directory.CreateDirectory(tempDir);

try
{
    var templatePath = Path.Combine(tempDir, "sample.xlsx");
    ConfigTemplateWriter.Export(templatePath, groupCount: 3);
    var plan = ConfigParser.Parse(templatePath, macroRoot: tempDir);
    if (plan.Groups.Count == 0)
    {
        failures.Add("模板解析未生成任何分组");
    }
    if (plan.Groups.Sum(group => group.Slots.Count) < 2)
    {
        failures.Add("模板解析宏槽数量不足");
    }

    var combined = PageSyntaxExpander.Expand(new PageKey("F01", "L01-L03", "1,2", "1"));
    if (combined.Count != 6)
    {
        failures.Add($"页语法组合应生成 6 页，实际 {combined.Count}");
    }

    var continuous = PageSyntaxExpander.Expand(new PageKey("", "", "1-4", "1"));
    if (continuous.Count != 4 || continuous[3].PageName != "4")
    {
        failures.Add("1-4 页名展开失败");
    }

    var fake = new FakeEplanAdapter();
    var logger = new ListWorkflowLogger();
    var workflow = new DrawWorkflow(fake, logger);
    var macroPath = Path.Combine(tempDir, "demo.ema");
    File.WriteAllText(macroPath, "");

    var manualPlan = new DrawPlan();
    var group = new PageGroup { Page = new PageKey("PLC01", "柜1", "1", "1") };
    group.Slots.Add(new MacroSlot
    {
        MacroPath = macroPath,
        InsertX = 10,
        InsertY = 20,
        CoordinateMode = CoordinateMode.Absolute,
        IdentifierRule = IdentifierRule.AutoNumber,
        PlaceholderValues = { new PlaceholderValue("?功能文本", "测试") }
    });
    manualPlan.Groups.Add(group);

    var pages = workflow.GeneratePages(manualPlan);
    workflow.Create(manualPlan);
    if (pages.Count != 1)
    {
        failures.Add("生成页数量不正确");
    }
    if (!fake.Actions.Any(action => action.StartsWith("CreatePage", StringComparison.Ordinal)))
    {
        failures.Add("未调用 CreatePage");
    }
    if (!fake.Actions.Any(action => action.StartsWith("InsertMacro", StringComparison.Ordinal)))
    {
        failures.Add("未调用 InsertMacro");
    }
    if (!fake.Actions.Any(action => action.StartsWith("ReplacePlaceholders", StringComparison.Ordinal)))
    {
        failures.Add("未调用 ReplacePlaceholders");
    }

    var backupRoot = Path.Combine(tempDir, "backups");
    Directory.CreateDirectory(backupRoot);
    var projectRoot = Path.Combine(tempDir, "ProjectA");
    Directory.CreateDirectory(projectRoot);
    var elkPath = Path.Combine(projectRoot, "ProjectA.elk");
    File.WriteAllText(elkPath, "elk");
    var edbPath = Path.Combine(projectRoot, "ProjectA.edb");
    Directory.CreateDirectory(edbPath);
    File.WriteAllText(Path.Combine(edbPath, "data.bin"), "original");

    var backupService = new ProjectBackupService();
    var backupInfo = backupService.CreateBackup(elkPath, backupRoot);
    if (!File.Exists(backupInfo.ElkFile) || !Directory.Exists(backupInfo.EdbDirectory))
    {
        failures.Add("文件级备份未生成完整备份");
    }

    File.WriteAllText(Path.Combine(edbPath, "data.bin"), "changed");
    backupService.Restore(backupInfo);
    if (File.ReadAllText(Path.Combine(edbPath, "data.bin")) != "original")
    {
        failures.Add("文件级备份恢复失败");
    }

    var safePlan = new DrawPlan { SourcePath = templatePath };
    var safeGroup = new PageGroup { Page = new PageKey("SAFE", "G1", "1", "1") };
    safeGroup.Slots.Add(new MacroSlot
    {
        MacroPath = macroPath,
        InsertX = 1,
        InsertY = 1,
        CoordinateMode = CoordinateMode.Absolute
    });
    safePlan.Groups.Add(safeGroup);

    var safeFake = new FakeEplanAdapter();
    var safeWorkflow = new DrawWorkflow(safeFake, new ListWorkflowLogger());
    var firstReport = safeWorkflow.RunFull(
        safePlan,
        elkPath,
        new ExecutionOptions { BackupRoot = backupRoot, SkipEplanProcessCheck = true });
    if (!firstReport.Succeeded)
    {
        failures.Add("完整出图首次执行失败");
    }

    var secondReport = safeWorkflow.RunFull(
        safePlan,
        elkPath,
        new ExecutionOptions { BackupRoot = backupRoot, SkipEplanProcessCheck = true });
    if (!secondReport.Succeeded)
    {
        failures.Add("完整出图重复执行失败");
    }

    if (secondReport.CleanedPageCount < 1)
    {
        failures.Add("重复执行未清理旧工具生成页");
    }

    if (firstReport.InsertedMacroCount != 1 || secondReport.InsertedMacroCount != 1)
    {
        failures.Add("完整出图插入宏数量不正确");
    }

    var badReport = safeWorkflow.RunFull(
        safePlan,
        Path.Combine(tempDir, "missing.elk"),
        new ExecutionOptions { BackupEnabled = false, SkipEplanProcessCheck = true });
    if (badReport.PreflightErrorCount == 0 || badReport.Succeeded)
    {
        failures.Add("预检未拦截不存在的 EPLAN 项目");
    }

    var invalidPlan = new DrawPlan();
    var invalidGroup = new PageGroup { Page = new PageKey("柜1", "G1", "1", "1") };
    invalidGroup.Slots.Add(new MacroSlot { MacroPath = macroPath });
    invalidPlan.Groups.Add(invalidGroup);
    if (!safeWorkflow.MacroCheck(invalidPlan).Any(issue => issue.Severity == IssueSeverity.Error))
    {
        failures.Add("结构代号非法字符校验未生效");
    }
}
catch (Exception ex)
{
    failures.Add($"异常：{ex}");
}

if (failures.Count == 0)
{
    Console.WriteLine("SELF CHECK PASS");
    Console.WriteLine($"模板：{Path.Combine(tempDir, "sample.xlsx")}");
    return 0;
}

foreach (var failure in failures)
{
    Console.WriteLine("FAIL: " + failure);
}

return 1;
