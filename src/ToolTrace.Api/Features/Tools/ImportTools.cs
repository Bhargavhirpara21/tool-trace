using FluentValidation;
using Microsoft.EntityFrameworkCore;
using ToolTrace.Api.Common.Handlers;
using ToolTrace.Domain.Common;
using ToolTrace.Domain.Tools;
using ToolTrace.Infrastructure.Persistence;
using ToolTrace.Infrastructure.Spreadsheets;

namespace ToolTrace.Api.Features.Tools;

/// <summary>A tool list to look at, or to import.</summary>
/// <param name="File">The Excel or CSV file.</param>
/// <param name="Sheet">The sheet with the tools; null for the first one that has the headings of a tool list.</param>
/// <param name="Defaults">What a tool gets when the list says nothing about it.</param>
/// <param name="Save">Whether the new tools are added; otherwise this only says what would happen.</param>
public sealed record ImportToolsRequest(byte[] File, string? Sheet, ToolDefaults Defaults, bool Save);

/// <summary>What the list would change, or has changed.</summary>
/// <param name="Sheet">The sheet that was read.</param>
/// <param name="Sheets">Every sheet of the workbook.</param>
/// <param name="Columns">How the headings were understood.</param>
/// <param name="IgnoredHeadings">The headings that mean nothing here.</param>
/// <param name="New">The tools without a problem that are not in the inventory yet.</param>
/// <param name="AlreadyThere">How many rows have a number that is in the inventory. Those tools are never changed.</param>
/// <param name="Problems">What is wrong in the list, each with its rows.</param>
/// <param name="RowsWithProblems">How many rows cannot be imported.</param>
/// <param name="Gaps">For how many tools the list says nothing about a value that has a default. Added ones do not count.</param>
/// <param name="TypesFromNames">For how many new tools the type was read from the name.</param>
/// <param name="IsSaved">Whether the new tools are in the inventory now.</param>
public sealed record ImportToolsResponse(
    string Sheet,
    IReadOnlyList<string> Sheets,
    IReadOnlyList<ReadColumn> Columns,
    IReadOnlyList<string> IgnoredHeadings,
    IReadOnlyList<ListedTool> New,
    int AlreadyThere,
    IReadOnlyList<ListProblem> Problems,
    int RowsWithProblems,
    IReadOnlyDictionary<ToolGaps, int> Gaps,
    int TypesFromNames,
    bool IsSaved);

/// <summary>One mistake and the rows that have it, by the numbers Excel shows.</summary>
public sealed record ListProblem(string Message, IReadOnlyList<int> Rows);

public sealed class ImportToolsValidator : AbstractValidator<ImportToolsRequest>
{
    /// <summary>About 50 times what a list of 5000 tools needs without pictures.</summary>
    public const int MaxFileBytes = 5 * 1024 * 1024;

    public const string TooLarge =
        "The file is larger than 5 MB. Pictures make a workbook large: copy the rows with the tools into a new one.";

    public ImportToolsValidator()
    {
        RuleFor(request => request.File)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("The file is empty.")
            .Must(file => file.Length <= MaxFileBytes).WithMessage(TooLarge);
    }
}

/// <summary>
/// FR-11.4: the tools of an Excel or CSV list. The list can be imported as often as somebody wants: it only adds the tools that
/// are missing, so a corrected file brings in the rest. All of them are saved in one transaction, each with its row in
/// the change log.
/// </summary>
public sealed partial class ImportToolsHandler(ToolTraceDbContext db, ILogger<ImportToolsHandler> logger)
    : IHandler<ImportToolsRequest, ImportToolsResponse>
{
    public async Task<ImportToolsResponse> HandleAsync(ImportToolsRequest request, CancellationToken cancellationToken)
    {
        (string sheet, IReadOnlyList<string> sheets, ToolList list) = Read(request);

        string[] numbers = [.. list.Tools.Select(listed => listed.Tool.ToolNumber).Distinct()];
        HashSet<string> taken = [.. await db.Tools
            .Where(tool => numbers.Contains(tool.ToolNumber))
            .Select(tool => tool.ToolNumber)
            .ToListAsync(cancellationToken)];

        List<ListedTool> missing = [.. list.Tools.Where(listed => !taken.Contains(listed.Tool.ToolNumber))];
        List<ListedTool> added = [];
        List<ListedTool> refused = [];
        List<(string Message, int Row)> problems = [];
        HashSet<string> listedNumbers = [];
        foreach (ListedTool listed in missing)
        {
            bool isRepeated = listed.Tool.ToolNumber.Length > 0 && !listedNumbers.Add(listed.Tool.ToolNumber);
            if (isRepeated)
            {
                problems.Add(("The tool number is further up in the list already. Every tool needs a number of its own.", listed.Row));
            }

            problems.AddRange(listed.Problems.Select(problem => (problem, listed.Row)));
            (isRepeated || listed.Problems.Count > 0 ? refused : added).Add(listed);
        }

        if (request.Save && added.Count > 0)
        {
            await SaveAsync(added, cancellationToken);
        }

        return new ImportToolsResponse(
            sheet,
            sheets,
            list.Columns,
            list.IgnoredHeadings,
            added,
            AlreadyThere: list.Tools.Count - missing.Count,
            [.. problems.GroupBy(problem => problem.Message, (message, rows) =>
                new ListProblem(message, [.. rows.Select(problem => problem.Row)]))],
            RowsWithProblems: refused.Count,
            new[] { ToolGaps.Type, ToolGaps.MaxWearLimit, ToolGaps.StorageBin }
                .ToDictionary(gap => gap, gap => (request.Save ? refused : missing).Count(listed => listed.Gaps.HasFlag(gap))),
            TypesFromNames: added.Count(listed => listed.IsTypeFromName),
            IsSaved: request.Save);
    }

    private (string Sheet, IReadOnlyList<string> Sheets, ToolList List) Read(ImportToolsRequest request)
    {
        try
        {
            using WorkbookReader workbook = WorkbookReader.Open(request.File);
            string sheet = workbook.Sheets.FirstOrDefault(name => name == request.Sheet)
                ?? workbook.Sheets.FirstOrDefault(name => ToolSheetReader.HasHeadings(workbook.Rows(name)))
                ?? workbook.Sheets.FirstOrDefault()
                ?? throw new UnreadableWorkbookException("The workbook has no sheet that can be seen.");

            return (sheet, workbook.Sheets, ToolSheetReader.Read(sheet, workbook.Rows(sheet), request.Defaults));
        }
        catch (UnreadableWorkbookException exception)
        {
            if (exception.InnerException is { } reason)
            {
                LogUnreadable(reason);
            }

            throw new DomainRuleViolationException(ToolRules.UnusableList, exception.Message);
        }
    }

    private async Task SaveAsync(IEnumerable<ListedTool> added, CancellationToken cancellationToken)
    {
        db.Tools.AddRange(added.Select(listed => listed.Tool.ToTool()));
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.IsUniqueKeyViolation())
        {
            throw new DomainRuleViolationException(ToolRules.DuplicateToolNumber,
                "Someone else has just added a tool with one of these numbers. Nothing was imported; please try again.");
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "An uploaded tool list could not be read")]
    private partial void LogUnreadable(Exception exception);
}
