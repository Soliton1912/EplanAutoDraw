namespace EplanAutoDraw.Excel.Xlsx;

public sealed class XlsxCell
{
    public string? Value { get; set; }
    public string? FillColor { get; set; }
    public bool IsNumeric { get; set; }
}

public sealed class XlsxSheet
{
    public string Name { get; set; } = "Sheet1";
    public List<List<XlsxCell?>> Rows { get; } = new();

    public string? GetText(int row, int col)
    {
        if (row < 0 || row >= Rows.Count)
        {
            return null;
        }

        var cells = Rows[row];
        if (col < 0 || col >= cells.Count)
        {
            return null;
        }

        return cells[col]?.Value;
    }

    public void SetText(int row, int col, string value, bool numeric = false)
    {
        var cell = GetOrCreateCell(row, col);
        cell.Value = value;
        cell.IsNumeric = numeric;
    }

    public void SetFill(int row, int col, string color)
    {
        var cell = GetOrCreateCell(row, col);
        cell.FillColor = color;
    }

    public int MaxColumnCount => Rows.Count == 0 ? 0 : Rows.Max(r => r.Count);

    private XlsxCell GetOrCreateCell(int row, int col)
    {
        while (Rows.Count <= row)
        {
            Rows.Add(new List<XlsxCell?>());
        }

        var cells = Rows[row];
        while (cells.Count <= col)
        {
            cells.Add(null);
        }

        return cells[col] ??= new XlsxCell();
    }
}

public sealed class XlsxDocument
{
    public List<XlsxSheet> Sheets { get; } = new() { new XlsxSheet() };
}
