using System.Globalization;
using ClosedXML.Excel;

namespace ToolTrace.Infrastructure.Spreadsheets;

/// <summary>One column of a sheet to write.</summary>
/// <param name="Title">The heading.</param>
/// <param name="Width">In characters, as Excel counts it.</param>
public sealed record SheetColumn(string Title, double Width)
{
    /// <summary>How Excel shows the numbers in it. A column without one holds text, and Excel leaves what is typed there alone.</summary>
    public string? NumberFormat { get; init; }

    /// <summary>The smallest and the largest number somebody can type.</summary>
    public (decimal Smallest, decimal Largest)? Limits { get; init; }

    /// <summary>The values somebody can choose from a list in the cell.</summary>
    public IReadOnlyList<string>? Choices { get; init; }
}

/// <summary>A sheet to write.</summary>
/// <param name="Name">What Excel shows on its tab: at most 31 characters.</param>
/// <param name="Columns">Its columns from the left.</param>
/// <param name="Rows">Its rows below the headings, each with a text, a number or null per column.</param>
public sealed record Sheet(string Name, IReadOnlyList<SheetColumn> Columns, IReadOnlyCollection<IReadOnlyList<object?>> Rows);

/// <summary>Writes Excel workbooks (.xlsx).</summary>
public static class WorkbookWriter
{
    public const string ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    /// <summary>Excel's format for text: 0012 stays 0012, and 1-5 does not become a date.</summary>
    private const string TextFormat = "@";

    /// <param name="sheets">The sheets, the first one in front.</param>
    /// <param name="rowsToFill">How many rows people can fill in: limits and choices reach that far.</param>
    public static byte[] Write(IReadOnlyList<Sheet> sheets, int rowsToFill = 0)
    {
        ArgumentNullException.ThrowIfNull(sheets);

        using XLWorkbook workbook = new();

        // The library would write the name of the server's account into the file.
        workbook.Properties.Author = "ToolTrace";

        foreach (Sheet sheet in sheets)
        {
            IXLWorksheet worksheet = workbook.AddWorksheet(sheet.Name);
            for (int column = 1; column <= sheet.Columns.Count; column++)
            {
                Format(worksheet, column, sheet.Columns[column - 1], rowsToFill);
            }

            int number = 1;
            foreach (IReadOnlyList<object?> row in sheet.Rows)
            {
                number++;
                for (int column = 1; column <= row.Count; column++)
                {
                    // Text stays text, also when it begins like a formula.
                    worksheet.Cell(number, column).Value = XLCellValue.FromObject(row[column - 1]);
                }
            }

            worksheet.SheetView.FreezeRows(1);
        }

        using MemoryStream file = new();
        workbook.SaveAs(file);
        return file.ToArray();
    }

    private static void Format(IXLWorksheet worksheet, int number, SheetColumn column, int rowsToFill)
    {
        IXLColumn target = worksheet.Column(number);
        target.Width = column.Width;
        target.Style.NumberFormat.Format = column.NumberFormat ?? TextFormat;
        target.Style.Alignment.Vertical = XLAlignmentVerticalValues.Top;

        IXLCell heading = worksheet.Cell(1, number);
        heading.Value = column.Title;
        heading.Style.Font.Bold = true;
        heading.Style.Fill.BackgroundColor = XLColor.FromHtml("#E9EDF2");

        if (rowsToFill == 0)
        {
            return;
        }

        if (column.Choices is { } choices)
        {
            Fillable().CreateDataValidation().List($"\"{string.Join(',', choices)}\"", inCellDropdown: true);
        }
        else if (column.Limits is (decimal smallest, decimal largest))
        {
            IXLDataValidation rule = Fillable().CreateDataValidation();
            rule.Decimal.Between((double)smallest, (double)largest);
            rule.ErrorTitle = column.Title;
            rule.ErrorMessage = string.Create(CultureInfo.InvariantCulture, $"A number from {smallest} to {largest}, please.");
        }

        IXLRange Fillable() => worksheet.Range(2, number, rowsToFill + 1, number);
    }
}
