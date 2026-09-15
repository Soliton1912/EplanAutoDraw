using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using Eplan.EplApi.Base;
using Eplan.EplApi.DataModel;
using Eplan.EplApi.DataModel.Graphics;
using Eplan.EplApi.DataModel.MasterData;
using Eplan.EplApi.HEServices;
using Eplan.EplApi.System;

namespace EplanAutoDraw.Bridge
{
    internal static class Program
    {
        private static readonly string ApiBin =
            Environment.GetEnvironmentVariable("EPLAN_BIN_DIR") ??
            @"D:\Eplan\Program Files\EPLAN\Platform\2.9.4\Bin";
        private static readonly string ProductBin =
            Environment.GetEnvironmentVariable("EPLAN_VARIANT_BIN_DIR") ??
            @"D:\Eplan\Program Files\EPLAN\Electric P8\2.9.4\Bin";
        private const string GeneratedPageMarker = "EplanAutoDraw:v1";

        private static Dictionary<string, object> Pages;
        private static object _app;
        private static object _project;
        private static string _projectPath;
        private static string _projectEdbPath;
        private static DateTime _lastActivity = DateTime.UtcNow;

        [STAThread]
        private static void Main(string[] args)
        {
            Log("bridge started");
            Console.OutputEncoding = Encoding.UTF8;
            Environment.CurrentDirectory = ApiBin;
            Environment.SetEnvironmentVariable("PATH", ApiBin + ";" + ProductBin + ";" + Environment.GetEnvironmentVariable("PATH"));
            AppDomain.CurrentDomain.AssemblyResolve += ResolveEplanAssembly;
            Pages = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);

            var parentId = GetParentProcessId(args);
            if (parentId > 0)
            {
                var watcher = new Thread(() =>
                {
                    try
                    {
                        using (var parent = Process.GetProcessById(parentId))
                        {
                            parent.WaitForExit();
                        }
                    }
                    catch
                    {
                    }

                    TerminateSelf();
                });
                watcher.IsBackground = true;
                watcher.Start();
            }

            var watchdog = new Thread(() =>
            {
                while (true)
                {
                    Thread.Sleep(5000);
                    if ((DateTime.UtcNow - _lastActivity).TotalSeconds > 300)
                    {
                        Log("watchdog timeout, terminating");
                        TerminateSelf();
                    }
                }
            });
            watchdog.IsBackground = true;
            watchdog.Start();

            var serializer = new JavaScriptSerializer();
            string line;
            while ((line = Console.ReadLine()) != null)
            {
                if (string.IsNullOrWhiteSpace(line))
                {
                    continue;
                }

                line = line.TrimStart('\uFEFF');
                _lastActivity = DateTime.UtcNow;
                Log("request: " + line);
                BridgeResponse response;
                try
                {
                    var request = serializer.Deserialize<BridgeRequest>(line);
                    response = Handle(request);
                }
                catch (Exception ex)
                {
                    Log("parse error: " + ex);
                    response = new BridgeResponse { Id = -1, Ok = false, Error = ex.ToString() };
                }

                Console.WriteLine(serializer.Serialize(response));
                Console.Out.Flush();
                _lastActivity = DateTime.UtcNow;
                Log("response: " + serializer.Serialize(response));
            }

            Cleanup();
        }

        private static BridgeResponse Handle(BridgeRequest request)
        {
            try
            {
                switch (request.Method)
                {
                    case "Ping":
                        return Ok(request.Id, "pong");
                    case "Connect":
                        return Ok(request.Id, Connect(request.ProjectPath));
                    case "CreateProject":
                        return Ok(request.Id, CreateProject(request.ProjectPath, request.Value));
                    case "CreatePage":
                        FindOrCreatePage(request.Page);
                        return Ok(request.Id, "page created");
                    case "PageExists":
                        return Ok(request.Id, "page exists", PageExists(request.Page));
                    case "FindGeneratedPages":
                        return Ok(request.Id, "generated pages found", FindGeneratedPages(request.Value));
                    case "RemoveGeneratedPages":
                        RemoveGeneratedPages(request.Value);
                        return Ok(request.Id, "generated pages removed");
                    case "InsertWindowMacro":
                        InsertWindowMacro(request.Page, request.Slot);
                        return Ok(request.Id, "macro inserted");
                    case "ReplacePlaceholders":
                        ReplacePlaceholders(request.Page, request.Slot);
                        return Ok(request.Id, "placeholders replaced");
                    case "RemoveTestPages":
                        RemoveTestPages();
                        return Ok(request.Id, "test pages removed");
                    case "Disconnect":
                        Cleanup();
                        return Ok(request.Id, "disconnected");
                    default:
                        return Error(request.Id, "unknown method: " + request.Method);
                }
            }
            catch (Exception ex)
            {
                return Error(request.Id, ex.ToString());
            }
        }

