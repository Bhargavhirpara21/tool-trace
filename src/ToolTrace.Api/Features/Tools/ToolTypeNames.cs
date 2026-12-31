using System.Text.RegularExpressions;
using ToolTrace.Domain.Tools;

namespace ToolTrace.Api.Features.Tools;

/// <summary>
/// The kinds of tools in words, for Excel lists: written in one way, read in many. It says nothing rather than something
/// wrong: a tool holder is no insert, only because its name mentions one.
/// </summary>
public static partial class ToolTypeNames
{
    /// <summary>
    /// How the words end that name a kind of tool. The end decides in German (Schaftfräser, Maschinenreibahle). The first
    /// match counts, so the taps come before the drills: a Gewindebohrer is no Bohrer.
    /// </summary>
    private static readonly (string Ending, ToolType Type)[] Endings =
    [
        ("gewindebohrer", ToolType.Tap),
        ("gewindeformer", ToolType.Tap),
        ("gewindefurcher", ToolType.Tap),
        ("gewindeschneider", ToolType.Tap),
        ("tap", ToolType.Tap),
        ("bohrer", ToolType.Drill),
        ("drill", ToolType.Drill),
        ("fraeser", ToolType.EndMill),
        ("mill", ToolType.EndMill),
        ("cutter", ToolType.EndMill),
        ("reibahle", ToolType.Reamer),
        ("reamer", ToolType.Reamer),
        ("wendeplatte", ToolType.Insert),
        ("schneidplatte", ToolType.Insert),
        ("stechplatte", ToolType.Insert),
        ("wsp", ToolType.Insert),
        ("insert", ToolType.Insert),
    ];

    /// <summary>Things that belong to a tool and carry its name.</summary>
    private static readonly string[] Accessories =
    [
        "halter", "holder", "futter", "chuck", "aufnahme", "arbor", "dorn", "adapter", "huelse", "sleeve", "schraube",
        "screw", "schluessel", "key",
    ];

    public static string Write(ToolType type) => type == ToolType.EndMill ? "End mill" : type.ToString();

    /// <summary>The kind of tool that <paramref name="text"/> names, or null when it names none or more than one.</summary>
    /// <param name="text">A type (<c>VHM-Schaftfräser</c>, <c>Taps</c>) or the name of a tool (<c>Bohrer 6,8 für Kernloch M8</c>).</param>
    public static ToolType? Read(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        // What follows says what the tool is for or what it carries: Fräser mit Wendeplatten, Halter für Wendeplatten.
        string plain = Purpose().Replace(ToolSheet.Plain(text), "");
        plain = SplitTap().Replace(plain, "gewinde");

        ToolType[] types = [.. Separators().Split(plain).Select(TypeOf).OfType<ToolType>().Distinct()];
        return types.Length == 1 ? types[0] : null;
    }

    /// <summary>The kind that one phrase names. In English the last word decides: a tap drill is a drill.</summary>
    private static ToolType? TypeOf(string phrase)
    {
        string[] words = [.. Words().Matches(phrase).Select(match => match.Value.Trim('-'))];
        if (words.SelectMany(word => word.Split('-')).Any(word => EndsWithAny(word, Accessories)))
        {
            return null;
        }

        return words.Reverse().Select(TypeOfWord).FirstOrDefault(type => type is not null);
    }

    /// <summary>First as one word (Gewinde-Bohrer, End-mill), then by its parts (Fräser-VHM).</summary>
    private static ToolType? TypeOfWord(string word) =>
        TypeByEnding(word.Replace("-", "", StringComparison.Ordinal))
        ?? word.Split('-').Reverse().Select(TypeByEnding).FirstOrDefault(type => type is not null);

    private static ToolType? TypeByEnding(string word)
    {
        foreach ((string ending, ToolType type) in Endings)
        {
            if (EndsWith(word, ending))
            {
                return type;
            }
        }

        return null;
    }

    private static bool EndsWithAny(string word, string[] endings) => endings.Any(ending => EndsWith(word, ending));

    /// <summary>In the singular or the plural: drills, Reibahlen.</summary>
    private static bool EndsWith(string word, string ending) =>
        word.EndsWith(ending, StringComparison.Ordinal)
        || (word.Length > 0 && word[^1] is 's' or 'n' && word.AsSpan(0, word.Length - 1).EndsWith(ending, StringComparison.Ordinal));

    [GeneratedRegex(@"\b(?:fuer|for|mit|with|zum|zu)\b.*", RegexOptions.CultureInvariant | RegexOptions.Singleline)]
    private static partial Regex Purpose();

    /// <summary>"Gewinde Bohrer" in two words is still a tap.</summary>
    [GeneratedRegex(@"\bgewinde\s+(?=bohrer|former|furcher|schneider)", RegexOptions.CultureInvariant)]
    private static partial Regex SplitTap();

    [GeneratedRegex(@"[/,;+&|]|\b(?:und|and|oder|or)\b", RegexOptions.CultureInvariant)]
    private static partial Regex Separators();

    [GeneratedRegex("[a-z-]+", RegexOptions.CultureInvariant)]
    private static partial Regex Words();
}
