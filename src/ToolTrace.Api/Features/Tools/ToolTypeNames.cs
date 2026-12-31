using System.Text.RegularExpressions;
using ToolTrace.Domain.Tools;

namespace ToolTrace.Api.Features.Tools;

/// <summary>
/// The kinds of tools in words, for Excel lists: written in one way, read in many. It says nothing rather than something
/// wrong: a tool holder is no insert, only because its name mentions one, and a word that is not known here is not
/// simply <see cref="ToolType.Other"/>.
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
        ("senker", ToolType.Other),
        ("countersink", ToolType.Other),
        ("counterbore", ToolType.Other),
        ("meissel", ToolType.Other),
        ("drehstahl", ToolType.Other),
        ("drehstaehle", ToolType.Other),
        ("stechstahl", ToolType.Other),
        ("stechstaehle", ToolType.Other),
        ("stechschwert", ToolType.Other),
        ("drehwerkzeug", ToolType.Other),
        ("drehwerkzeuge", ToolType.Other),
        ("bohrstange", ToolType.Other),
    ];

    /// <summary>
    /// How the words end that name what belongs to a tool. They often carry its name: Bohrfutter, Fräseraufnahme. In a
    /// list they are a tool of their own, of the type Other.
    /// </summary>
    private static readonly string[] Accessories =
    [
        "halter", "holder", "futter", "chuck", "aufnahme", "arbor", "dorn", "dorne", "adapter", "huelse", "sleeve",
        "spannzange", "collet", "verlaengerung", "extension", "schraube", "screw", "schluessel", "key", "spannmittel",
        "zubehoer", "accessory", "accessories",
    ];

    public static string Write(ToolType type) => type == ToolType.EndMill ? "End mill" : type.ToString();

    /// <summary>The kind of tool that <paramref name="text"/> names, or null when it names none or more than one.</summary>
    /// <param name="text">A type (<c>VHM-Schaftfräser</c>, <c>Taps</c>) or the name of a tool (<c>Bohrer 6,8 für Kernloch M8</c>).</param>
    public static ToolType? Read(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        // What follows says what the tool is for or what it carries: Fräser mit Wendeplatten, Halter für Wendeplatten.
        string plain = Purpose().Replace(ToolSheet.Plain(text), "");
        if (NothingElse().IsMatch(plain))
        {
            return ToolType.Other;
        }

        plain = SplitTap().Replace(plain, "gewinde");
        plain = SplitCountersink().Replace(plain, "senker");
        plain = SplitTurningTool().Replace(plain, "drehwerkzeug");
        plain = SplitAccessory().Replace(plain, "-");

        string[][] phrases = [.. Separators().Split(plain)
            .Select(phrase => Words().Matches(phrase).Select(match => match.Value.Trim('-')).ToArray())];
        ToolType[] types = [.. phrases.Select(TypeOf).OfType<ToolType>().Distinct()];
        return types.Length switch
        {
            1 => types[0],

            // Only when no tool is named beside it: "Wendeplattenbohrer, Weldon-Aufnahme" is a drill.
            0 when phrases.Any(NamesOnlyAnAccessory) => ToolType.Other,
            _ => null,
        };
    }

    /// <summary>The kind that one phrase names. In English the last word decides: a tap drill is a drill.</summary>
    private static ToolType? TypeOf(string[] words) =>
        words.Any(IsAccessory)
            ? null
            : words.Reverse().Select(TypeOfWord).FirstOrDefault(type => type is not null);

    /// <summary>"Bohrer Aufnahme" can be a drill and its shank as well as a holder for drills, so it is not known.</summary>
    private static bool NamesOnlyAnAccessory(string[] words) =>
        words.Any(IsAccessory) && !words.Any(word => !IsAccessory(word) && TypeOfWord(word) is not null);

    private static bool IsAccessory(string word) =>
        word.Split('-').Any(part => Accessories.Any(ending => EndsWith(part, ending)));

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

    /// <summary>In the singular or the plural: drills, Reibahlen.</summary>
    private static bool EndsWith(string word, string ending) =>
        word.EndsWith(ending, StringComparison.Ordinal)
        || (word.Length > 0 && word[^1] is 's' or 'n' && word.AsSpan(0, word.Length - 1).EndsWith(ending, StringComparison.Ordinal));

    [GeneratedRegex(@"\b(?:fuer|for|mit|with|zum|zu)\b.*", RegexOptions.CultureInvariant | RegexOptions.Singleline)]
    private static partial Regex Purpose();

    /// <summary>A text that says "something else" and nothing more: Sonstiges, Andere Werkzeuge, Misc.</summary>
    [GeneratedRegex("""
        ^\s*(?: sonstige[rs]? | andere[rs]? | divers(?:e[rs]?)? | others? | misc(?:ellaneous)? )
        (?:\s+(?: werkzeuge? | tools? ))?[\s.]*\z
        """, RegexOptions.IgnorePatternWhitespace | RegexOptions.CultureInvariant)]
    private static partial Regex NothingElse();

    /// <summary>"Gewinde Bohrer" in two words is still a tap.</summary>
    [GeneratedRegex(@"\bgewinde\s+(?=bohrer|former|furcher|schneider)", RegexOptions.CultureInvariant)]
    private static partial Regex SplitTap();

    /// <summary>A countersink cutter is no milling cutter.</summary>
    [GeneratedRegex(@"\bcounter(?:sink|bore|sinking|boring)[\s-]+(?:cutter|tool)s?\b", RegexOptions.CultureInvariant)]
    private static partial Regex SplitCountersink();

    /// <summary>English names of turning tools, whose words say nothing one by one: turning tool, boring bar.</summary>
    [GeneratedRegex(@"\b(?:turning|lathe|threading|grooving|parting|cut-?off|boring)[\s-]+(?:tool|bar|blade)s?\b",
        RegexOptions.CultureInvariant)]
    private static partial Regex SplitTurningTool();

    /// <summary>
    /// English writes in two words what is one: an end mill holder is a holder, and a drill chuck a chuck. An end mill
    /// "screw-in" is still an end mill, so that one stays as it is.
    /// </summary>
    [GeneratedRegex(@"\s+(?=(?:holder|chuck|arbor|sleeve|collet|extension|screw|key)s?(?![a-z-]))", RegexOptions.CultureInvariant)]
    private static partial Regex SplitAccessory();

    [GeneratedRegex(@"[/,;+&|]|\b(?:und|and|oder|or)\b", RegexOptions.CultureInvariant)]
    private static partial Regex Separators();

    [GeneratedRegex("[a-z-]+", RegexOptions.CultureInvariant)]
    private static partial Regex Words();
}