        private static string Connect(string projectPath)
        {
            Log("connect begin: " + projectPath);
            if (string.IsNullOrWhiteSpace(projectPath))
            {
                throw new InvalidOperationException("EPLAN project path is empty.");
            }

            var fullPath = Path.GetFullPath(projectPath);
            if (!File.Exists(fullPath))
            {
                throw new FileNotFoundException("EPLAN project file not found: " + fullPath);
            }

            if (_project != null && ((Project)_project).IsOpen && string.Equals(_projectPath, fullPath, StringComparison.OrdinalIgnoreCase))
            {
                return "already connected";
            }

            if (Process.GetProcessesByName("EPLAN").Length > 0 || Process.GetProcessesByName("W3u").Length > 0)
            {
                throw new InvalidOperationException("EPLAN is already running. Close EPLAN first.");
            }

            Cleanup();

            _app = new EplApplication
            {
                EplanBinFolder = ProductBin,
                QuietMode = EplApplication.QuietModes.ShowNoDialogs
            };
            Log("init begin");
            ((EplApplication)_app).Init("");
            Log("init ok");

            using (new LockingStep())
            {
                Log("open begin");
                _project = new ProjectManager().OpenProject(fullPath, ProjectManager.OpenMode.Standard, true);
                Log("open ok");
            }

            _projectPath = fullPath;
            _projectEdbPath = System.IO.Path.Combine(
                System.IO.Path.GetDirectoryName(fullPath) ?? string.Empty,
                System.IO.Path.GetFileNameWithoutExtension(fullPath) + ".edb");
            Pages.Clear();
            Log("connect ok");
            return "connected";
        }

        private static string CreateProject(string projectLinkPath, string templatePath)
        {
            Log("create project begin: " + projectLinkPath);
            if (_project != null && ((Project)_project).IsOpen)
            {
                throw new InvalidOperationException("project already open");
            }

            if (Process.GetProcessesByName("EPLAN").Length > 0 || Process.GetProcessesByName("W3u").Length > 0)
            {
                throw new InvalidOperationException("EPLAN is already running. Close EPLAN first.");
            }

            if (string.IsNullOrWhiteSpace(templatePath) || !File.Exists(templatePath))
            {
                throw new FileNotFoundException("EPLAN project template not found: " + templatePath);
            }

            Cleanup();

            _app = new EplApplication
            {
                EplanBinFolder = ProductBin,
                QuietMode = EplApplication.QuietModes.ShowNoDialogs
            };
            Log("init begin");
            ((EplApplication)_app).Init("");
            Log("init ok");

            using (new LockingStep())
            {
                Log("create begin");
                var project = new ProjectManager().CreateProject(projectLinkPath, templatePath);
                _project = project;
                _projectPath = projectLinkPath;
                Log("create ok");
            }

            return "created";
        }

        private static void InsertWindowMacro(PageDto pageDto, SlotDto slot)
        {
            var page = FindOrCreatePage(pageDto);

            if (string.IsNullOrWhiteSpace(slot.MacroPath))
            {
                throw new InvalidOperationException("Macro path is empty.");
            }

            if (!File.Exists(slot.MacroPath))
            {
                throw new FileNotFoundException("Macro file not found: " + slot.MacroPath);
            }

            var point = new PointD(slot.InsertX, slot.InsertY);
            var moveKind = string.Equals(slot.CoordinateMode, "Relative", StringComparison.OrdinalIgnoreCase)
                ? Insert.MoveKind.Relative
                : Insert.MoveKind.Absolute;

            var insert = new Insert();
            try
            {
                if (string.Equals(Path.GetExtension(slot.MacroPath), ".emp", StringComparison.OrdinalIgnoreCase))
                {
                    insert.PageMacro(slot.MacroPath, page, (Project)_project, false, PageMacro.Enums.NumerationMode.Ignore);
                }
                else
                {
                    insert.WindowMacro(
                        slot.MacroPath,
                        WindowMacro.Enums.RepresentationType.Graphics,
                        0,
                        page,
                        point,
                        moveKind,
                        WindowMacro.Enums.NumerationMode.Ignore);
                }
            }
            finally
            {
                insert.Dispose();
            }
        }

