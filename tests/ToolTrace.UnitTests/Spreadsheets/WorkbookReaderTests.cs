using System.IO.Compression;
using System.Text;
using ClosedXML.Excel;
using ToolTrace.Infrastructure.Spreadsheets;

namespace ToolTrace.UnitTests.Spreadsheets;

/// <summary>What the reader sees in an Excel or CSV file, and how it answers a file that is none.</summary>
public sealed class WorkbookReaderTests
{
    [Fact]
    public void Each_cell_says_what_it_holds()
    {
        SheetRow row = Assert.Single(Read(Workbooks.With("Liste", sheet =>
        {
            sheet.Cell("A2").Value = "  Schaftfräser  ";
            sheet.Cell("B2").Value = 6.8;
            sheet.Cell("C2").Value = new DateTime(2026, 5, 8);
            sheet.Cell("D2").Value = XLError.NoValueAvailable;
            sheet.Cell("E2").Value = "   ";
            sheet.Cell("F2").Value = true;
            sheet.Cell("G2").Value = TimeSpan.FromMinutes(90);
        })));

        Assert.Equal(2, row.Number);
        Assert.Equal(new SheetCell(SheetCellKind.Text, "Schaftfräser"), row[1]);
        Assert.Equal(new SheetCell(SheetCellKind.Number, "6.8", 6.8m), row[2]);
        Assert.Equal(SheetCellKind.Date, row[3].Kind);
        Assert.Equal(new SheetCell(SheetCellKind.Error, "Excel shows an error in the cell"), row[4]);
        Assert.Equal(SheetCell.Empty, row[5]);
        Assert.Equal(new SheetCell(SheetCellKind.Text, "TRUE"), row[6]);
        Assert.Equal(SheetCellKind.Date, row[7].Kind);
        Assert.Equal(SheetCell.Empty, row[100]);
    }

    [Theory]
    [InlineData(123, "00000", "00123")]
    [InlineData(123, "\"WZ-\"0000", "WZ-0123")]
    [InlineData(123, "\\W\\Z\\-0000", "WZ-0123")]
    [InlineData(123456, "0000-00", "1234-56")]
    [InlineData(1234567, "#,##0", "1234567")]
    [InlineData(123, "0.00", "123")]
    [InlineData(12.5, "000", "12.5")]
    [InlineData(4711, "", "4711")]
    public void A_number_is_read_as_people_know_it(double value, string format, string expected)
    {
        SheetCell cell = Assert.Single(Read(Workbooks.With("Liste", sheet =>
        {
            sheet.Cell("A1").Value = value;
            sheet.Cell("A1").Style.NumberFormat.Format = format;
        })))[1];

        Assert.Equal(expected, cell.Text);
        Assert.Equal((decimal)value, cell.Number);
    }

    [Fact]
    public void The_stored_result_of_a_formula_counts_and_nothing_is_calculated()
    {
        SheetRow row = Assert.Single(Read(HandMade("""
            <row r="1">
              <c r="A1"><f>1+1</f><v>7</v></c>
              <c r="B1"><f>1+1</f></c>
              <c r="C1" t="str"><f>""</f><v></v></c>
            </row>
            """)));

        Assert.Equal(7m, row[1].Number); // a wrong result, so it was not calculated again
        Assert.Equal(SheetCell.Empty, row[2]);
        Assert.Equal(SheetCell.Empty, row[3]);
    }

