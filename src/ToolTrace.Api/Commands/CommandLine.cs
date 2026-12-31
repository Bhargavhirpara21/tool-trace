using ToolTrace.Infrastructure.CommandLine;
using ToolTrace.Infrastructure.Persistence.Seeding;

namespace ToolTrace.Api.Commands;

/// <summary>A one-shot task the executable does instead of starting the web application.</summary>
public abstract record Command;

/// <param name="Dataset">Which demo data to load.</param>
public sealed record SeedCommand(SeedDataset Dataset) : Command;

/// <param name="AdminEmail">Whose account becomes the first Admin; null when the configuration should say it.</param>
public sealed record SetupCommand(string? AdminEmail) : Command;

/// <param name="Email">The account that gets a new start password.</param>
public sealed record ResetPasswordCommand(string Email) : Command;

/// <summary>
/// The executable's arguments. The command is stripped before the host parses the rest, so what follows it (for example
/// <c>--environment Demo</c>) still configures the host. A mistyped command or option is an error, so that a job in a
/// deployment cannot report success after doing something else.
/// </summary>
/// <param name="Command">The task, or null to start the web application.</param>
/// <param name="HostArgs">What is left for the host.</param>
/// <param name="Error">Why the arguments are invalid.</param>
public sealed record CommandLine(Command? Command, string[] HostArgs, string? Error = null)
{
    public const string Setup = "setup";

    public const string AdminEmailOption = "--admin-email";

    public const string ResetPassword = "reset-password";

    public const string EmailOption = "--email";

    public const string Usage =
        "Usage: ToolTrace.Api [command] [--environment <name>] [--urls <urls>]\n" +
        "  (no command)                       start the web application\n" +
        "  setup [--admin-email <address>]    update the database and create the first administrator, if there is none\n" +
        "                                     (the address can also come from Setup:AdminEmail)\n" +
        "  reset-password --email <address>   give an account a new start password, when no administrator can do it\n" +
        "  seed                               Development and Demo: load the demo data into an empty database\n" +
        "  seed --perf                        Development and Demo: add the performance data";

    public static CommandLine Parse(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);

        if (SeedCommandLine.TryParse(args, out SeedDataset dataset, out string[] hostArgs, out string? error))
        {
            return error is null ? new CommandLine(new SeedCommand(dataset), hostArgs) : new CommandLine(null, [], error);
        }

        // Only options: the host knows them, or ignores them.
        if (args.Length == 0 || args[0].StartsWith('-') || args[0].StartsWith('/') || args[0].Contains('=', StringComparison.Ordinal))
        {
            return new CommandLine(null, args);
        }

        if (string.Equals(args[0], Setup, StringComparison.OrdinalIgnoreCase))
        {
            return ParseOption(args, AdminEmailOption, email => new SetupCommand(email));
        }

        if (string.Equals(args[0], ResetPassword, StringComparison.OrdinalIgnoreCase))
        {
            CommandLine line = ParseOption(args, EmailOption, email => new ResetPasswordCommand(email ?? ""));
            return line is { Error: null, Command: ResetPasswordCommand { Email: "" } }
                ? new CommandLine(null, [], $"'{ResetPassword}' needs '{EmailOption} <address>'.")
                : line;
        }

        return new CommandLine(null, [], $"Unknown command '{args[0]}'.");
    }

    /// <summary>A command with one option of its own, next to the host's switches.</summary>
    private static CommandLine ParseOption(string[] args, string option, Func<string?, Command> command)
    {
        List<string> host = [];
        string? value = null;
        for (int i = 1; i < args.Length; i++)
        {
            string token = args[i];
            if (CommandLineOption.TryRead(args, ref i, option, out string? given, out string? error))
            {
                if (error is null && value is not null)
                {
                    error = $"'{option}' was given more than once.";
                }

                value = given;
            }
            else if (!CommandLineOption.TryTakeHostSwitch(args, ref i, host, out error))
            {
                error = $"Unrecognised argument '{token}'.";
            }

            if (error is not null)
            {
                return new CommandLine(null, [], error);
            }
        }

        return new CommandLine(command(value), [.. host]);
    }
}
