using ClosedXML.Excel;

namespace ToolTrace.UnitTests.Spreadsheets;

/// <summary>Excel files as companies have them, built in memory.</summary>
internal static class Workbooks
{
    /// <summary>One sheet with these rows, the first one in row 1.</summary>
    public static byte[] Of(params object?[][] rows) => With("Liste", sheet => Fill(sheet, rows));

    /// <summary>One sheet that <paramref name="build"/> fills.</summary>
    public static byte[] With(string name, Action<IXLWorksheet> build) => WithSheets((name, build));

    public static byte[] WithSheets(params (string Name, Action<IXLWorksheet> Build)[] sheets)
    {
        using XLWorkbook workbook = new();
        foreach ((string name, Action<IXLWorksheet> build) in sheets)
        {
            build(workbook.AddWorksheet(name));
        }

        using MemoryStream file = new();
        workbook.SaveAs(file);
        return file.ToArray();
    }

    public static void Fill(IXLWorksheet sheet, params object?[][] rows)
    {
        for (int row = 0; row < rows.Length; row++)
        {
            for (int column = 0; column < rows[row].Length; column++)
            {
                sheet.Cell(row + 1, column + 1).Value = XLCellValue.FromObject(rows[row][column]);
            }
        }
    }
}
