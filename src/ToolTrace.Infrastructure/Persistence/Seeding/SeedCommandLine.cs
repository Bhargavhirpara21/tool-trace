using ToolTrace.Infrastructure.CommandLine;

namespace ToolTrace.Infrastructure.Persistence.Seeding;

/// <summary>
/// Parses the seeder's console entry point: <c>ToolTrace.Api seed</c> seeds the demo dataset,
/// <c>ToolTrace.Api seed --perf</c> the NFR-3 performance dataset. Exactly these two datasets, nothing else:
/// a mistyped or unknown argument is an error, never silently ignored, so a seeder job cannot report success
/// while loading the wrong data.
/// </summary>
public static class SeedCommandLine
{
    public const string Command = "seed";
    public const string PerfOption = "--perf";

    public const string Usage =
        "Usage: ToolTrace.Api seed [--perf] [--environment <name>] [--urls <urls>]\n" +
        "  seed           apply pending migrations and seed the demo dataset (only into an empty database)\n" +
        "  seed --perf    apply pending migrations and add the NFR-3 performance dataset (idempotent)";

    /// <summary>
    /// Recognises the seed command at the start of <paramref name="args"/>. Returns <see langword="false"/> when
    /// the arguments are not a seed command (the web host starts normally with <paramref name="hostArgs"/> =
    /// <paramref name="args"/>). Returns <see langword="true"/> for a seed command; then either
    /// <paramref name="error"/> describes why the arguments are invalid, or it is <see langword="null"/> and
    /// <paramref name="hostArgs"/> holds the host switches that follow (e.g. <c>--environment Demo</c>).
    /// <c>--perf</c> may appear anywhere after <c>seed</c>.
    /// </summary>
    public static bool TryParse(string[] args, out SeedDataset dataset, out string[] hostArgs, out string? error)
    {
        dataset = SeedDataset.Demo;
        hostArgs = args;
        error = null;

        if (args.Length == 0 || !string.Equals(args[0], Command, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        List<string> host = [];
        bool perf = false;

        for (int i = 1; i < args.Length; i++)
        {
            string arg = args[i];

            if (string.Equals(arg, PerfOption, StringComparison.OrdinalIgnoreCase))
            {
                if (perf)
                {
                    error = $"'{PerfOption}' was given more than once.";
                    return true;
                }

                perf = true;
            }
            else if (CommandLineOption.TryTakeHostSwitch(args, ref i, host, out error))
            {
                if (error is not null)
                {
                    return true;
                }
            }
            else
            {
                error = $"Unrecognised argument '{arg}'.";
                return true;
            }
        }

        dataset = perf ? SeedDataset.Perf : SeedDataset.Demo;
        hostArgs = [.. host];
        return true;
    }
}
