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

    /// <summary>Host switches that may accompany the seed command; each takes exactly one value.</summary>
    private static readonly string[] HostSwitches = ["--environment", "--urls"];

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
            else if (HostSwitches.FirstOrDefault(s => IsSwitch(arg, s)) is { } hostSwitch)
            {
                if (arg.Contains('=', StringComparison.Ordinal))
                {
                    // --environment=Demo form: the value is part of the token.
                    if (arg.Length == hostSwitch.Length + 1)
                    {
                        error = $"'{hostSwitch}' requires a value.";
                        return true;
                    }

                    host.Add(arg);
                }
                else if (i + 1 < args.Length && !args[i + 1].StartsWith('-'))
                {
                    host.Add(arg);
                    host.Add(args[++i]);
                }
                else
                {
                    error = $"'{hostSwitch}' requires a value.";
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

    private static bool IsSwitch(string arg, string hostSwitch) =>
        string.Equals(arg, hostSwitch, StringComparison.OrdinalIgnoreCase)
        || arg.StartsWith(hostSwitch + "=", StringComparison.OrdinalIgnoreCase);
}
