using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Server;

namespace OpenDesignCore.Mcp;

/// <summary>
/// Refuses a tool call that carries an argument name the tool does not declare.
/// </summary>
/// <remarks>
/// The SDK binds arguments to a tool method's parameters by exact name and
/// drops every other name without a word. Measured 2026-12-20 on the server
/// built at <c>f480eb9</c>: <c>run_enclosure</c> called with
/// <c>clearance_mm: 0.9</c> returned the same artifact hash as the call with
/// no clearance at all, and <c>list_parts</c> with <c>includeReason: true</c>
/// or <c>IncludeReasons: true</c> returned the answer without reasons. No
/// error either time. A run made at a default the caller did not ask for is
/// silent degradation, so the call is refused before the tool runs.
/// <para>
/// The names a tool declares are read from its own input schema, the one
/// <c>tools/list</c> publishes, so the check and the advertised contract are
/// one list. A request filter is the one place that still holds the caller's
/// names: by the time the tool method runs, the SDK has dropped them.
/// </para>
/// </remarks>
public static class McpArgumentNames
{
    /// <summary>Longest piece of a caller's argument name a refusal repeats.</summary>
    public const int NMaxShownNameLength = 64;

    /// <summary>Most unknown names a refusal lists before it counts the rest.</summary>
    public const int NMaxShownNames = 8;

    /// <summary>
    /// Adds the check to a server: every <c>tools/call</c> passes through it
    /// before the tool runs. A call to a tool the server does not have is left
    /// to the SDK, which answers it with its own "Unknown tool" error.
    /// </summary>
    public static IMcpServerBuilder WithDeclaredArgumentNamesOnly(this IMcpServerBuilder oBuilder) =>
        oBuilder.WithRequestFilters(oFilters => oFilters.AddCallToolFilter(oNext => async (oContext, oCancel) =>
        {
            if (oContext.MatchedPrimitive is McpServerTool oTool && oContext.Params?.Arguments is { Count: > 0 } oArguments)
            {
                Check(oTool.ProtocolTool.Name, oArguments.Keys, AStrDeclared(oTool.ProtocolTool.InputSchema));
            }
            return await oNext(oContext, oCancel);
        }));

    /// <summary>The argument names a tool's input schema declares, in the schema's order.</summary>
    public static IReadOnlyList<string> AStrDeclared(JsonElement oInputSchema) =>
        oInputSchema.ValueKind == JsonValueKind.Object
        && oInputSchema.TryGetProperty("properties", out JsonElement oProperties)
        && oProperties.ValueKind == JsonValueKind.Object
            ? oProperties.EnumerateObject().Select(oProperty => oProperty.Name).ToArray()
            : [];

    /// <summary>
    /// Throws a <see cref="McpGuardException"/> when any given argument is
    /// one the tool does not declare. It names the first
    /// <see cref="NMaxShownNames"/> in ordinal order and counts the rest.
    /// Names are compared exactly, as the SDK
    /// compares them: <c>PartId</c> is not <c>partId</c>.
    /// </summary>
    public static void Check(string strTool, IEnumerable<string> aGiven, IReadOnlyList<string> aDeclared)
    {
        string[] aUnknown = aGiven
            .Where(strName => !aDeclared.Contains(strName, StringComparer.Ordinal))
            .OrderBy(strName => strName, StringComparer.Ordinal)
            .ToArray();
        if (aUnknown.Length == 0) return;

        IEnumerable<string> aShown = aUnknown.Take(NMaxShownNames).Select(strName =>
            StrSuggestionOrNull(strName, aDeclared) is string strSuggestion
                ? $"{StrShown(strName)} (did you mean {StrShown(strSuggestion)}?)"
                : StrShown(strName));
        string strMore = aUnknown.Length > NMaxShownNames
            ? $" and {aUnknown.Length - NMaxShownNames} more"
            : "";
        string strDeclared = aDeclared.Count == 0
            ? $"{strTool} takes no arguments."
            : $"Its arguments are: {string.Join(", ", aDeclared)}.";
        throw new McpGuardException(
            $"{strTool} has no argument {string.Join(", ", aShown)}{strMore}. {strDeclared} "
            + "Nothing was run: an argument the tool does not read would be dropped, "
            + "and the tool would use its default in place of the value sent.");
    }

    /// <summary>
    /// The declared name that is the unknown one in another spelling, or null.
    /// Two names are the same spelling apart when they are equal once
    /// <c>_</c> and <c>-</c> are removed and case is ignored:
    /// <c>clearance_mm</c> and <c>ClearanceMm</c> are both <c>clearanceMm</c>.
    /// The call is refused either way; this only chooses the words of the refusal.
    /// </summary>
    /// <remarks>
    /// Nothing nearer than that is offered. A nearest-name guess can point at
    /// a different argument (<c>boardHolePitchXMm</c> and
    /// <c>boardHolePitchYMm</c> are one letter apart), and a caller that
    /// follows a wrong guess puts its value where it does not belong. Null
    /// too when more than one declared name matches.
    /// </remarks>
    public static string? StrSuggestionOrNull(string strUnknown, IReadOnlyList<string> aDeclared)
    {
        static string StrFold(string strName) => strName.Replace("_", "").Replace("-", "").ToLowerInvariant();

        string strFolded = StrFold(strUnknown);
        string[] aSame = aDeclared.Where(strName => StrFold(strName) == strFolded).ToArray();
        return aSame.Length == 1 ? aSame[0] : null;
    }

    /// <summary>
    /// A caller's name as a refusal repeats it: cut to
    /// <see cref="NMaxShownNameLength"/> and written as a JSON string, so a
    /// name holding a line break or a quote cannot pass for part of the message.
    /// The cut steps back one unit when it would keep half of a two-unit
    /// character; measured, the serializer writes that half as <c>\uFFFD</c>.
    /// </summary>
    private static string StrShown(string strName)
    {
        if (strName.Length <= NMaxShownNameLength) return JsonSerializer.Serialize(strName);

        int nCut = char.IsHighSurrogate(strName[NMaxShownNameLength - 1]) ? NMaxShownNameLength - 1 : NMaxShownNameLength;
        return JsonSerializer.Serialize(strName[..nCut] + "...");
    }
}
