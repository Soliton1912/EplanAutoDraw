using System.IO.Compression;
using System.Text;
using System.Xml.Linq;

namespace EplanAutoDraw.Excel.Xlsx;

public static class XlsxWriter
{
    private static readonly XNamespace Main =
        "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    private static readonly XNamespace Rel =
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    private static readonly XNamespace PkgRel =
        "http://schemas.openxmlformats.org/package/2006/relationships";

    private static readonly XNamespace ContentTypesNs =
        "http://schemas.openxmlformats.org/package/2006/content-types";

    public static void Write(string path, XlsxDocument document)
    {
        using var stream = File.Create(path);
        using var zip = new ZipArchive(stream, ZipArchiveMode.Create);
        var sharedStrings = CollectSharedStrings(document);

        AddEntry(zip, "[Content_Types].xml", BuildContentTypes(document));
        AddEntry(zip, "_rels/.rels", BuildRootRelationships());
        AddEntry(zip, "xl/workbook.xml", BuildWorkbook(document));
        AddEntry(zip, "xl/_rels/workbook.xml.rels", BuildWorkbookRelationships(document));
        AddEntry(zip, "xl/styles.xml", BuildStyles());
        AddEntry(zip, "xl/sharedStrings.xml", BuildSharedStrings(sharedStrings));

        for (var i = 0; i < document.Sheets.Count; i++)
        {
            AddEntry(zip, $"xl/worksheets/sheet{i + 1}.xml", BuildSheet(document.Sheets[i], sharedStrings));
        }
    }