        private static void ReplacePlaceholders(PageDto pageDto, SlotDto slot)
        {
            var page = FindOrCreatePage(pageDto);
            Log("replace begin: " + page.IdentifyingName);

            foreach (var placeholderValue in slot.PlaceholderValues)
            {
                var expected = (placeholderValue.Key ?? string.Empty).TrimStart('?').Trim();
                Log("replace value: " + expected + " -> " + placeholderValue.Value);

                foreach (var placement in page.AllGraphicalPlacements)
                {
                    var placeholder = placement as PlaceHolder;
                    if (placeholder == null)
                    {
                        continue;
                    }

                    foreach (var variable in placeholder.VariableNames)
                    {
                        if (string.IsNullOrEmpty(variable))
                        {
                            continue;
                        }

                        var normalized = variable.TrimStart('?').Trim();
                        if (!string.Equals(normalized, expected, StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        Log("set placeholder: " + variable);
                        placeholder.set_Value(variable, string.Empty, placeholderValue.Value);
                        Log("set placeholder ok: " + variable);
                    }
                }
            }

            Log("replace done");
        }

        private static Page FindOrCreatePage(PageDto pageDto)
        {
            EnsureConnected();

            var displayName = pageDto.HighLevelCode + "+" + pageDto.LocationCode + "/" + pageDto.PageName;
            object cachedObject;
            if (Pages.TryGetValue(displayName, out cachedObject))
            {
                return (Page)cachedObject;
            }

            var documentType = MapPageType(pageDto.PageType);
            var pageNumber = ParsePageNumber(pageDto.PageName);

            Log("find page begin: " + displayName);
            foreach (var existing in ((Project)_project).Pages)
            {
                var parts = existing.NameParts;
                var existingPlant = parts.DESIGNATION_PLANT.ToString();
                var existingLocation = parts.DESIGNATION_LOCATION.ToString();
                int existingNumber;

                if (string.Equals(existingPlant, pageDto.HighLevelCode, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(existingLocation, pageDto.LocationCode, StringComparison.OrdinalIgnoreCase)
                    && int.TryParse(parts.PAGE_COUNTER.ToString(), out existingNumber)
                    && existingNumber == pageNumber
                    && existing.PageType == documentType)
                {
                    Pages[displayName] = existing;
                    Log("page found: " + displayName);
                    return existing;
                }
            }

            Log("page create begin: " + displayName);
            var properties = new PagePropertyList
            {
                DESIGNATION_PLANT = pageDto.HighLevelCode,
                DESIGNATION_LOCATION = pageDto.LocationCode,
                PAGE_COUNTER = pageNumber
            };

            var created = new Page((Project)_project, documentType, properties);
            Log("page create ok: " + displayName);
            SetGeneratedMarker(created);
            Pages[displayName] = created;
            return created;
        }

        private static bool PageExists(PageDto pageDto)
        {
            EnsureConnected();
            return FindPage(pageDto) != null;
        }

        private static Page FindPage(PageDto pageDto)
        {
            var documentType = MapPageType(pageDto.PageType);
            var pageNumber = ParsePageNumber(pageDto.PageName);

            foreach (var existing in ((Project)_project).Pages)
            {
                var parts = existing.NameParts;
                var existingPlant = parts.DESIGNATION_PLANT.ToString();
                var existingLocation = parts.DESIGNATION_LOCATION.ToString();
                int existingNumber;

                if (string.Equals(existingPlant, pageDto.HighLevelCode, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(existingLocation, pageDto.LocationCode, StringComparison.OrdinalIgnoreCase)
                    && int.TryParse(parts.PAGE_COUNTER.ToString(), out existingNumber)
                    && existingNumber == pageNumber
                    && existing.PageType == documentType)
                {
                    return existing;
                }
            }

            return null;
        }

        private static List<PageDto> FindGeneratedPages(string marker)
        {
            EnsureConnected();
            if (string.IsNullOrWhiteSpace(marker))
            {
                marker = GeneratedPageMarker;
            }

            return ((Project)_project).Pages
                .Where(page => GetGeneratedMarker(page).IndexOf(marker, StringComparison.OrdinalIgnoreCase) >= 0)
                .Select(PageToDto)
                .ToList();
        }

        private static void RemoveGeneratedPages(string marker)
        {
            EnsureConnected();
            if (string.IsNullOrWhiteSpace(marker))
            {
                marker = GeneratedPageMarker;
            }

            var pagesToRemove = ((Project)_project).Pages
                .Where(page => GetGeneratedMarker(page).IndexOf(marker, StringComparison.OrdinalIgnoreCase) >= 0)
                .ToList();

            foreach (var page in pagesToRemove)
            {
                Log("remove generated page: " + page.IdentifyingName);
                page.Remove();
            }
        }

#pragma warning disable 618
        private static void SetGeneratedMarker(Page page)
        {
            try
            {
                var marker = new MultiLangString();
                marker.SetAsString(GeneratedPageMarker);
                page.Properties.PAGE_CUSTOM_SUPPLEMENTARYFIELD01.Set(marker);
            }
            catch (Exception ex)
            {
                Log("set generated marker failed: " + ex.Message);
            }
        }

        private static string GetGeneratedMarker(Page page)
        {
            try
            {
                var value = page.Properties.PAGE_CUSTOM_SUPPLEMENTARYFIELD01;
                return value == null ? "" : value.ToMultiLangString().GetAsString();
            }
            catch
            {
                return "";
            }
        }
#pragma warning restore 618

        private static PageDto PageToDto(Page page)
        {
            var parts = page.NameParts;
            return new PageDto
            {
                HighLevelCode = parts.DESIGNATION_PLANT.ToString(),
                LocationCode = parts.DESIGNATION_LOCATION.ToString(),
                PageName = parts.PAGE_COUNTER.ToString(),
                PageType = MapPageTypeToCode(page.PageType)
            };
        }

        private static void EnsureConnected()
        {
            if (_project == null || !((Project)_project).IsOpen)
            {
                throw new InvalidOperationException("EPLAN project is not connected.");
            }
        }

        private static void RemoveTestPages()
        {
            EnsureConnected();

            var project = (Project)_project;
            var pagesToRemove = project.Pages
                .Where(page =>
                {
                    var plant = page.NameParts.DESIGNATION_PLANT.ToString();
                    return string.Equals(plant, "AUTOCHECK", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(plant, "PLC01", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(plant, "F01", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(plant, "QTEST", StringComparison.OrdinalIgnoreCase);
                })
                .ToList();

            foreach (var page in pagesToRemove)
            {
                page.Remove();
            }
        }

        private static void Cleanup()
        {
            Log("cleanup begin");
            try
            {
                if (_project != null)
                {
                    ((Project)_project).Close();
                }
            }
            catch
            {
            }

            _project = null;
            _projectPath = null;
            Pages.Clear();

            try
            {
                if (_app != null)
                {
                    ((EplApplication)_app).Exit();
                    DeleteProjectLocks();
                }
            }
            catch
            {
            }

            _app = null;
            _projectEdbPath = null;
            Log("cleanup done");
        }

        private static int ParsePageNumber(string pageName)
        {
            var digits = new string(pageName.Where(char.IsDigit).ToArray());
            int number;
            if (string.IsNullOrEmpty(digits) || !int.TryParse(digits, out number))
            {
                throw new InvalidOperationException("Page name must be numeric: " + pageName);
            }

            return number;
        }

        private static DocumentTypeManager.DocumentType MapPageType(string pageType)
        {
            switch ((pageType ?? string.Empty).Trim())
            {
                case "2":
                    return DocumentTypeManager.DocumentType.CircuitSingleLine;
                case "3":
                    return DocumentTypeManager.DocumentType.Overview;
                case "4":
                    return DocumentTypeManager.DocumentType.CableLayout;
                case "5":
                    return DocumentTypeManager.DocumentType.TerminalDiagram;
                case "6":
                    return DocumentTypeManager.DocumentType.PanelLayout;
                case "7":
                    return DocumentTypeManager.DocumentType.DeviceList;
                case "8":
                    return DocumentTypeManager.DocumentType.TableOfContents;
                case "11":
                    return DocumentTypeManager.DocumentType.TitlePage;
                default:
                    return DocumentTypeManager.DocumentType.Circuit;
            }
        }

        private static string MapPageTypeToCode(DocumentTypeManager.DocumentType documentType)
        {
            switch (documentType)
            {
                case DocumentTypeManager.DocumentType.CircuitSingleLine:
                    return "2";
                case DocumentTypeManager.DocumentType.Overview:
                    return "3";
                case DocumentTypeManager.DocumentType.CableLayout:
                    return "4";
                case DocumentTypeManager.DocumentType.TerminalDiagram:
                    return "5";
                case DocumentTypeManager.DocumentType.PanelLayout:
                    return "6";
                case DocumentTypeManager.DocumentType.DeviceList:
                    return "7";
                case DocumentTypeManager.DocumentType.TableOfContents:
                    return "8";
                case DocumentTypeManager.DocumentType.TitlePage:
                    return "11";
                default:
                    return "1";
            }
        }

        private static System.Reflection.Assembly ResolveEplanAssembly(object sender, ResolveEventArgs args)
        {
            var name = new System.Reflection.AssemblyName(args.Name).Name;
            string[] directories = { ApiBin, ProductBin, AppDomain.CurrentDomain.BaseDirectory };
            foreach (var directory in directories)
            {
                var path = System.IO.Path.Combine(directory, name + ".dll");
                if (System.IO.File.Exists(path))
                {
                    return System.Reflection.Assembly.LoadFrom(path);
                }
            }

            return null;
        }

        private static BridgeResponse Ok(int id, string message)
        {
            return new BridgeResponse { Id = id, Ok = true, Message = message };
        }

        private static BridgeResponse Ok(int id, string message, bool value)
        {
            return new BridgeResponse { Id = id, Ok = true, Message = message, Value = value };
        }

        private static BridgeResponse Ok(int id, string message, List<PageDto> pages)
        {
            return new BridgeResponse { Id = id, Ok = true, Message = message, Pages = pages };
        }

        private static BridgeResponse Error(int id, string error)
        {
            return new BridgeResponse { Id = id, Ok = false, Error = error };
        }

        private static void Log(string message)
        {
            var path = @"D:\EplanAutoDraw\work\bridge-debug.log";
            try
            {
                File.AppendAllText(path, DateTime.Now.ToString("HH:mm:ss.fff") + " " + message + Environment.NewLine);
            }
            catch
            {
            }

            try
            {
                Console.Error.WriteLine(message);
            }
            catch
            {
            }
        }

        private static void DeleteProjectLocks()
        {
            if (string.IsNullOrEmpty(_projectEdbPath) || !System.IO.Directory.Exists(_projectEdbPath))
            {
                return;
            }

            try
            {
                foreach (var file in System.IO.Directory.GetFiles(
                             _projectEdbPath,
                             "*.lck",
                             System.IO.SearchOption.AllDirectories))
                {
                    System.IO.File.Delete(file);
                }
            }
            catch
            {
            }
        }

        private static int GetParentProcessId(string[] args)
        {
            for (var i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], "--parent", StringComparison.OrdinalIgnoreCase))
                {
                    int pid;
                    if (int.TryParse(args[i + 1], out pid))
                    {
                        return pid;
                    }
                }
            }

            return 0;
        }

        private static void TerminateSelf()
        {
            try
            {
                Process.GetCurrentProcess().Kill();
            }
            catch
            {
                Environment.FailFast("watchdog terminate failed");
            }
        }
    }

    internal static class NativeMethods
    {
        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        internal static extern IntPtr GetCurrentProcess();

        [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
        internal static extern bool TerminateProcess(IntPtr hProcess, uint uExitCode);
    }

    internal sealed class BridgeRequest
    {
        public int Id { get; set; }
        public string Method { get; set; }
        public string ProjectPath { get; set; }
        public PageDto Page { get; set; }
        public SlotDto Slot { get; set; }
        public string Value { get; set; }
    }

    internal sealed class PageDto
    {
        public string HighLevelCode { get; set; }
        public string LocationCode { get; set; }
        public string PageName { get; set; }
        public string PageType { get; set; }
    }

    internal sealed class SlotDto
    {
        public string MacroPath { get; set; }
        public double InsertX { get; set; }
        public double InsertY { get; set; }
        public string CoordinateMode { get; set; }
        public List<PlaceholderDto> PlaceholderValues { get; set; }
    }

    internal sealed class PlaceholderDto
    {
        public string Key { get; set; }
        public string Value { get; set; }
    }

    internal sealed class BridgeResponse
    {
        public int Id { get; set; }
        public bool Ok { get; set; }
        public bool Value { get; set; }
        public string Message { get; set; }
        public string Error { get; set; }
        public List<PageDto> Pages { get; set; }
    }
}
