using EplanAutoDraw.Excel.Xlsx;

namespace EplanAutoDraw.Excel.Config;

public static class ConfigTemplateWriter
{
    public static void Export(string path, int groupCount = 3)
    {
        var document = new XlsxDocument();
        var sheet = document.Sheets[0];
        sheet.Name = "配置";

        var headers = new List<string> { "高层代号", "位置代号", "页名", "页类型" };
        for (var group = 1; group <= groupCount; group++)
        {
            headers.Add($"宏路径{group}");
            headers.Add($"基准X{group}");
            headers.Add($"基准Y{group}");
            headers.Add($"坐标模式{group}");
            headers.Add($"标识符规则{group}");
            headers.Add($"功能文本{group}");
        }

        for (var col = 0; col < headers.Count; col++)
        {
            sheet.SetText(0, col, headers[col]);
        }

        WriteRow(sheet, 1, "PLC01", "G1", "1-2", "1", new Dictionary<int, string[]>
        {
            [1] = new[] { "示例窗口宏1.ema", "10", "20", "绝对", "1", "" }
        });

        WriteRow(sheet, 2, "PLC01", "G1", "3-4", "1", new Dictionary<int, string[]>
        {
            [1] = new[] { "示例窗口宏2.ema", "10", "20", "绝对", "1", "" }
        });

        WriteRow(sheet, 3, "F01", "L01-L03", "1,2", "1", new Dictionary<int, string[]>
        {
            [1] = new[] { "示例页宏.emp", "10", "20", "绝对", "0", "" }
        });

        XlsxWriter.Write(path, document);
    }

    private static void WriteRow(
        XlsxSheet sheet,
        int row,
        string high,
        string location,
        string pageName,
        string pageType,
        IReadOnlyDictionary<int, string[]> groups)
    {
        sheet.SetText(row, 0, high);
        sheet.SetText(row, 1, location);
        sheet.SetText(row, 2, pageName);
        sheet.SetText(row, 3, pageType);

        foreach (var pair in groups)
        {
            var col = 4 + (pair.Key - 1) * 6;
            sheet.SetText(row, col, pair.Value[0]);
            sheet.SetText(row, col + 1, pair.Value[1], numeric: true);
            sheet.SetText(row, col + 2, pair.Value[2], numeric: true);
            sheet.SetText(row, col + 3, pair.Value[3]);
            sheet.SetText(row, col + 4, pair.Value[4]);
            sheet.SetText(row, col + 5, pair.Value[5]);
        }
    }
}
