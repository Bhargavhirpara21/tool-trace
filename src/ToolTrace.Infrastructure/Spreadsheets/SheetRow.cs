namespace ToolTrace.Infrastructure.Spreadsheets;

/// <summary>What a cell holds, as far as an import has to tell it apart.</summary>
public enum SheetCellKind
{
    Empty,
    Text,
    Number,

    /// <summary>A date or a time. In a list without dates this is a number that Excel has "corrected": 8.5 becomes 8 May.</summary>
    Date,

    /// <summary>An Excel error such as #N/A.</summary>
    Error,
}

/// <summary>One cell of a sheet.</summary>
/// <param name="Kind">What it holds.</param>
/// <param name="Text">What a person reads in it, or what is wrong with it. A number has the leading zeros its format shows.</param>
/// <param name="Number">The value of a number.</param>
public sealed record SheetCell(SheetCellKind Kind, string Text, decimal Number = 0)
{
    public static readonly SheetCell Empty = new(SheetCellKind.Empty, "");
}

/// <summary>One row of a sheet.</summary>
/// <param name="Number">The number Excel shows next to it.</param>
/// <param name="Cells">The cells that hold something, by column (1 is column A).</param>
public sealed record SheetRow(int Number, IReadOnlyDictionary<int, SheetCell> Cells)
{
    public SheetCell this[int column] => Cells.GetValueOrDefault(column, SheetCell.Empty);
}
