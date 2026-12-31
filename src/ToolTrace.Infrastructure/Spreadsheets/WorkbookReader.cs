using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using ExcelDataReader;
using ExcelDataReader.Exceptions;

namespace ToolTrace.Infrastructure.Spreadsheets;

/// <summary>The file is no workbook that can be read. The message says why, for the person who chose the file.</summary>
public sealed class UnreadableWorkbookException(string message, Exception? innerException = null)
    : Exception(message, innerException);

/// <summary>
/// Reads an Excel file that somebody has uploaded, the old kind (.xls) included, or the CSV file that another program has
/// exported. It looks at the cells only: comments, pictures and colours cannot get in the way, whoever has written them.
/// The file is not trusted. Its unpacked size is checked before anything is parsed, formulas are never calculated (the
/// result Excel has stored counts), and whatever goes wrong becomes one exception with a sentence for the user.
/// </summary>
public sealed partial class WorkbookReader : IDisposable
{
    /// <summary>
    /// An .xlsx file is a zip archive, so a small file can unpack to gigabytes. 5000 tools unpack to about 4 MB.
    /// </summary>
    public const long MaxUnpackedBytes = 50_000_000;

    /// <summary>
    /// How far to the right a row is read. One stray cell at the edge of a sheet makes every row 16384 columns wide, and
    /// nobody keeps a list that people cannot overlook. An .xls sheet ends here anyway.
    /// </summary>
    public const int MaxColumns = 256;

    /// <summary>The name of the only sheet of a CSV file, which has none.</summary>
    public const string CsvSheet = "CSV";

    /// <summary>
    /// What an Excel sheet can have. A damaged file can claim a billion rows, and the library would look for them all.
    /// </summary>
    private const int RowLimit = 1_048_576;

    private const int ColumnLimit = 16_384;

    /// <summary>
    /// How many cells of a sheet are passed, empty ones included. That is about a second of work, and 60000 rows even when
    /// they are as wide as possible.
    /// </summary>
    private const long MaxCells = 1_000_000_000;

    /// <summary>How every zip archive begins, and with it an .xlsx file.</summary>
    private static readonly byte[] ZipSignature = [0x50, 0x4B, 0x03, 0x04];

