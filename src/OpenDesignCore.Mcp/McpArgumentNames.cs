using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Server;

namespace OpenDesignCore.Mcp;

/// <summary>
/// Refuses a tool call that carries an argument name the tool does not declare,
/// or that leaves out one the tool requires.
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
/// <para>
/// A call that leaves a required argument out never reaches the tool method
/// either: the SDK fails to bind it and answers "An error occurred invoking
/// '...'." with no reason. Measured 2026-12-21 on the server built at
/// <c>e052b57</c>: <c>run_enclosure</c> with only <c>voxelMm</c> got that
/// sentence, while the server's own log named <c>partId</c>. The same schema
/// lists which arguments are required, so the same filter names every one a
/// call lacks (ADR-0031).
/// </para>
/// </remarks>
public static class McpArgumentNames
{
    /// <summary>Longest piece of a caller's argument name a refusal repeats.</summary>
    public const int NMaxShownNameLength = NameSpelling.NMaxShownLength;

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
            if (oContext.MatchedPrimitive is McpServerTool oTool)
            {
                string[] aGiven = oContext.Params?.Arguments?.Keys.ToArray() ?? [];
                JsonElement oSchema = oTool.ProtocolTool.InputSchema;
                Check(oTool.ProtocolTool.Name, aGiven, AStrDeclared(oSchema));
                CheckRequired(oTool.ProtocolTool.Name, aGiven, AStrRequired(oSchema));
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

    /// <summary>The argument names a tool's input schema marks required, in the schema's order.</summary>
    public static IReadOnlyList<string> AStrRequired(JsonElement oInputSchema) =>
        oInputSchema.ValueKind == JsonValueKind.Object
        && oInputSchema.TryGetProperty("required", out JsonElement oRequired)
        && oRequired.ValueKind == JsonValueKind.Array
            ? oRequired.EnumerateArray()
                .Where(oName => oName.ValueKind == JsonValueKind.String)
                .Select(oName => oName.GetString()!)
                .ToArray()
            : [];

    /// <summary>
    /// Throws a <see cref="McpGuardException"/> that names every required
    /// argument the call does not carry, in the schema's order. An argument
    /// counts as given when its name is in the call, whatever its value: a
    /// value of the wrong type is a different fault, and this does not judge it.
    /// </summary>
    public static void CheckRequired(string strTool, IEnumerable<string> aGiven, IReadOnlyList<string> aRequired)
    {
        string[] aMissing = aRequired
            .Where(strName => !aGiven.Contains(strName, StringComparer.Ordinal))
            .ToArray();
        if (aMissing.Length == 0) return;

        throw new McpGuardException(
            $"{strTool} needs {string.Join(", ", aMissing)}, which the call did not give. "
            + "Nothing was run: a required argument takes no default.");
    }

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
                ? $"{NameSpelling.StrShown(strName)} (did you mean {NameSpelling.StrShown(strSuggestion)}?)"
                : NameSpelling.StrShown(strName));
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
    /// too when more than one declared name matches. The rule itself is
    /// <see cref="NameSpelling.StrSameNameOrNull"/>, which the command line
    /// uses for an option it does not have (ADR-0030).
    /// </remarks>
    public static string? StrSuggestionOrNull(string strUnknown, IReadOnlyList<string> aDeclared) =>
        NameSpelling.StrSameNameOrNull(strUnknown, aDeclared);
}
