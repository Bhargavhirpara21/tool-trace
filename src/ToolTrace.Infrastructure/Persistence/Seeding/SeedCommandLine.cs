namespace ToolTrace.Infrastructure.Persistence.Seeding;

/// <summary>
/// Parses the seeder's console entry point: <c>ToolTrace.Api seed</c> seeds the demo dataset,
/// <c>ToolTrace.Api seed --perf</c> the NFR-3 performance dataset. Exactly these two forms, nothing else.
/// </summary>
public static class SeedCommandLine
{
    public const string Command = "seed";
    public const string PerfOption = "--perf";

    /// <summary>
    /// Recognises the seed command at the start of <paramref name="args"/>. On success <paramref name="hostArgs"/>
    /// holds the arguments left for the host (e.g. <c>--environment Demo</c>); otherwise it is <paramref name="args"/>.
    /// </summary>
    public static bool TryParse(string[] args, out SeedDataset dataset, out string[] hostArgs)
    {
        dataset = SeedDataset.Demo;
        hostArgs = args;

        if (args.Length == 0 || !string.Equals(args[0], Command, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        string[] rest = args[1..];
        if (rest.Length > 0 && string.Equals(rest[0], PerfOption, StringComparison.OrdinalIgnoreCase))
        {
            dataset = SeedDataset.Perf;
            rest = rest[1..];
        }

        hostArgs = rest;
        return true;
    }
}
