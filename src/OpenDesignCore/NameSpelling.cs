using System.Text.Json;

namespace OpenDesignCore;

/// <summary>
/// What a refusal says about a name the caller gave and the tool does not
/// have: how the name is shown, and which declared name, if any, it is offered
/// in place of. The command line (<c>CommandOptions</c>) and the MCP server
/// (<c>McpArgumentNames</c>) refuse by the same rule, so the rule is here once.
/// </summary>
public static class NameSpelling
{
    /// <summary>The longest a given name is shown at; a longer one is cut.</summary>
    public const int NMaxShownLength = 64;

    /// <summary>
    /// The declared name the unknown one is offered in place of, or null. It
    /// is offered only when the unknown name is a declared name in another
    /// spelling (<c>_</c>, <c>-</c> and case ignored) and exactly one declared
    /// name matches (ADR-0029). A name that is merely close is not offered: a
    /// wrong suggestion is worse than none.
    /// </summary>
    public static string? StrSameNameOrNull(string strUnknown, IReadOnlyList<string> aDeclared)
    {
        static string StrFold(string strName) => strName.Replace("_", "").Replace("-", "").ToLowerInvariant();

        string strFolded = StrFold(strUnknown);
        string[] aSame = aDeclared.Where(strName => StrFold(strName) == strFolded).ToArray();
        return aSame.Length == 1 ? aSame[0] : null;
    }

    /// <summary>
    /// Text the caller gave, as a refusal shows it: quoted and escaped as a
    /// JSON string, so that a line break or a control character in it cannot
    /// forge a second line, and cut at <see cref="NMaxShownLength"/>. The cut
    /// never falls inside a two-unit character.
    /// </summary>
    public static string StrShown(string strGiven)
    {
        if (strGiven.Length <= NMaxShownLength) return JsonSerializer.Serialize(strGiven);

        int nCut = char.IsHighSurrogate(strGiven[NMaxShownLength - 1]) ? NMaxShownLength - 1 : NMaxShownLength;
        return JsonSerializer.Serialize(strGiven[..nCut] + "...");
    }
}
