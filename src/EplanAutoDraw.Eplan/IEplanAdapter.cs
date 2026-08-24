using EplanAutoDraw.Core.Models;

namespace EplanAutoDraw.Eplan;

public interface IEplanAdapter
{
    string Name { get; }
    bool IsAvailable { get; }
    void Connect(string projectPath);
    void CreatePage(PageKey page);
    void InsertWindowMacro(PageKey page, MacroSlot slot);
    void ReplacePlaceholders(PageKey page, MacroSlot slot);
    void Disconnect();
}
