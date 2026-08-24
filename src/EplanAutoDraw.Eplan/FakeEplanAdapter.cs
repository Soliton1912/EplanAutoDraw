using EplanAutoDraw.Core.Models;

namespace EplanAutoDraw.Eplan;

public sealed class FakeEplanAdapter : IEplanAdapter
{
    public List<string> Actions { get; } = new();

    public string Name => "模拟适配器";

    public bool IsAvailable => true;

    public void Connect(string projectPath)
    {
        Actions.Add($"Connect:{projectPath}");
    }

    public void CreatePage(PageKey page)
    {
        Actions.Add($"CreatePage:{page.DisplayName}");
    }

    public void InsertWindowMacro(PageKey page, MacroSlot slot)
    {
        Actions.Add($"InsertMacro:{page.DisplayName}:{slot.MacroPath}");
    }

    public void ReplacePlaceholders(PageKey page, MacroSlot slot)
    {
        var values = string.Join(",", slot.PlaceholderValues.Select(value => $"{value.Key}={value.Value}"));
        Actions.Add($"ReplacePlaceholders:{page.DisplayName}:{values}");
    }

    public void Disconnect()
    {
        Actions.Add("Disconnect");
    }
}
