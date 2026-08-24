using System.Globalization;
using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace EplanAutoDraw.Excel.Xlsx;

public static partial class XlsxReader
{
    private static readonly XNamespace Main =
        "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    public static XlsxDocument Read(string path)
    {
        using var stream = File.OpenRead(path);
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read);

        var sharedStrings = ReadSharedStrings(zip.GetEntry("xl/sharedStrings.xml"));
        var sheetEntry = zip.GetEntry("xl/worksheets/sheet1.xml")
            ?? zip.Entries.FirstOrDefault(entry =>
                entry.FullName.StartsWith("xl/worksheets/", StringComparison.OrdinalIgnoreCase)
                && entry.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidDataException("xlsx 中未找到工作表");

        var document = new XlsxDocument();
        document.Sheets[0] = ReadSheet(sheetEntry, sharedStrings);
        return document;
    }

    private static List<string> ReadSharedStrings(ZipArchiveEntry? entry)
    {
        if (entry is null)
        {
            return new List<string>();
        }

        using var stream = entry.Open();
        var root = XDocument.Load(stream).Root!;
        return root
            .Elements(Main + "si")
            .Select(si => string.Concat(si.Descendants(Main + "t").Select(t => t.Value)))
            .ToList();
    }

    private static XlsxSheet ReadSheet(ZipArchiveEntry entry, List<string> sharedStrings)
    {
        using var stream = entry.Open();
        var root = XDocument.Load(stream).Root!;
        var sheet = new XlsxSheet();

        var rowIndex = 0;
        foreach (var rowElement in root.Descendants(Main + "row"))
        {
            var rowNumber = (string?)rowElement.Attribute("r");
            if (int.TryParse(rowNumber, out var parsedRow))
            {
                rowIndex = parsedRow - 1;
            }

            foreach (var cellElement in rowElement.Elements(Main + "c"))
            {
                var reference = (string?)cellElement.Attribute("r") ?? "";
                var match = CellRefRegex().Match(reference);
                if (!match.Success)
                {
                    continue;
                }

                var colIndex = ColumnNameToIndex(match.Groups["col"].Value);
                var type = (string?)cellElement.Attribute("t");
                var rawValue = cellElement.Element(Main + "v")?.Value;
                if (type == "inlineStr")
                {
                    rawValue = cellElement.Element(Main + "is")?.Element(Main + "t")?.Value;
                }
                else if (type == "s" && int.TryParse(rawValue, out var sharedIndex)
                         && sharedIndex >= 0 && sharedIndex < sharedStrings.Count)
                {
                    rawValue = sharedStrings[sharedIndex];
                }

                if (rawValue is null)
                {
                    continue;
                }

                var isNumeric = type != "s"
                    && type != "inlineStr"
                    && double.TryParse(rawValue, NumberStyles.Any, CultureInfo.InvariantCulture, out _);
                sheet.SetText(rowIndex, colIndex, rawValue, isNumeric);
            }

            rowIndex++;
        }

        return sheet;
    }

    private static int ColumnNameToIndex(string name)
    {
        var result = 0;
        foreach (var ch in name)
        {
            result = result * 26 + (ch - 'A' + 1);
        }

        return result - 1;
    }

    [GeneratedRegex(@"^(?<col>[A-Z]+)(?<row>\d+)$")]
    private static partial Regex CellRefRegex();
}
