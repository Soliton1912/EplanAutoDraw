using System.Globalization;
using EplanAutoDraw.Core.Models;
using EplanAutoDraw.Excel.Xlsx;

namespace EplanAutoDraw.Excel.Config;

public sealed class ConfigParseException : Exception
{
    public ConfigParseException(string message) : base(message)
    {
    }
}

public static class ConfigParser
{
    public static DrawPlan Parse(string path, string? macroRoot = null)
    {
        var document = XlsxReader.Read(path);
        var sheet = document.Sheets.FirstOrDefault()
            ?? throw new ConfigParseException("xlsx 中没有工作表");

        var headerRow = FindHeaderRow(sheet)
            ?? throw new ConfigParseException("未找到表头行");
        var columns = BuildColumnMap(sheet, headerRow);
        var groups = FindMacroGroups(columns);

        var plan = new DrawPlan { SourcePath = path };
        var pages = new Dictionary<string, PageGroup>();

        for (var row = headerRow + 1; row < sheet.Rows.Count; row++)
        {
            var high = Get(sheet, row, columns, "高层代号");
            var location = Get(sheet, row, columns, "位置代号");
            var pageName = Get(sheet, row, columns, "页名");
            var pageType = Get(sheet, row, columns, "页类型");
            if (string.IsNullOrWhiteSpace(pageName))
            {
                continue;
            }

            var slots = new List<MacroSlot>();
            foreach (var group in groups)
            {
                var macroPath = Get(sheet, row, columns, $"宏路径{group}");
                if (string.IsNullOrWhiteSpace(macroPath))
                {
                    continue;
                }

                if (!Path.IsPathRooted(macroPath) && !string.IsNullOrWhiteSpace(macroRoot))
                {
                    var relativePath = macroPath;
                    macroPath = Path.Combine(macroRoot, relativePath);
                    if (!File.Exists(macroPath)
                        && relativePath.StartsWith(@"macros\", StringComparison.OrdinalIgnoreCase)
                        && !string.IsNullOrWhiteSpace(Path.GetDirectoryName(macroRoot)))
                    {
                        // 兼容旧模板：宏路径带 macros\ 前缀时，尝试从宏库目录的上一级拼接。
                        var parentRoot = Path.Combine(Path.GetDirectoryName(macroRoot)!, relativePath);
                        if (File.Exists(parentRoot))
                        {
                            macroPath = parentRoot;
                        }
                    }
                }

                var slot = new MacroSlot
                {
                    MacroPath = macroPath,
                    InsertX = ParseDouble(Get(sheet, row, columns, $"基准X{group}")),
                    InsertY = ParseDouble(Get(sheet, row, columns, $"基准Y{group}")),
                    CoordinateMode = ParseCoordinateMode(Get(sheet, row, columns, $"坐标模式{group}")),
                    IdentifierRule = ParseIdentifierRule(Get(sheet, row, columns, $"标识符规则{group}")),
                    CellAddress = ToCellAddress(row, columns[$"宏路径{group}"])
                };

                var placeholder = Get(sheet, row, columns, $"功能文本{group}");
                if (!string.IsNullOrWhiteSpace(placeholder))
                {
                    slot.PlaceholderValues.Add(new PlaceholderValue("?功能文本", placeholder));
                }

                slots.Add(slot);
            }

            if (slots.Count == 0)
            {
                continue;
            }

            var key = $"{high}\u0001{location}\u0001{pageName}\u0001{pageType}";
            if (!pages.TryGetValue(key, out var pageGroup))
            {
                pageGroup = new PageGroup
                {
                    Page = new PageKey(high, location, pageName, pageType)
                };
                pages.Add(key, pageGroup);
                plan.Groups.Add(pageGroup);
            }

            pageGroup.Slots.AddRange(slots);
        }

        return plan;
    }

    private static int? FindHeaderRow(XlsxSheet sheet)
    {
        for (var row = 0; row < sheet.Rows.Count; row++)
        {
            if (sheet.Rows[row].Any(cell => !string.IsNullOrWhiteSpace(cell?.Value)))
            {
                return row;
            }
        }

        return null;
    }

    private static Dictionary<string, int> BuildColumnMap(XlsxSheet sheet, int headerRow)
    {
        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        var headers = sheet.Rows[headerRow];
        for (var col = 0; col < headers.Count; col++)
        {
            var name = headers[col]?.Value?.Trim();
            if (!string.IsNullOrWhiteSpace(name) && !result.ContainsKey(name))
            {
                result.Add(name, col);
            }
        }

        return result;
    }

    private static List<int> FindMacroGroups(Dictionary<string, int> columns)
    {
        var result = new List<int>();
        foreach (var header in columns.Keys)
        {
            if (header.StartsWith("宏路径", StringComparison.Ordinal)
                && int.TryParse(header["宏路径".Length..], out var group)
                && !result.Contains(group))
            {
                result.Add(group);
            }
        }

        return result.OrderBy(x => x).ToList();
    }

    private static string Get(XlsxSheet sheet, int row, Dictionary<string, int> columns, string header)
    {
        if (!columns.TryGetValue(header, out var col))
        {
            return "";
        }

        return sheet.GetText(row, col)?.Trim() ?? "";
    }

    private static double ParseDouble(string? value)
    {
        return double.TryParse(value, NumberStyles.Any, CultureInfo.InvariantCulture, out var result)
            ? result
            : 0;
    }

    private static CoordinateMode ParseCoordinateMode(string? value)
    {
        if (value?.Contains("相对", StringComparison.Ordinal) == true
            || value?.StartsWith("Relative", StringComparison.OrdinalIgnoreCase) == true)
        {
            return CoordinateMode.Relative;
        }

        return CoordinateMode.Absolute;
    }

    private static IdentifierRule ParseIdentifierRule(string? value)
    {
        return int.TryParse(value, out var rule) && Enum.IsDefined(typeof(IdentifierRule), rule)
            ? (IdentifierRule)rule
            : IdentifierRule.Keep;
    }

    private static string ToCellAddress(int row, int col)
    {
        var column = "";
        var number = col + 1;
        while (number > 0)
        {
            number--;
            column = (char)('A' + number % 26) + column;
            number /= 26;
        }

        return column + (row + 1);
    }
}