    /// <summary>
    /// One list, saved by LibreOffice in both formats of Excel. Its comments look different from those of Excel, which a
    /// library that loads more than the cells can take for damage.
    /// </summary>
    [Theory]
    [InlineData("libreoffice.xlsx")]
    [InlineData("libreoffice.xls")]
    public void A_list_from_another_program_is_read_with_its_comments_and_in_the_old_format(string name)
    {
        using WorkbookReader workbook = WorkbookReader.Open(
            File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Spreadsheets", "Files", name)));

        Assert.Equal("Fräser & Bohrer", workbook.Sheets[^1]);
        Assert.Equal(
        [
            "1: Werkzeugliste Halle 2",
            "3: Werkzeug-Nr. | Bezeichnung | Ø [mm] | Lagerort | Gekauft",
            "4: WZ-0012 | Schaftfräser VHM | 6.8 | Schrank 1 | 2026-05-08",
            "5: WZ-0013 | Spiralbohrer HSS | 13.6 | Schrank 1 | Excel shows an error in the cell",
        ], workbook.Rows("Fräser & Bohrer").Select(Line));
    }

    [Theory]
    [InlineData("Nr.;Bezeichnung;Ø\r\n00123;Fräser, lang;6,8\r\n", "Nr. | Bezeichnung | Ø", "00123 | Fräser, lang | 6,8")] // Excel in German
    [InlineData("No,Name,D\n1,\"End mill, long\",6.8\n", "No | Name | D", "1 | End mill, long | 6.8")]
    [InlineData("Nr.\tBezeichnung\tØ\r\n8.5\tBohrer 1/4\"\t6,35\r\n", "Nr. | Bezeichnung | Ø", "8.5 | Bohrer 1/4\" | 6,35")]
    public void A_csv_file_is_read_as_it_is_whatever_separates_its_values(string content, string headings, string tool)
    {
        byte[][] files =
        [
            Encoding.Latin1.GetBytes(content), // what Windows programs write, as far as these letters go
            Encoding.UTF8.GetBytes(content),
            [.. Encoding.UTF8.Preamble, .. Encoding.UTF8.GetBytes(content)],
            [.. Encoding.Unicode.Preamble, .. Encoding.Unicode.GetBytes(content)],
        ];

        Assert.All(files, file =>
        {
            using WorkbookReader workbook = WorkbookReader.Open(file);
            Assert.Equal([WorkbookReader.CsvSheet], workbook.Sheets);
            Assert.Equal([$"1: {headings}", $"2: {tool}"], workbook.Rows(WorkbookReader.CsvSheet).Select(Line));
        });
    }

    [Fact]
    public void A_cell_merged_over_several_rows_counts_for_each_of_them()
    {
        SheetRow[] rows = Read(Workbooks.With("Liste", sheet =>
        {
            Workbooks.Fill(sheet, ["Schrank 1", "a"], [null, "b"], [null, "c"], [null, "d"]);
            sheet.Range("A1:A3").Merge();
            sheet.Cell("C1").Value = "Maße";
            sheet.Range("C1:D1").Merge();
        }));

        Assert.Equal(["Schrank 1", "Schrank 1", "Schrank 1", ""], rows.Select(row => row[1].Text));
        Assert.Equal(["Maße", "", "", ""], rows.Select(row => row[3].Text));
        Assert.All(rows, row => Assert.Equal(SheetCell.Empty, row[4]));
    }

    [Fact]
    public void Hidden_sheets_and_empty_rows_are_left_out()
    {
        using WorkbookReader workbook = WorkbookReader.Open(Workbooks.WithSheets(
            ("Intern", sheet => sheet.Hide()), ("Fräser", FillWithGaps), ("Bohrer", sheet => sheet.Cell("A1").Value = "c")));

        Assert.Equal(["Fräser", "Bohrer"], workbook.Sheets);
        Assert.Equal("c", Assert.Single(workbook.Rows("Bohrer"))[1].Text);
        Assert.Equal([1, 5], workbook.Rows("Fräser").Select(row => row.Number)); // back to one further up

        static void FillWithGaps(IXLWorksheet sheet)
        {
            sheet.Cell("A1").Value = "a";
            sheet.Cell("A5").Value = "b";
            sheet.Cell("A9").Style.Fill.BackgroundColor = XLColor.Red;
        }
    }

    [Fact]
    public void What_stands_far_to_the_right_is_no_part_of_a_list()
    {
        SheetRow row = Assert.Single(Read(Workbooks.With("Liste", sheet =>
        {
            sheet.Cell(1, WorkbookReader.MaxColumns).Value = "a";
            sheet.Cell(1, WorkbookReader.MaxColumns + 1).Value = "b";
        })));

        Assert.Equal([WorkbookReader.MaxColumns], row.Cells.Keys);
    }

    /// <summary>Reading them would take a server minutes, or forever.</summary>
    [Theory]
    [InlineData("XFD1048576")] // the last cell of a sheet
    [InlineData("A1000000000")]
    [InlineData("ZZZZZ1")]
    public void A_sheet_with_a_cell_beyond_every_list_is_refused(string address)
    {
        string row = address.TrimStart([.. Enumerable.Range('A', 26).Select(letter => (char)letter)]);
        using WorkbookReader workbook = WorkbookReader.Open(HandMade($"""<row r="{row}"><c r="{address}"><v>1</v></c></row>"""));

        UnreadableWorkbookException refusal = Assert.Throws<UnreadableWorkbookException>(() => workbook.Rows("Liste").Count());
        Assert.StartsWith("The sheet 'Liste' is too large", refusal.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("", "not an Excel or CSV file")]
    [InlineData("%PDF-1.7\n\u0001\u0002", "not an Excel or CSV file")]
    [InlineData("\r\n<html><table><tr><td>1</td></tr></table></html>", "not an Excel or CSV file")]
    [InlineData("PK\u0003\u0004 and then nothing of an archive", "could not be read")]
    [InlineData("\u00D0\u00CF\u0011\u00E0\u00A1\u00B1\u001A\u00E1 and then nothing of a workbook", "could not be read")]
    [InlineData("\u00D0\u00CF\u0011\u00E0\u00A1\u00B1\u001A\u00E1 E\0n\0c\0r\0y\0p\0t\0e\0d\0P\0a\0c\0k\0a\0g\0e\0", "has a password")]
    public void A_file_that_is_no_list_is_refused_with_a_sentence(string content, string expected) =>
        AssertUnreadable(Encoding.Latin1.GetBytes(content), expected);

    [Fact]
    public void A_damaged_workbook_is_refused()
    {
        byte[] workbook = Workbooks.Of(["a", "b"]);

        AssertUnreadable(workbook[..(workbook.Length / 2)], "could not be read");
        AssertUnreadable(HandMade("<row r=\"1\"><c r=\"A1\"><v>1</v>"), "could not be read");
    }

    [Fact]
    public void An_archive_that_is_no_workbook_is_refused()
    {
        using MemoryStream file = new();
        using (ZipArchive archive = new(file, ZipArchiveMode.Create, leaveOpen: true))
        {
            Add(archive, "readme.txt", "hello");
        }

        AssertUnreadable(file.ToArray(), "could not be read");
    }

    [Fact]
    public void A_small_file_that_unpacks_to_a_huge_one_is_refused_before_it_is_parsed()
    {
        byte[] file = HandMade(new string(' ', (int)WorkbookReader.MaxUnpackedBytes));

        Assert.True(file.Length < 200_000, $"{file.Length} bytes");
        AssertUnreadable(file, "too large");
    }

    [Fact]
    public void A_document_type_with_entities_is_refused() =>
        AssertUnreadable(
            HandMade("""<row r="1"><c r="A1" t="inlineStr"><is><t>&a;</t></is></c></row>""", "<!DOCTYPE x [<!ENTITY a \"b\">]>"),
            "could not be read");

    /// <summary>The binary format of Excel (.xlsb) is such an archive: its parts are not XML.</summary>
    [Fact]
    public void Only_the_xml_in_an_archive_is_looked_at()
    {
        using MemoryStream file = new();
        file.Write(HandMade("""<row r="1"><c r="A1"><v>1</v></c></row>"""));
        using (ZipArchive archive = new(file, ZipArchiveMode.Update, leaveOpen: true))
        {
            Add(archive, "xl/media/photo.png", new string(' ', (int)WorkbookReader.MaxUnpackedBytes));
        }

        Assert.Equal("1", Assert.Single(Read(file.ToArray()))[1].Text);

        using (ZipArchive archive = new(file, ZipArchiveMode.Update, leaveOpen: true))
        {
            archive.GetEntry("xl/workbook.xml")!.Delete();
            Add(archive, "xl/workbook.bin", "whatever");
        }

        AssertUnreadable(file.ToArray(), "could not be read");
    }

    private static string Line(SheetRow row) =>
        $"{row.Number}: {string.Join(" | ", row.Cells.OrderBy(cell => cell.Key).Select(cell => cell.Value.Text))}";

    private static SheetRow[] Read(byte[] file)
    {
        using WorkbookReader workbook = WorkbookReader.Open(file);
        return [.. workbook.Rows(workbook.Sheets[0])];
    }

    private static void AssertUnreadable(byte[] file, string expected)
    {
        UnreadableWorkbookException refusal = Assert.Throws<UnreadableWorkbookException>(() => WorkbookReader.Open(file));
        Assert.Contains(expected, refusal.Message, StringComparison.Ordinal);
    }

    /// <summary>A workbook written by hand, for what no program would save.</summary>
    private static byte[] HandMade(string rows, string prologue = "")
    {
        using MemoryStream file = new();
        using (ZipArchive archive = new(file, ZipArchiveMode.Create, leaveOpen: true))
        {
            Add(archive, "[Content_Types].xml", """
                <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
                  <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
                  <Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>
                  <Override PartName="/xl/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>
                </Types>
                """);
            Add(archive, "_rels/.rels", """
                <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
                  <Relationship Id="r1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/>
                </Relationships>
                """);
            Add(archive, "xl/_rels/workbook.xml.rels", """
                <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
                  <Relationship Id="r1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="sheet1.xml"/>
                </Relationships>
                """);
            Add(archive, "xl/workbook.xml", """
                <workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">
                  <sheets><sheet name="Liste" sheetId="1" r:id="r1"/></sheets>
                </workbook>
                """);
            Add(archive, "xl/sheet1.xml", prologue +
                "<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData>" + rows + "</sheetData></worksheet>");
        }

        return file.ToArray();
    }

    private static void Add(ZipArchive archive, string name, string content)
    {
        using StreamWriter writer = new(archive.CreateEntry(name).Open());
        writer.Write(content);
    }
}
