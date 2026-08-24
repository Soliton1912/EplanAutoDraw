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
