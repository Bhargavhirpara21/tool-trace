using System.Globalization;
using System.Text.RegularExpressions;
using FluentValidation.Results;
using ToolTrace.Api.Common;
using ToolTrace.Domain.Common;
using ToolTrace.Domain.Tools;
using ToolTrace.Infrastructure.Spreadsheets;

namespace ToolTrace.Api.Features.Tools;

/// <summary>What a tool gets when the list says nothing about it. An empty value leaves the tool with a problem.</summary>
public sealed record ToolDefaults(ToolType? Type = null, decimal? MaxWearLimit = null, string? StorageBin = null);

/// <summary>The values with a default that a list leaves open for one tool.</summary>
[Flags]
public enum ToolGaps
{
    None = 0,
    Type = 1,
    MaxWearLimit = 2,
    StorageBin = 4,
}

/// <summary>One row of a tool list.</summary>
/// <param name="Row">The number Excel shows next to it.</param>
/// <param name="Tool">The tool as it would be added.</param>
/// <param name="Problems">Why it cannot be added; empty when it can.</param>
/// <param name="Gaps">What the list leaves open, whether or not there is a default for it.</param>
/// <param name="IsTypeFromName">Whether its type was read from its name.</param>
public sealed record ListedTool(
    int Row, CreateToolRequest Tool, IReadOnlyList<string> Problems, ToolGaps Gaps, bool IsTypeFromName);

/// <summary>A heading of the list and the column it was understood as.</summary>
public sealed record ReadColumn(string Title, string Heading);

/// <summary>A sheet with tools, as it was understood. Nobody has looked at the inventory yet.</summary>
/// <param name="Columns">Where each value comes from.</param>
/// <param name="IgnoredHeadings">The headings that mean nothing here.</param>
/// <param name="Tools">Every row below the headings with something in one of the columns.</param>
public sealed record ToolList(
    IReadOnlyList<ReadColumn> Columns, IReadOnlyList<string> IgnoredHeadings, IReadOnlyList<ListedTool> Tools);

/// <summary>
/// Reads the tools from a sheet (FR-11.4). Companies have made their lists for people and not for a program, so it looks
/// for the row with the headings, knows them in German and English, and takes numbers the way people write them. What it
/// does not understand becomes a problem of that row; it never guesses a value.
/// </summary>
public static partial class ToolSheetReader
{
    /// <summary>The most tools in one list. Everything is saved in one step, and somebody has to look at the result.</summary>
    public const int MaxRows = 5000;

    /// <summary>How far down the headings can be: lists often begin with a title, a date or a logo.</summary>
    private const int RowsToSearch = 20;

    private static readonly CreateToolValidator Validator = new();

    /// <summary>Whether the sheet has a row with headings of a tool list.</summary>
    public static bool HasHeadings(IEnumerable<SheetRow> rows) => FindHeadings(rows) is { IsToolList: true };

    /// <exception cref="DomainRuleViolationException">The sheet is no tool list; the message says what is missing.</exception>
    public static ToolList Read(string sheet, IEnumerable<SheetRow> rows, ToolDefaults defaults)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(defaults);

        Headings? headings = FindHeadings(rows);
        if (headings is not { IsToolList: true })
        {
            throw NoToolList(sheet, headings);
        }

        List<ListedTool> tools = [];
        foreach (SheetRow row in rows)
        {
            if (row.Number <= headings.Row
                || headings.Columns.Values.All(column => row[column].Kind == SheetCellKind.Empty))
            {
                continue;
            }

            if (tools.Count == MaxRows)
            {
                throw Unusable($"The sheet '{sheet}' has more than {MaxRows} rows. Split it into several sheets or files.");
            }

            tools.Add(new RowReader(row, headings.Columns).Read(defaults));
        }

