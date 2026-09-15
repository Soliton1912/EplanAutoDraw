using EplanAutoDraw.Core.Models;

namespace EplanAutoDraw.Eplan;

public interface IEplanAdapter
{
    string Name { get; }
    bool IsAvailable { get; }
    void Connect(string projectPath);
    void CreatePage(PageKey page);
    bool PageExists(PageKey page);
    IReadOnlyList<PageKey> FindGeneratedPages(string marker);
    void RemoveGeneratedPages(string marker);
    void InsertWindowMacro(PageKey page, MacroSlot slot);
    void ReplacePlaceholders(PageKey page, MacroSlot slot);
    void Disconnect();
}