    private static void AddEntry(ZipArchive zip, string name, XDocument content)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        using var stream = entry.Open();
        using var writer = new StreamWriter(stream, new UTF8Encoding(false));
        content.Save(writer);
    }

    private static XDocument BuildContentTypes(XlsxDocument document)
    {
        var root = new XElement(ContentTypesNs + "Types",
            new XElement(ContentTypesNs + "Default",
                new XAttribute("Extension", "rels"),
                new XAttribute("ContentType", "application/vnd.openxmlformats-package.relationships+xml")),
            new XElement(ContentTypesNs + "Default",
                new XAttribute("Extension", "xml"),
                new XAttribute("ContentType", "application/xml")),
            new XElement(ContentTypesNs + "Override",
                new XAttribute("PartName", "/xl/workbook.xml"),
                new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml")));

        for (var i = 0; i < document.Sheets.Count; i++)
        {
            root.Add(new XElement(ContentTypesNs + "Override",
                new XAttribute("PartName", $"/xl/worksheets/sheet{i + 1}.xml"),
                new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml")));
        }

        root.Add(
            new XElement(ContentTypesNs + "Override",
                new XAttribute("PartName", "/xl/styles.xml"),
                new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml")),
            new XElement(ContentTypesNs + "Override",
                new XAttribute("PartName", "/xl/sharedStrings.xml"),
                new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.sharedStrings+xml")));

        return Wrap(root);
    }

    private static XDocument BuildRootRelationships()
    {
        var root = new XElement(PkgRel + "Relationships",
            new XElement(PkgRel + "Relationship",
                new XAttribute("Id", "rId1"),
                new XAttribute("Type", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument"),
                new XAttribute("Target", "xl/workbook.xml")));

        return Wrap(root);
    }

    private static XDocument BuildWorkbook(XlsxDocument document)
    {
        var sheets = document.Sheets
            .Select((sheet, index) => new XElement(Main + "sheet",
                new XAttribute("name", sheet.Name),
                new XAttribute("sheetId", index + 1),
                new XAttribute(Rel + "id", $"rId{index + 1}")));

        var root = new XElement(Main + "workbook",
            new XElement(Main + "bookViews",
                new XElement(Main + "workbookView", new XAttribute("activeTab", "0"))),
            new XElement(Main + "sheets", sheets));

        return Wrap(root);
    }

    private static XDocument BuildWorkbookRelationships(XlsxDocument document)
    {
        var root = new XElement(PkgRel + "Relationships");
        for (var i = 0; i < document.Sheets.Count; i++)
        {
            root.Add(new XElement(PkgRel + "Relationship",
                new XAttribute("Id", $"rId{i + 1}"),
                new XAttribute("Type", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet"),
                new XAttribute("Target", $"worksheets/sheet{i + 1}.xml")));
        }

        var styleId = $"rId{document.Sheets.Count + 1}";
        var sharedId = $"rId{document.Sheets.Count + 2}";
        root.Add(
            new XElement(PkgRel + "Relationship",
                new XAttribute("Id", styleId),
                new XAttribute("Type", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles"),
                new XAttribute("Target", "styles.xml")),
            new XElement(PkgRel + "Relationship",
                new XAttribute("Id", sharedId),
                new XAttribute("Type", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/sharedStrings"),
                new XAttribute("Target", "sharedStrings.xml")));

        return Wrap(root);
    }

    private static XDocument BuildStyles()
    {
        var root = new XElement(Main + "styleSheet",
            new XElement(Main + "fonts",
                new XElement(Main + "font",
                    new XElement(Main + "sz", new XAttribute("val", "11")),
                    new XElement(Main + "name", new XAttribute("val", "Calibri")))),
            new XElement(Main + "fills",
                new XElement(Main + "fill",
                    new XElement(Main + "patternFill", new XAttribute("patternType", "none"))),
                new XElement(Main + "fill",
                    new XElement(Main + "patternFill",
                        new XAttribute("patternType", "solid"),
                        new XElement(Main + "fgColor", new XAttribute("rgb", "FFFFC7CE")),
                        new XElement(Main + "bgColor", new XAttribute("indexed", "64"))))),
            new XElement(Main + "borders",
                new XElement(Main + "border")),
            new XElement(Main + "cellStyleXfs",
                new XElement(Main + "xf",
                    new XAttribute("numFmtId", "0"),
                    new XAttribute("fontId", "0"),
                    new XAttribute("fillId", "0"),
                    new XAttribute("borderId", "0"))),
            new XElement(Main + "cellXfs",
                new XElement(Main + "xf",
                    new XAttribute("numFmtId", "0"),
                    new XAttribute("fontId", "0"),
                    new XAttribute("fillId", "0"),
                    new XAttribute("borderId", "0"),
                    new XAttribute("xfId", "0")),
                new XElement(Main + "xf",
                    new XAttribute("numFmtId", "0"),
                    new XAttribute("fontId", "0"),
                    new XAttribute("fillId", "1"),
                    new XAttribute("borderId", "0"),
                    new XAttribute("xfId", "0"),
                    new XAttribute("applyFill", "1"))),
            new XElement(Main + "cellStyles",
                new XElement(Main + "cellStyle",
                    new XAttribute("name", "Normal"),
                    new XAttribute("xfId", "0"),
                    new XAttribute("builtinId", "0"))));

        return Wrap(root);
    }

    private static Dictionary<string, int> CollectSharedStrings(XlsxDocument document)
    {
        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var sheet in document.Sheets)
        {
            foreach (var row in sheet.Rows)
            {
                foreach (var cell in row)
                {
                    if (cell is { Value: not null, IsNumeric: false })
                    {
                        result.TryAdd(cell.Value, result.Count);
                    }
                }
            }
        }

        return result;
    }

    private static XDocument BuildSharedStrings(Dictionary<string, int> sharedStrings)
    {
        var root = new XElement(Main + "sst",
            new XAttribute("count", sharedStrings.Count),
            new XAttribute("uniqueCount", sharedStrings.Count));

        foreach (var value in sharedStrings.OrderBy(pair => pair.Value).Select(pair => pair.Key))
        {
            root.Add(new XElement(Main + "si",
                new XElement(Main + "t", value)));
        }

        return Wrap(root);
    }

    private static XDocument BuildSheet(XlsxSheet sheet, Dictionary<string, int> sharedStrings)
    {
        var sheetData = new XElement(Main + "sheetData");
        for (var rowIndex = 0; rowIndex < sheet.Rows.Count; rowIndex++)
        {
            var cells = sheet.Rows[rowIndex];
            if (cells.All(cell => cell is null))
            {
                continue;
            }

            var row = new XElement(Main + "row", new XAttribute("r", rowIndex + 1));
            for (var colIndex = 0; colIndex < cells.Count; colIndex++)
            {
                var cell = cells[colIndex];
                if (cell?.Value is null)
                {
                    continue;
                }

                var element = new XElement(Main + "c",
                    new XAttribute("r", CellReference(rowIndex, colIndex)));
                if (!string.IsNullOrEmpty(cell.FillColor))
                {
                    element.Add(new XAttribute("s", "1"));
                }

                if (cell.IsNumeric)
                {
                    element.Add(new XElement(Main + "v", cell.Value));
                }
                else
                {
                    element.Add(new XAttribute("t", "s"),
                        new XElement(Main + "v", sharedStrings[cell.Value]));
                }

                row.Add(element);
            }

            sheetData.Add(row);
        }

        var root = new XElement(Main + "worksheet",
            new XElement(Main + "dimension",
                new XAttribute("ref", $"A1:{CellReference(Math.Max(0, sheet.Rows.Count - 1), Math.Max(0, sheet.MaxColumnCount - 1))}")),
            new XElement(Main + "sheetViews",
                new XElement(Main + "sheetView", new XAttribute("workbookViewId", "0"))),
            new XElement(Main + "sheetFormatPr", new XAttribute("defaultRowHeight", "15")),
            sheetData);

        return Wrap(root);
    }

    private static string CellReference(int row, int col)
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

    private static XDocument Wrap(XElement root)
    {
        return new XDocument(new XDeclaration("1.0", "UTF-8", "yes"), root);
    }
}
