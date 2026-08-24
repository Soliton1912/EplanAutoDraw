namespace EplanAutoDraw.Engine;

public interface IWorkflowLogger
{
    void Info(string message);
    void Warn(string message);
    void Error(string message);
}

public sealed class ListWorkflowLogger : IWorkflowLogger
{
    public List<string> Lines { get; } = new();

    public void Info(string message) => Lines.Add($"[信息] {message}");

    public void Warn(string message) => Lines.Add($"[警告] {message}");

    public void Error(string message) => Lines.Add($"[错误] {message}");
}

public sealed class ConsoleWorkflowLogger : IWorkflowLogger
{
    public void Info(string message) => Console.WriteLine($"[信息] {message}");

    public void Warn(string message) => Console.WriteLine($"[警告] {message}");

    public void Error(string message) => Console.WriteLine($"[错误] {message}");
}