    /// <summary>How an .xls file begins, and also a newer one that has a password.</summary>
    private static readonly byte[] CompoundFileSignature = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];

    /// <summary>The name under which such a file holds the encrypted workbook.</summary>
    private static readonly byte[] EncryptedPackage = Encoding.Unicode.GetBytes("EncryptedPackage");

    private readonly IExcelDataReader _reader;

    /// <summary>The names of all sheets in their order, null for a hidden one.</summary>
    private readonly List<string?> _names = [];

    static WorkbookReader()
    {
        // Old Excel files and CSV files hold their text in the code pages of Windows, which .NET knows only after this.
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    private WorkbookReader(IExcelDataReader reader)
    {
        _reader = reader;
        do
        {
            bool isHidden = reader.VisibleState is "hidden" or "veryhidden";
            _names.Add(isHidden ? null : reader.Name is { Length: > 0 } name ? name : CsvSheet);
        }
        while (reader.NextResult());

        Sheets = [.. _names.OfType<string>()];
    }

    /// <summary>The names of the sheets in their order. Hidden ones are left out: nobody would know what is on them.</summary>
    public IReadOnlyList<string> Sheets { get; }

    /// <exception cref="UnreadableWorkbookException">The file is of another kind, too large, damaged or protected.</exception>
    public static WorkbookReader Open(byte[] file)
    {
        ArgumentNullException.ThrowIfNull(file);

        return Guard(() =>
        {
            // Each kind through its own door: the common one also opens an encrypted workbook whose password everybody
            // knows, and then nobody would have looked at its unpacked size.
            if (file.AsSpan().StartsWith(CompoundFileSignature))
            {
                if (file.AsSpan().IndexOf(EncryptedPackage) >= 0)
                {
                    throw HasPassword();
                }

                return new WorkbookReader(ExcelReaderFactory.CreateBinaryReader(new MemoryStream(file, writable: false)));
            }

            if (IsText(file))
            {
                return new WorkbookReader(ExcelReaderFactory.CreateCsvReader(new MemoryStream(file, writable: false)));
            }

            if (!file.AsSpan().StartsWith(ZipSignature))
            {
                throw new UnreadableWorkbookException(
                    "This is not an Excel or CSV file. Open the list in Excel and save it as an Excel workbook (.xlsx).");
            }

            return new WorkbookReader(ExcelReaderFactory.CreateOpenXmlReader(XmlParts(file)));
        });
    }

    /// <summary>The rows of a sheet that hold something, from the top. One sheet at a time: they share one reader.</summary>
    /// <exception cref="UnreadableWorkbookException">The sheet is damaged.</exception>
    public IEnumerable<SheetRow> Rows(string sheet)
    {
        using IEnumerator<SheetRow> rows = Read(sheet).GetEnumerator();
        while (Guard(rows.MoveNext))
        {
            yield return rows.Current;
        }
    }

    public void Dispose() => _reader.Dispose();

    /// <summary>
    /// A CSV file has nothing else to know it by. Every other kind of file has one of the first control characters somewhere,
    /// and what begins with a tag is a web page or XML with the name of an Excel file: Excel can open it, this reader cannot.
    /// </summary>
    private static bool IsText(ReadOnlySpan<byte> file)
    {
        ReadOnlySpan<byte> text = file.StartsWith(Encoding.UTF8.Preamble) ? file[Encoding.UTF8.Preamble.Length..] : file;
        return file.StartsWith(Encoding.Unicode.Preamble)
            || (text.TrimStart(" \t\r\n"u8) is [not (byte)'<', ..] && !text.ContainsAnyInRange((byte)0, (byte)8));
    }

    /// <summary>
    /// The archive with its XML parts only: the cells are in them. Pictures and macros stay behind, and so does everything
    /// in the binary format of .xlsb, where the library can run on forever when a file is damaged.
    /// </summary>
    private static MemoryStream XmlParts(byte[] file)
    {
        using ZipArchive archive = new(new MemoryStream(file, writable: false));
        List<ZipArchiveEntry> parts = [.. archive.Entries.Where(entry =>
            entry.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)
            || entry.FullName.EndsWith(".rels", StringComparison.OrdinalIgnoreCase))];

        // The declared sizes can be trusted: the archive never gives out more bytes than an entry declares.
        if (parts.Sum(part => part.Length) > MaxUnpackedBytes)
        {
            throw new UnreadableWorkbookException(
                "This workbook is too large. Copy the rows with the tools into a new workbook and import that one.");
        }

        MemoryStream result = new();
        using (ZipArchive copy = new(result, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (ZipArchiveEntry part in parts)
            {
                using Stream from = part.Open();
                using Stream to = copy.CreateEntry(part.FullName, CompressionLevel.NoCompression).Open();
                from.CopyTo(to);
            }
        }

        result.Position = 0;
        return result;
    }

    private IEnumerable<SheetRow> Read(string sheet)
    {
        _reader.Reset();
        for (int position = _names.IndexOf(sheet); position > 0; position--)
        {
            _reader.NextResult();
        }

        if (_reader.RowCount > RowLimit || _reader.FieldCount > ColumnLimit)
        {
            throw TooLarge(sheet);
        }

        // A cell merged over several rows keeps its value in the first one, but people read it for all of them.
        ILookup<int, CellRange> merged = _reader.MergeCells.Where(range => range.ToRow > range.FromRow).ToLookup(range => range.FromRow);
        Dictionary<int, (int LastRow, SheetCell Cell)> reaching = [];

        while (_reader.Read())
        {
            int row = _reader.Depth;
            if (row >= RowLimit || (row + 1L) * _reader.FieldCount > MaxCells)
            {
                throw TooLarge(sheet);
            }

            Dictionary<int, SheetCell> cells = [];
            for (int column = 0; column < Math.Min(_reader.FieldCount, MaxColumns); column++)
            {
                SheetCell cell = ReadCell(column);
                if (cell.Kind != SheetCellKind.Empty)
                {
                    cells.Add(column + 1, cell);
                }
            }

            foreach (CellRange range in merged[row])
            {
                int column = range.FromColumn + 1;
                reaching[column] = (range.ToRow, cells.GetValueOrDefault(column, SheetCell.Empty));
            }

            if (cells.Count == 0)
            {
                continue;
            }

            foreach ((int column, (int lastRow, SheetCell cell)) in reaching)
            {
                if (lastRow >= row && cell.Kind != SheetCellKind.Empty)
                {
                    cells.TryAdd(column, cell);
                }
            }

            yield return new SheetRow(row + 1, cells);
        }
    }

    private SheetCell ReadCell(int column) => _reader.GetValue(column) switch
    {
        null when _reader.GetCellError(column) is not null =>
            new SheetCell(SheetCellKind.Error, "Excel shows an error in the cell"),
        null => SheetCell.Empty,
        DateTime date => new SheetCell(SheetCellKind.Date, date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
        TimeSpan time => new SheetCell(SheetCellKind.Date, time.ToString("c", CultureInfo.InvariantCulture)),
        double number => Number(number, _reader.GetNumberFormatString(column)),
        int number => Number(number, _reader.GetNumberFormatString(column)),
        bool isTrue => Text(isTrue ? "TRUE" : "FALSE"),
        object other => Text(Convert.ToString(other, CultureInfo.InvariantCulture) ?? ""),
    };

    private static SheetCell Text(string text) =>
        string.IsNullOrWhiteSpace(text) ? SheetCell.Empty : new SheetCell(SheetCellKind.Text, text.Trim());

    private static SheetCell Number(double value, string? format)
    {
        // More than a decimal holds, and no number that anybody has in a list.
        if (!double.IsFinite(value) || Math.Abs(value) >= 1e28)
        {
            return Text(value.ToString(CultureInfo.InvariantCulture));
        }

        decimal number = (decimal)value;
        bool hasFixedDigits = decimal.IsInteger(number) && format is not null && FixedDigits().IsMatch(format);
        return new SheetCell(
            SheetCellKind.Number,
            number.ToString(hasFixedDigits ? format : null, CultureInfo.InvariantCulture),
            number);
    }

    /// <summary>The library reports a damaged file with many kinds of exceptions; the user gets one sentence.</summary>
    private static T Guard<T>(Func<T> read)
    {
        try
        {
            return read();
        }
        catch (InvalidPasswordException)
        {
            throw HasPassword();
        }
        catch (Exception exception) when (exception is not UnreadableWorkbookException)
        {
            throw new UnreadableWorkbookException("This file could not be read. Open it in Excel and save it again as an " +
                "Excel workbook (.xlsx), or copy the rows into the example file.", exception);
        }
    }

    private static UnreadableWorkbookException HasPassword() =>
        new("This workbook has a password. Save a copy without one in Excel and import that.");

    private static UnreadableWorkbookException TooLarge(string sheet) =>
        new($"The sheet '{sheet}' is too large: something stands in its last rows or columns. Copy the rows with the tools " +
            "into a new workbook and import that one.");

    /// <summary>
    /// A number format that shows every digit and perhaps a fixed text, such as <c>00000</c> or <c>"WZ-"0000</c>: people
    /// know the number as 00123 or WZ-0123, while the cell holds 123. .NET understands these formats as Excel does.
    /// </summary>
    [GeneratedRegex("""^(?:"[^"]*"|\\.|[- ])*0(?:0|"[^"]*"|\\.|[- ])*\z""", RegexOptions.CultureInvariant)]
    private static partial Regex FixedDigits();
}
