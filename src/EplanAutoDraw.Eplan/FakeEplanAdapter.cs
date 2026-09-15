using EplanAutoDraw.Core.Models;

namespace EplanAutoDraw.Eplan;

public sealed class FakeEplanAdapter : IEplanAdapter
{
    public List<string> Actions { get; } = new();
    public HashSet<PageKey> CreatedPages { get; } = new();
    public HashSet<PageKey> GeneratedPages { get; } = new();

    public string Name => "模拟适配器";

    public bool IsAvailable => true;

    public void Connect(string projectPath)
    {
        Actions.Add($"Connect:{projectPath}");
    }

    public void CreatePage(PageKey page)
    {
        Actions.Add($"CreatePage:{page.DisplayName}");
        CreatedPages.Add(page);
        GeneratedPages.Add(page);
    }

    public bool PageExists(PageKey page)
    {
        return CreatedPages.Contains(page);
    }

    public IReadOnlyList<PageKey> FindGeneratedPages(string marker)
    {
        Actions.Add($"FindGeneratedPages:{marker}");
        return GeneratedPages.ToList();
    }

    public void RemoveGeneratedPages(string marker)
    {
        Actions.Add($"RemoveGeneratedPages:{marker}");
        foreach (var page in GeneratedPages)
        {
            CreatedPages.Remove(page);
        }
        GeneratedPages.Clear();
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
