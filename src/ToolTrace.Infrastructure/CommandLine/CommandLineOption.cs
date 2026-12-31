namespace ToolTrace.Infrastructure.CommandLine;

/// <summary>
/// Reads options that take exactly one value, written as <c>--name value</c> or <c>--name=value</c>, for the one-shot
/// commands of the executable. A missing value is an error, never a silent default.
/// </summary>
public static class CommandLineOption
{
    /// <summary>Host switches that may accompany every command.</summary>
    private static readonly string[] HostSwitches = ["--environment", "--urls"];

    /// <summary>
    /// Reads the option <paramref name="name"/> at <paramref name="index"/>. Returns false when something else stands
    /// there. Otherwise the index moves to the option's last token, and either <paramref name="value"/> or
    /// <paramref name="error"/> is set.
    /// </summary>
    public static bool TryRead(string[] args, ref int index, string name, out string? value, out string? error)
    {
        ArgumentNullException.ThrowIfNull(args);
        (value, error) = (null, null);
        string token = args[index];

        if (string.Equals(token, name, StringComparison.OrdinalIgnoreCase))
        {
            if (index + 1 < args.Length && args[index + 1].Length > 0 && !args[index + 1].StartsWith('-'))
            {
                value = args[++index];
                return true;
            }
        }
        else if (token.StartsWith(name + "=", StringComparison.OrdinalIgnoreCase))
        {
            if (token.Length > name.Length + 1)
            {
                value = token[(name.Length + 1)..];
                return true;
            }
        }
        else
        {
            return false;
        }

        error = $"'{name}' requires a value.";
        return true;
    }

    /// <summary>
    /// Takes a host switch such as <c>--environment Demo</c> over into <paramref name="hostArgs"/>, unchanged. Returns
    /// false when something else stands at <paramref name="index"/>.
    /// </summary>
    public static bool TryTakeHostSwitch(string[] args, ref int index, List<string> hostArgs, out string? error)
    {
        ArgumentNullException.ThrowIfNull(hostArgs);
        int start = index;
        foreach (string name in HostSwitches)
        {
            if (TryRead(args, ref index, name, out string? value, out error))
            {
                if (value is not null)
                {
                    hostArgs.AddRange(args[start..(index + 1)]);
                }

                return true;
            }
        }

        error = null;
        return false;
    }
}
