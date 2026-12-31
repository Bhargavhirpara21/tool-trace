using System.Text;
using System.Text.RegularExpressions;
using ToolTrace.Domain.Tools;
using ToolTrace.Infrastructure.Spreadsheets;

namespace ToolTrace.Api.Features.Tools;

/// <summary>One column of a tool list.</summary>
/// <param name="property">The property of <see cref="CreateToolRequest"/> that it fills.</param>
/// <param name="title">The heading this application writes.</param>
/// <param name="otherNames">What the same column is called in the lists of companies, the clearest name first.</param>
public sealed class ToolColumn(string property, string title, params string[] otherNames)
{
    public string Property { get; } = property;

    public string Title { get; } = title;

    public IReadOnlyList<string> OtherNames { get; } = otherNames;

    /// <summary>The title and the other names in the form of <see cref="ToolSheet.HeadingKey"/>.</summary>
    public IReadOnlyList<string> Keys { get; } = [.. otherNames.Prepend(title).Select(ToolSheet.HeadingKey).Distinct()];

    /// <summary>The column in a sentence: "The wear limit is missing."</summary>
    public string Noun { get; } = title.Replace(" (mm)", "", StringComparison.Ordinal).ToLowerInvariant();

    public required bool IsRequired { get; init; }

    /// <summary>What belongs into it, for the example file.</summary>
    public required string Explanation { get; init; }

    public required object Example { get; init; }

    /// <summary>In characters, as Excel counts it.</summary>
    public double Width { get; init; } = 18;
}

/// <summary>
/// The tool list as an Excel sheet (FR-11.4). Its columns are defined once, for what is imported, what is exported and
/// what the example file explains, so an exported list can be imported somewhere else.
/// </summary>
public static partial class ToolSheet
{
    public const string SheetName = "Tools";

    public const string MillimetreFormat = "0.000";

    public static readonly ToolColumn ToolNumber = new(nameof(CreateToolRequest.ToolNumber), "Tool number",
        "Werkzeugnummer", "Werkzeugnummer (intern)", "Interne Werkzeugnummer", "Tool no.", "Tool nr.", "Tool ID",
        "Werkzeug-ID", "WZ-Nr.", "WKZ-Nr.", "T-Nr.", "T-No.", "Interne Nummer", "Inventarnummer", "Ident-Nr.", "Nummer",
        "Number", "ID", "Werkzeug", "Tool")
    {
        IsRequired = true,
        Explanation = "The number of this one tool, and of no other. It cannot be changed later. Letters and digits, with " +
            "a single - _ . , / or space between them.",
        Example = "EM-0031",
    };

    public static readonly ToolColumn Name = new(nameof(CreateToolRequest.Name), "Name",
        "Bezeichnung", "Bezeichnung 1", "Werkzeugbezeichnung", "Benennung", "Werkzeugname", "Tool name", "Description",
        "Tool description", "Designation", "Beschreibung", "Kurzbezeichnung", "Kurztext", "Materialkurztext",
        "Artikelbezeichnung", "Artikelname", "Werkzeug", "Tool", "Artikel")
    {
        IsRequired = true,
        Explanation = "What people call the tool.",
        Example = "End mill 10 mm, 4 flutes",
        Width = 40,
    };

    public static readonly ToolColumn Type = new(nameof(CreateToolRequest.Type), "Type",
        "Typ", "Werkzeugtyp", "Werkzeugart", "Tool type", "Art", "Kategorie", "Category", "Werkzeuggruppe", "Gruppe", "Group")
    {
        IsRequired = true,
        Explanation = "End mill, Drill, Insert, Reamer, Tap or Other. German words such as Schaftfräser or Wendeplatte are " +
            "understood. Holders, countersinks and turning tools are Other. When the cell is empty, the name is looked at.",
        Example = ToolTypeNames.Write(ToolType.EndMill),
    };

    public static readonly ToolColumn DiameterMm = new(nameof(CreateToolRequest.DiameterMm), "Diameter (mm)",
        "Durchmesser", "Durchmesser Ø", "Durchmesser D", "Durchmesser D1", "Durchmesser Dc", "Schneidendurchmesser",
        "Werkzeugdurchmesser", "Nenndurchmesser", "Cutting diameter", "Tool diameter", "Nominal diameter", "Dia.", "D",
        "D1", "Dc")
    {
        IsRequired = true,
        Explanation = "The cutting diameter. For a tap the size of the thread (8 for M8), for an insert the inscribed " +
            "circle (12.7 for CNMG 1204). Only a tool of the type Other can be without one.",
        Example = 10m,
    };

    public static readonly ToolColumn MaxWearLimit = new(nameof(CreateToolRequest.MaxWearLimit), "Wear limit (mm)",
        "Verschleißgrenze", "Verschleißlimit", "Max. Verschleiß", "Maximaler Verschleiß", "Zulässiger Verschleiß",
        "Max. wear limit", "Max. wear", "Maximum wear", "VB max.")
    {
        IsRequired = true,
        Explanation = "The measured wear at which the tool is marked as worn. A list without it gets one value for all on " +
            "the import page.",
        Example = 0.3m,
    };

    public static readonly ToolColumn StorageBin = new(nameof(CreateToolRequest.StorageBin), "Storage bin",
        "Lagerplatz", "Lagerort", "Storage location", "Bin", "Lagerfach", "Fach", "Platz", "Schublade", "Drawer", "Shelf",
        "Regal", "Schrank", "Cabinet", "Aufbewahrungsort", "Standort", "Location", "Ort", "Lager")
    {
        IsRequired = true,
        Explanation = "Where the tool is kept. A list without it gets one text for all on the import page.",
        Example = "A-01",
    };

