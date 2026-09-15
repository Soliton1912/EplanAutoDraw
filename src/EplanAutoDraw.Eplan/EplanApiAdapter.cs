using System.Diagnostics;
using System.Text;
using System.Text.Json;
using EplanAutoDraw.Core.Models;

namespace EplanAutoDraw.Eplan;

/// <summary>
/// 通过 .NET Framework 桥接进程调用 EPLAN API，避免 .NET 8 与 EPLAN 原生 API（2.9）的兼容问题。
/// </summary>
public sealed class EplanApiAdapter : IEplanAdapter
{
    private readonly object _bridgeLock = new();
    private Process? _process;
    private StreamReader? _reader;
    private StreamWriter? _writer;
    private string? _projectPath;
    private int _nextId = 1;

    public string Name => "EPLAN Electric P8 2.9（.NET Framework 桥接）";

    public bool IsAvailable => File.Exists(LocateBridge());

    public void Connect(string projectPath)
    {
        if (string.IsNullOrWhiteSpace(projectPath))
        {
            throw new EplanAdapterException("EPLAN 项目路径不能为空。");
        }

        var fullPath = Path.GetFullPath(projectPath);
        if (!File.Exists(fullPath))
        {
            throw new EplanAdapterException($"EPLAN 项目文件不存在：{fullPath}");
        }

        if (string.Equals(_projectPath, fullPath, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        Disconnect();
        Send("Connect", projectPath: fullPath);
        _projectPath = fullPath;
    }

    public void CreatePage(PageKey page)
    {
        Send("CreatePage", page: ToPage(page));
    }

    public bool PageExists(PageKey page)
    {
        var response = Send("PageExists", page: ToPage(page));
        return response.Value;
    }

    public IReadOnlyList<PageKey> FindGeneratedPages(string marker)
    {
        var response = Send("FindGeneratedPages", value: marker);
        return (response.Pages ?? new List<BridgePage>())
            .Select(FromPage)
            .ToList();
    }

    public void RemoveGeneratedPages(string marker)
    {
        Send("RemoveGeneratedPages", value: marker);
    }

    public void InsertWindowMacro(PageKey page, MacroSlot slot)
    {
        Send("InsertWindowMacro", page: ToPage(page), slot: ToSlot(slot));
    }

    public void ReplacePlaceholders(PageKey page, MacroSlot slot)
    {
        Send("ReplacePlaceholders", page: ToPage(page), slot: ToSlot(slot));
    }

    public void RemoveTestPages()
    {
        Send("RemoveTestPages");
    }

    public void Disconnect()
    {
        lock (_bridgeLock)
        {
            var projectPath = _projectPath;
            if (_process is { HasExited: false })
            {
                try
                {
                    var request = new BridgeRequest
                    {
                        Id = _nextId++,
                        Method = "Disconnect"
                    };
                    _writer!.WriteLine(JsonSerializer.Serialize(request));
                    _writer.Flush();
                }
                catch
                {
                    // 桥接进程可能已经退出，忽略清理异常。
                }

                try
                {
                    _writer?.Close();
                }
                catch
                {
                }

                if (!_process.WaitForExit(5000))
                {
                    try
                    {
                        _process.Kill();
                    }
                    catch
                    {
                    }
                }

                try
                {
                    _process.WaitForExit();
                }
                catch
                {
                }

                _process.Dispose();
            }

            CleanupProjectLocks(projectPath);
            _process = null;
            _reader = null;
            _writer = null;
            _projectPath = null;
        }
    }

    private BridgeResponse Send(
        string method,
        string? projectPath = null,
        BridgePage? page = null,
        BridgeSlot? slot = null,
        string? value = null)
    {
        lock (_bridgeLock)
        {
            EnsureBridge();

            var request = new BridgeRequest
            {
                Id = _nextId++,
                Method = method,
                ProjectPath = projectPath,
                Page = page,
                Slot = slot,
                Value = value
            };

            _writer!.WriteLine(JsonSerializer.Serialize(request));
            _writer.Flush();

            var readTask = _reader!.ReadLineAsync();
            if (!readTask.Wait(TimeSpan.FromSeconds(300)))
            {
                KillBridgeAndCleanup();
                throw new EplanAdapterException("EPLAN 操作超时，已强制断开并释放项目锁。");
            }

            var line = readTask.Result;
            if (line is null)
            {
                CleanupProjectLocks(_projectPath);
                throw new EplanAdapterException("EPLAN 桥接进程已退出，未收到响应。");
            }

            var response = JsonSerializer.Deserialize<BridgeResponse>(line);
            if (response is null)
            {
                throw new EplanAdapterException("无法解析 EPLAN 桥接响应。");
            }
            if (!response.Ok)
            {
                var error = response.Error ?? "EPLAN 桥接执行失败。";
                if (error.Contains("无效的页名", StringComparison.OrdinalIgnoreCase)
                    || error.Contains("InvalidPageName", StringComparison.OrdinalIgnoreCase))
                {
                    throw new EplanAdapterException(
                        "EPLAN 拒绝创建页：结构代号包含 EPLAN 不支持的字符（如中文“柜1”），请改用字母数字，例如 G1、CAB1。详细错误："
                        + error);
                }

                throw new EplanAdapterException(error);
            }

            return response;
        }
    }

    private void EnsureBridge()
    {
        if (_process is { HasExited: false })
        {
            return;
        }

        var bridgePath = LocateBridge();
        if (!File.Exists(bridgePath))
        {
            throw new EplanAdapterException($"找不到 EPLAN 桥接程序：{bridgePath}");
        }

        KillLeftoverBridgeProcesses();

        var startInfo = new ProcessStartInfo(bridgePath)
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            Arguments = " --parent " + Environment.ProcessId
        };
        var utf8NoBom = new UTF8Encoding(false);
        startInfo.StandardOutputEncoding = utf8NoBom;
        startInfo.StandardInputEncoding = utf8NoBom;

        _process = Process.Start(startInfo)
            ?? throw new EplanAdapterException("无法启动 EPLAN 桥接进程。");
        _reader = _process.StandardOutput;
        _writer = _process.StandardInput;
    }

    private static string LocateBridge()
    {
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "EplanAutoDraw.Bridge.exe"),
            Path.Combine(
                Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..")),
                "src",
                "EplanAutoDraw.Bridge",
                "bin-new",
                "EplanAutoDraw.Bridge.exe"),
            @"D:\EplanAutoDraw\src\EplanAutoDraw.Bridge\bin-new\EplanAutoDraw.Bridge.exe"
        };

