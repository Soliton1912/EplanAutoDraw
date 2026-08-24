using EplanAutoDraw.Core.Models;
using EplanAutoDraw.Excel.Xlsx;

namespace EplanAutoDraw.Excel.Config;

public static class ConfigErrorMarker
{
    public static void Mark(string path, IReadOnlyList<CheckIssue> issues)
    {
        var document = XlsxReader.Read(path);
        var sheet = document.Sheets[0];
        foreach (var issue in issues)
        {
            if (TryParseAddress(issue.CellAddress, out var row, out var col))
            {
                sheet.SetFill(row - 1, col - 1, "FFFFC7CE");
            }
        }

        XlsxWriter.Write(path, document);
    }

    private static bool TryParseAddress(string address, out int row, out int col)
    {
        row = 0;
        col = 0;
        if (string.IsNullOrWhiteSpace(address))
        {
            return false;
        }

        var split = 0;
        while (split < address.Length && char.IsLetter(address[split]))
        {
            split++;
        }

        if (split == 0 || split == address.Length
            || !int.TryParse(address[split..], out row))
        {
            return false;
        }

        var columnName = address[..split];
        foreach (var ch in columnName)
        {
            col = col * 26 + (ch - 'A' + 1);
        }

        col--;
        return true;
    }
}