    public static readonly ToolColumn Coating = new(nameof(CreateToolRequest.Coating), "Coating", "Beschichtung", "Schicht")
    {
        IsRequired = false,
        Explanation = "Empty for a tool without a coating.",
        Example = "TiAlN",
    };

    public static readonly ToolColumn Manufacturer = new(nameof(CreateToolRequest.Manufacturer), "Manufacturer",
        "Hersteller", "Fabrikat", "Marke", "Brand", "Maker", "Lieferant", "Supplier")
    {
        IsRequired = false,
        Explanation = "Who makes the tool.",
        Example = "Muster Werkzeuge",
        Width = 24,
    };

    public static readonly ToolColumn ArticleNumber = new(nameof(CreateToolRequest.ArticleNumber), "Article number",
        "Artikelnummer", "Art.-Nr.", "Article no.", "Bestellnummer", "Best.-Nr.", "Order number", "Order code",
        "Materialnummer", "Mat.-Nr.", "Material number", "Part number", "SAP-Nr.", "ERP-Nr.", "Herstellernummer",
        "Hersteller-Artikelnummer", "Lieferantennummer", "Artikel", "Article")
    {
        IsRequired = false,
        Explanation = "The number to order the tool by, or its number in the ERP system. Several tools can have the same.",
        Example = "10452-10",
        Width = 24,
    };

    /// <summary>
    /// How lists call the number of pieces. ToolTrace follows each tool by itself, so a row is one tool, whatever stands
    /// there; whoever imports the list should know that.
    /// </summary>
    private static readonly IReadOnlyList<string> QuantityKeys =
        [.. new[] { "Bestand", "Lagerbestand", "Menge", "Anzahl", "Stück", "Stk.", "Stückzahl", "Quantity", "Qty", "Stock", "Pieces", "Pcs." }.Select(HeadingKey)];

    /// <summary>The columns in the order they are written.</summary>
    public static readonly IReadOnlyList<ToolColumn> Columns =
        [ToolNumber, Name, Type, DiameterMm, MaxWearLimit, StorageBin, Coating, Manufacturer, ArticleNumber];

    /// <summary>
    /// The order in which they look for their headings. "Werkzeug" is the name in one list and the number in the next: the
    /// name is asked first, and the number takes the heading only when the name has found a better one.
    /// </summary>
    public static readonly IReadOnlyList<ToolColumn> SearchOrder = [Name, .. Columns.Where(column => column != Name)];

    /// <summary>Whether a heading names a number of pieces.</summary>
    public static bool IsQuantity(string heading) => QuantityKeys.Contains(HeadingKey(heading));

    /// <summary>The column as it is written to a sheet.</summary>
    public static SheetColumn ToSheetColumn(this ToolColumn column)
    {
        ArgumentNullException.ThrowIfNull(column);
        return new SheetColumn(column.Title, column.Width)
        {
            NumberFormat = column == DiameterMm || column == MaxWearLimit ? MillimetreFormat : null,
            Limits = column == DiameterMm || column == MaxWearLimit ? (0.001m, ToolDetailsRules.MaxMillimetres) : null,
            Choices = column == Type ? [.. Enum.GetValues<ToolType>().Select(ToolTypeNames.Write)] : null,
        };
    }

    /// <summary>
    /// The example file: an empty list with every column, and a second sheet that explains them. There is no example row
    /// in the list itself, because it would end up in the inventory of somebody who forgets to delete it.
    /// </summary>
    public static byte[] WriteExample()
    {
        Sheet list = new(SheetName, [.. Columns.Select(ToSheetColumn)], []);
        Sheet explanation = new("Explanation",
            [
                new SheetColumn("Column", 18),
                new SheetColumn("Needed", 10),
                new SheetColumn("What belongs into it", 90),
                new SheetColumn("Example", 26),
                new SheetColumn("Other headings that are understood", 90),
            ],
            [.. Columns.Select(column => (IReadOnlyList<object?>)
            [
                column.Title,
                column.IsRequired ? "Yes" : "Optional",
                column.Explanation,
                column.Example,
                string.Join(", ", column.OtherNames),
            ])]);

        return WorkbookWriter.Write([list, explanation], rowsToFill: ToolSheetReader.MaxRows);
    }

    /// <summary>Small letters, umlauts written out: the form in which words are compared.</summary>
    public static string Plain(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.Normalize(NormalizationForm.FormC).ToLowerInvariant()
            .Replace("ä", "ae", StringComparison.Ordinal)
            .Replace("ö", "oe", StringComparison.Ordinal)
            .Replace("ü", "ue", StringComparison.Ordinal)
            .Replace("ß", "ss", StringComparison.Ordinal);
    }

    /// <summary>
    /// A heading without what companies write differently: Werkzeug-Nr., WERKZEUG NR and Werkzeugnummer are the same, and
    /// so are Ø [mm] and Durchmesser. Every other word stays, because it can mean another thing: "Diameter (in)" holds
    /// inches, and "Durchmesser (Schaft)" is the shank.
    /// </summary>
    public static string HeadingKey(string heading)
    {
        string plain = Plain(heading)
            .Replace("ø", " durchmesser ", StringComparison.Ordinal)
            .Replace("⌀", " durchmesser ", StringComparison.Ordinal)
            .Replace("\"", " inch ", StringComparison.Ordinal)
            .Replace("#", " no ", StringComparison.Ordinal);

        List<string> words = [.. Words().Matches(plain).Select(match => match.Value)];
        if (words.Remove("mm"))
        {
            words.Remove("in"); // "in mm"
        }

        return string.Concat(words)
            .Replace("nummer", "nr", StringComparison.Ordinal)
            .Replace("number", "no", StringComparison.Ordinal);
    }

    [GeneratedRegex("[a-z0-9]+", RegexOptions.CultureInvariant)]
    private static partial Regex Words();
}