        foreach (var candidate in candidates)
        {
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return candidates[0];
    }

    private void KillBridgeAndCleanup()
    {
        var process = _process;
        if (process is not null)
        {
            try
            {
                process.Kill();
            }
            catch
            {
            }

            try
            {
                if (!process.WaitForExit(5000))
                {
                    ForceKillProcess(process.Id);
                }
            }
            catch
            {
            }

            try
            {
                process.Dispose();
            }
            catch
            {
            }
        }

        CleanupProjectLocks(_projectPath);
        _process = null;
        _reader = null;
        _writer = null;
        _projectPath = null;
    }

    private static void KillLeftoverBridgeProcesses()
    {
        foreach (var process in Process.GetProcessesByName("EplanAutoDraw.Bridge"))
        {
            try
            {
                process.Kill();
                if (!process.WaitForExit(5000))
                {
                    ForceKillProcess(process.Id);
                }
            }
            catch
            {
            }
            finally
            {
                try
                {
                    process.Dispose();
                }
                catch
                {
                }
            }
        }
    }

    private static void ForceKillProcess(int pid)
    {
        try
        {
            using var killer = new Process
            {
                StartInfo = new ProcessStartInfo("taskkill.exe", $"/F /PID {pid}")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true
                }
            };
            killer.Start();
            killer.WaitForExit(5000);
        }
        catch
        {
        }
    }

    private static void CleanupProjectLocks(string? projectPath)
    {
        if (string.IsNullOrWhiteSpace(projectPath))
        {
            return;
        }

        if (Process.GetProcessesByName("EPLAN").Length > 0
            || Process.GetProcessesByName("W3u").Length > 0)
        {
            return;
        }

        var directory = Path.GetDirectoryName(projectPath) ?? "";
        var edbPath = Path.Combine(directory, Path.GetFileNameWithoutExtension(projectPath) + ".edb");
        if (!Directory.Exists(edbPath))
        {
            return;
        }

        foreach (var lockFile in Directory.GetFiles(edbPath, "*.lck", SearchOption.AllDirectories))
        {
            try
            {
                File.Delete(lockFile);
            }
            catch
            {
                // 删除失败不阻塞断开流程。
            }
        }
    }

    private static BridgePage ToPage(PageKey page)
    {
        return new BridgePage
        {
            HighLevelCode = page.HighLevelCode,
            LocationCode = page.LocationCode,
            PageName = page.PageName,
            PageType = page.PageType
        };
    }

    private static PageKey FromPage(BridgePage page)
    {
        return new PageKey(
            page.HighLevelCode,
            page.LocationCode,
            page.PageName,
            page.PageType);
    }

    private static BridgeSlot ToSlot(MacroSlot slot)
    {
        return new BridgeSlot
        {
            MacroPath = slot.MacroPath,
            InsertX = slot.InsertX,
            InsertY = slot.InsertY,
            CoordinateMode = slot.CoordinateMode.ToString(),
            PlaceholderValues = slot.PlaceholderValues
                .Select(value => new BridgePlaceholder { Key = value.Key, Value = value.Value })
                .ToList()
        };
    }

    private sealed class BridgeRequest
    {
        public int Id { get; set; }
        public string Method { get; set; } = "";
        public string? ProjectPath { get; set; }
        public BridgePage? Page { get; set; }
        public BridgeSlot? Slot { get; set; }
        public string? Value { get; set; }
    }

    private sealed class BridgePage
    {
        public string HighLevelCode { get; set; } = "";
        public string LocationCode { get; set; } = "";
        public string PageName { get; set; } = "";
        public string PageType { get; set; } = "";
    }

    private sealed class BridgeSlot
    {
        public string MacroPath { get; set; } = "";
        public double InsertX { get; set; }
        public double InsertY { get; set; }
        public string CoordinateMode { get; set; } = "";
        public List<BridgePlaceholder> PlaceholderValues { get; set; } = new();
    }

    private sealed class BridgePlaceholder
    {
        public string Key { get; set; } = "";
        public string Value { get; set; } = "";
    }

    private sealed class BridgeResponse
    {
        public int Id { get; set; }
        public bool Ok { get; set; }
        public bool Value { get; set; }
        public string? Message { get; set; }
        public string? Error { get; set; }
        public List<BridgePage>? Pages { get; set; }
    }
}