        return tools.Count > 0
            ? new ToolList(
                [.. ToolSheet.Columns.Where(headings.Columns.ContainsKey)
                    .Select(column => new ReadColumn(column.Title, headings.Texts[headings.Columns[column]]))],
                [.. headings.Texts.Where(text => !headings.Columns.Values.Contains(text.Key)).Select(text => text.Value)],
                tools)
            : throw Unusable($"The sheet '{sheet}' has the headings of a tool list, but no tool below them.");
    }

    /// <summary>Of the first rows, the one in which the most headings are known.</summary>
    private static Headings? FindHeadings(IEnumerable<SheetRow> rows) =>
        rows.Take(RowsToSearch).Select(ReadHeadings).MaxBy(headings => headings.Columns.Count);

    private static Headings ReadHeadings(SheetRow row)
    {
        // When a list has a heading twice, the first one counts.
        Dictionary<string, int> columnOf = [];
        SortedDictionary<int, string> texts = [];
        foreach ((int column, SheetCell cell) in row.Cells.OrderBy(pair => pair.Key))
        {
            texts.Add(column, OneLine(cell.Text));

            // "Werkzeugnummer / Tool number", or both on a line of their own.
            foreach (string name in cell.Text.Split('/', '|', '\n').Prepend(cell.Text))
            {
                columnOf.TryAdd(ToolSheet.HeadingKey(name), column);
            }
        }

        Dictionary<ToolColumn, int> columns = [];
        foreach (ToolColumn column in ToolSheet.SearchOrder)
        {
            foreach (string key in column.Keys)
            {
                if (columnOf.TryGetValue(key, out int number) && !columns.ContainsValue(number))
                {
                    columns.Add(column, number);
                    break;
                }
            }
        }

        return new Headings(row.Number, columns, texts);
    }

    private static DomainRuleViolationException NoToolList(string sheet, Headings? closest)
    {
        if (closest is null || closest.Columns.Count < 2)
        {
            return Unusable($"The sheet '{sheet}' has no row with the headings of a tool list, such as Tool number, Name, " +
                "Type and Diameter (mm).");
        }

        string known = string.Join(", ", closest.Columns.Values.Order().Select(column => closest.Texts[column]));
        return Unusable($"The sheet '{sheet}' has no column with a number for each tool, called for example Tool number or " +
            $"Werkzeugnummer. Known headings are: {known}. If your tools have no numbers yet, add the column in Excel and " +
            "number them, for example T-0001, T-0002 and so on.");
    }

    private static DomainRuleViolationException Unusable(string message) => new(ToolRules.UnusableList, message);

    private static string OneLine(string text) => WhiteSpace().Replace(text, " ").Trim();

    /// <param name="Row">The number of the row they are in.</param>
    /// <param name="Columns">The columns that were understood, with their number in the sheet.</param>
    /// <param name="Texts">Every heading by the number of its column.</param>
    private sealed record Headings(
        int Row, IReadOnlyDictionary<ToolColumn, int> Columns, IReadOnlyDictionary<int, string> Texts)
    {
        /// <summary>One known word alone can stand in any row; the number of the tool is needed in any case.</summary>
        public bool IsToolList => Columns.Count >= 2 && Columns.ContainsKey(ToolSheet.ToolNumber);
    }

    /// <summary>Turns one row into a tool and collects what is wrong with it.</summary>
    private sealed class RowReader(SheetRow row, IReadOnlyDictionary<ToolColumn, int> columns)
    {
        private readonly List<(string Property, string Message)> _problems = [];

        private ToolGaps _gaps;

        public ListedTool Read(ToolDefaults defaults)
        {
            string number = BusinessNumber.Normalize(Text(ToolSheet.ToolNumber));
            string? name = Text(ToolSheet.Name);
            (ToolType? type, bool isFromName) = TypeOf(Text(ToolSheet.Type), name);
            decimal? diameter = Millimetres(ToolSheet.DiameterMm);
            decimal? wearLimit = Millimetres(ToolSheet.MaxWearLimit);
            string? bin = Text(ToolSheet.StorageBin);

            CreateToolRequest tool = new(
                number,
                name ?? "",
                type ?? OrDefault(ToolGaps.Type, ToolSheet.Type, defaults.Type),
                diameter,
                CoatingOf(Text(ToolSheet.Coating)),
                wearLimit ?? OrDefault(ToolGaps.MaxWearLimit, ToolSheet.MaxWearLimit, defaults.MaxWearLimit) ?? 0,
                bin ?? OrDefault(ToolGaps.StorageBin, ToolSheet.StorageBin, defaults.StorageBin) ?? "",
                Text(ToolSheet.Manufacturer),
                Text(ToolSheet.ArticleNumber));

            Require(ToolSheet.ToolNumber, number.Length > 0);
            Require(ToolSheet.Name, name is not null);
            Require(ToolSheet.Type, tool.Type is not null);
            // As long as the type is not known, nobody can say whether the tool needs a diameter.
            Require(ToolSheet.DiameterMm, diameter is not null || tool.Type is not { } known || !Tool.NeedsDiameter(known));
            Require(ToolSheet.MaxWearLimit, tool.MaxWearLimit != 0 || wearLimit is not null);
            Require(ToolSheet.StorageBin, tool.StorageBin.Length > 0);

            // The rules of the form and the API, for every value that could be read.
            foreach (ValidationFailure failure in Validator.Validate(tool).Errors)
            {
                if (!HasProblem(failure.PropertyName))
                {
                    _problems.Add((failure.PropertyName, failure.ErrorMessage));
                }
            }

            return new ListedTool(row.Number, tool, [.. _problems.Select(problem => problem.Message)], _gaps, isFromName);
        }

        private bool HasProblem(string property) => _problems.Exists(problem => problem.Property == property);

        private void Report(ToolColumn column, string message) => _problems.Add((column.Property, message));

        /// <summary>Reports a missing value, unless it is there and could not be read: that was reported already.</summary>
        private void Require(ToolColumn column, bool isThere)
        {
            if (!isThere && !HasProblem(column.Property))
            {
                Report(column, $"The {column.Noun} is missing.");
            }
        }

        private T? OrDefault<T>(ToolGaps gap, ToolColumn column, T? value)
        {
            // A value that is there and could not be read is a mistake in the list, and no gap to fill.
            if (HasProblem(column.Property))
            {
                return default;
            }

            _gaps |= gap;
            return value;
        }

        /// <summary>The cell, or null when it is empty, has only a dash, or cannot be read (which is reported).</summary>
        private SheetCell? Cell(ToolColumn column)
        {
            SheetCell cell = columns.TryGetValue(column, out int number) ? row[number] : SheetCell.Empty;
            switch (cell.Kind)
            {
                case SheetCellKind.Empty:
                case SheetCellKind.Text when cell.Text is "-" or "–" or "—":
                    return null;

                case SheetCellKind.Date:
                    Report(column, $"The {column.Noun} is a date or a time. Excel makes 8 May out of 8.5: format the column " +
                        "as text and type the value again.");
                    return null;

                case SheetCellKind.Error:
                    Report(column, $"The {column.Noun} cannot be read: {cell.Text}.");
                    return null;

                default:
                    return cell;
            }
        }

        private string? Text(ToolColumn column) => Cell(column) is { } cell ? OneLine(cell.Text) : null;

        private decimal? Millimetres(ToolColumn column)
        {
            if (Cell(column) is not { } cell)
            {
                return null;
            }

            if (cell.Kind == SheetCellKind.Number)
            {
                return Rounded(cell.Number);
            }

            if (LengthPattern().Match(OneLine(cell.Text)) is { Success: true } match
                && decimal.TryParse(match.Groups["number"].Value.Replace(',', '.'), NumberStyles.AllowDecimalPoint,
                    CultureInfo.InvariantCulture, out decimal value))
            {
                return Rounded(value);
            }

            Report(column, $"The {column.Noun} '{Shortened(cell.Text)}' is not a number in millimetres.");
            return null;
        }

        /// <summary>The type the list names. Without one, the name often tells; a type that is not known stays a problem.</summary>
        private (ToolType? Type, bool IsFromName) TypeOf(string? type, string? name)
        {
            if (type is null)
            {
                ToolType? fromName = name is null || HasProblem(ToolSheet.Type.Property) ? null : ToolTypeNames.Read(name);
                return (fromName, fromName is not null);
            }

            ToolType? read = ToolTypeNames.Read(type);
            if (read is null)
            {
                string known = string.Join(", ", Enum.GetValues<ToolType>().Select(ToolTypeNames.Write));
                Report(ToolSheet.Type, $"The type '{Shortened(type)}' is not known. The types are {known}.");
            }

            return (read, false);
        }

        private static string? CoatingOf(string? text) => text is not null && Uncoated().IsMatch(text) ? null : text;

        /// <summary>As exact as the database: a calculated 7.9375 is saved as 7.938.</summary>
        private static decimal Rounded(decimal value) => Math.Round(value, 3, MidpointRounding.AwayFromZero);

        private static string Shortened(string text) =>
            OneLine(text) is { Length: > 40 } longText ? longText[..40] + "…" : OneLine(text);
    }

    /// <summary>
    /// A length as people write it in a tool list: <c>6,8</c>, <c>Ø 6.8 mm</c>, the fit <c>10 H7</c> (10 mm) and the
    /// thread <c>M8x1,25 6H</c> (8 mm). Anything else, such as <c>6x50</c> or <c>1/4"</c>, is no diameter in millimetres.
    /// </summary>
    [GeneratedRegex("""
        ^(?:
            (?:ø|⌀|d\s*=?)?\s*(?<number>[0-9]*[.,]?[0-9]+)\s*(?:mm)?\s*(?:(?!x)[a-z]{1,2}[0-9]{1,2})?
          | m\s*(?<number>[0-9]*[.,]?[0-9]+)\s*(?:x\s*[0-9]*[.,]?[0-9]+)?\s*-?\s*(?:[0-9][a-z]{1,2})?
        )\z
        """, RegexOptions.IgnoreCase | RegexOptions.IgnorePatternWhitespace | RegexOptions.CultureInvariant)]
    private static partial Regex LengthPattern();

    [GeneratedRegex(@"^(?:ohne|keine|unbeschichtet|blank|none|uncoated)\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Uncoated();

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex WhiteSpace();
}
