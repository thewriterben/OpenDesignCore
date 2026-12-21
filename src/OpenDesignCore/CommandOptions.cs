using System.Diagnostics.CodeAnalysis;

namespace OpenDesignCore;

/// <summary>
/// Reads the words after a command into its options, and refuses, before the
/// command does anything, a word the command would not have read (ADR-0030).
/// </summary>
/// <remarks>
/// <para>
/// Until 2026-12-21 eleven commands each ran the same loop over pairs of
/// words. It stored any <c>--name value</c> without asking whether the command
/// reads that name, it never looked at the last word when the count was odd,
/// and a second value for one name replaced the first. Measured at
/// <c>a202f171</c> with <c>run-calibration-block</c>: <c>--xmm 30</c> built the
/// default 40 mm block and exited 0; so did a trailing <c>--x-mm</c> with no
/// value; <c>--x-mm 30 --x-mm 50</c> built the 50 mm block; a trailing word
/// that is no option was ignored; and <c>--artifacts --ledger</c> wrote the
/// artifact into a folder named <c>--ledger</c>. <c>handoff</c> had its own
/// loop, in which <c>--offline yes</c> stored <c>yes</c> as a value, left
/// offline off and went on to the studio.
/// </para>
/// <para>
/// The names are declared here, once per command, because the command line
/// has no schema to ask. The usage text lists the same names, and a test
/// holds the two lists equal. A second test reads <c>Program.cs</c> and holds
/// that each declared name stands in its command's block and that the block
/// reads no other; it cannot show that the value reaches the model.
/// </para>
/// </remarks>
internal sealed class CommandOptions
{
    /// <param name="AValueOptions">Options that take one value, without their <c>--</c>.</param>
    /// <param name="AFlags">Options that take no value.</param>
    /// <param name="BFolderFirst">Whether the first word may be a folder, not an option.</param>
    private sealed record Spec(string[] AValueOptions, string[]? AFlags = null, bool BFolderFirst = false);

    private static readonly Dictionary<string, Spec> s_oCommands = new(StringComparer.Ordinal)
    {
        ["validate-data"] = new(["parts"], BFolderFirst: true),
        ["run-enclosure"] = new(
        [
            "voxel-mm", "part", "clearance-mm", "wall-mm", "data", "parts", "artifacts", "ledger",
        ]),
        ["run-cradle"] = new(
        [
            "stl", "units", "voxel-mm", "scan-origin", "scale-ref", "scale-ref-span",
            "clearance-mm", "wall-mm", "split", "scale", "artifacts", "ledger",
        ]),
        ["run-calibration-block"] = new(
        [
            "instrument-accuracy-mm", "voxel-mm", "x-mm", "y-mm", "z-mm", "step-z-mm",
            "tall-depth-y-mm", "artifacts", "ledger",
        ]),
        ["run-lens-gauge"] = new(
        [
            "voxel-mm", "bore-start-mm", "bore-step-mm", "bore-count", "bore-spacing-mm",
            "edge-margin-mm", "plate-thickness-mm", "tally-dot-mm", "artifacts", "ledger",
        ]),
        ["run-camera-mount"] = new(
        [
            "voxel-mm", "tolerance-mm", "parts", "accept-unverified-access",
            "lens-axis-from-low-x-edge-mm", "lens-on-low-z-face", "barrel-diameter-mm",
            "bore-diameter-mm", "barrel-free-length-mm", "lip-diameter-mm", "axis-to-usb-edge-mm",
            "board-length-mm", "floor-drop-mm", "bore-land-mm", "plate-thickness-mm",
            "lip-pocket-mm", "base-thickness-mm", "base-front-mm", "base-back-mm", "width-mm",
            "plate-headroom-mm", "lens-tip-from-pcb-mm", "artifacts", "ledger",
        ]),
        ["run-sensor-node-enclosure"] = new(
        [
            "voxel-mm", "tolerance-mm", "parts", "accept-unverified-access", "artifacts", "ledger",
        ]),
        ["run-module-plate"] = new(
        [
            "part", "voxel-mm", "plate-thickness-mm", "margin-mm", "post-height-mm",
            "post-diameter-mm", "screw-diameter-mm", "hole-clearance-mm", "parts", "artifacts",
            "ledger",
        ]),
        ["compare"] = new(
        [
            "design", "units", "voxel-mm", "material", "scan", "scan-origin", "scale-ref",
            "scale-ref-span", "scan-accuracy-mm", "measured", "nominal-step-z-mm",
            "instrument-accuracy-mm", "filament-ref", "artifacts", "ledger",
        ]),
        ["compensate"] = new(
        [
            "comparison", "max-axis-spread-pct", "propose-to-profile", "machines", "machine-id",
            "gcode", "studio", "artifacts", "ledger",
        ]),
        ["handoff"] = new(
            ["run", "stage", "studio", "upload", "print", "artifacts", "ledger"],
            AFlags: ["offline"]),
        ["verify-artifact"] = new(
        [
            "run", "volume-tol-pct", "blender", "bbox-tol-mm", "artifacts", "ledger",
        ]),
        ["render-thumbnail"] = new(["run", "blender", "artifacts", "ledger"]),
    };

    private readonly Dictionary<string, string> _oValues = new(StringComparer.Ordinal);
    private readonly HashSet<string> _oFlags = new(StringComparer.Ordinal);

    private CommandOptions()
    {
    }

    /// <summary>Every command that reads its words here.</summary>
    public static IReadOnlyCollection<string> Commands => s_oCommands.Keys;

    /// <summary>Each option that was given with a value, by its name without the <c>--</c>.</summary>
    public IReadOnlyDictionary<string, string> Values => _oValues;

    /// <summary>
    /// The folder given as the first word, for the one command that takes one
    /// (<c>validate-data</c>); null when the first word is an option or absent.
    /// </summary>
    public string? LeadingFolder { get; private set; }

    /// <summary>Whether an option that takes no value was given.</summary>
    public bool BFlag(string strName) => _oFlags.Contains(strName);

    /// <summary>
    /// Refuses the first of <paramref name="aNames"/> that was given, for a
    /// command whose line takes a path that does not use it. It writes one
    /// line to <paramref name="oError"/> and returns true; the command then
    /// stops with exit code 2, having done nothing.
    /// </summary>
    /// <remarks>
    /// <see cref="BTryRead"/> knows which names a command has, not which of
    /// them the line in hand will use: <c>compare</c> is two forms under one
    /// name. The command knows, so it asks here. <paramref name="strWhy"/>
    /// follows the option's name and ends its own sentence.
    /// </remarks>
    public bool BRefusedAsUnused(TextWriter oError, string strWhy, params string[] aNames)
    {
        foreach (string strName in aNames)
        {
            if (!_oValues.ContainsKey(strName))
                continue;
            oError.WriteLine(
                $"--{strName} {strWhy} Nothing was run: an option the command would not use "
                + "is refused, not ignored.");
            return true;
        }
        return false;
    }

    /// <summary>The names a command declares, without their <c>--</c>: its value options, then its flags.</summary>
    public static IReadOnlyList<string> OptionsOf(string strCommand)
    {
        Spec oSpec = s_oCommands[strCommand];
        return [.. oSpec.AValueOptions, .. oSpec.AFlags ?? []];
    }

    /// <summary>
    /// Reads <paramref name="aArgs"/>, whose first word is the command. On a
    /// refusal it writes one line to <paramref name="oError"/> and returns
    /// false; the command then stops with exit code 2, having done nothing.
    /// </summary>
    /// <remarks>
    /// It stops at the first word it refuses: after a name the command does not
    /// have, whether the next word is that name's value cannot be known.
    /// </remarks>
    public static bool BTryRead(string[] aArgs, TextWriter oError, [NotNullWhen(true)] out CommandOptions? oRead)
    {
        CommandOptions oOptions = new();
        string? strRefusal = oOptions.StrReadOrRefusal(aArgs);
        if (strRefusal is not null)
        {
            oError.WriteLine(strRefusal);
            oRead = null;
            return false;
        }
        oRead = oOptions;
        return true;
    }

    private string? StrReadOrRefusal(string[] aArgs)
    {
        string strCommand = aArgs[0];
        Spec oSpec = s_oCommands[strCommand];
        string[] aFlags = oSpec.AFlags ?? [];

        for (int i = 1; i < aArgs.Length; i++)
        {
            string strWord = aArgs[i];
            if (!strWord.StartsWith("--", StringComparison.Ordinal))
            {
                if (i == 1 && oSpec.BFolderFirst)
                {
                    LeadingFolder = strWord;
                    continue;
                }
                return StrUnexpected(strCommand, oSpec, strWord, strWordBefore: aArgs[i - 1]);
            }

            string strName = strWord[2..];
            bool bFlag = aFlags.Contains(strName, StringComparer.Ordinal);
            if (!bFlag && !oSpec.AValueOptions.Contains(strName, StringComparer.Ordinal))
                return StrUnknown(strCommand, strWord);
            if (_oValues.ContainsKey(strName) || _oFlags.Contains(strName))
                return $"{strWord} is given twice. Nothing was run: an option is given once.";

            if (bFlag)
            {
                _oFlags.Add(strName);
                continue;
            }
            if (i + 1 >= aArgs.Length)
                return $"{strWord} needs a value and is the last word. Nothing was run.";
            if (aArgs[i + 1].StartsWith("--", StringComparison.Ordinal))
            {
                return $"{strWord} needs a value, and the word after it is "
                    + $"{NameSpelling.StrShown(aArgs[i + 1])}: a value does not begin with --. "
                    + "Nothing was run.";
            }
            _oValues[strName] = aArgs[++i];
        }
        return null;
    }

    private static string StrUnexpected(string strCommand, Spec oSpec, string strWord, string strWordBefore)
    {
        // The word before is a flag when it is one of this command's: a value
        // option would have taken this word as its value.
        string strWhy = strWordBefore.StartsWith("--", StringComparison.Ordinal)
            && (oSpec.AFlags ?? []).Contains(strWordBefore[2..], StringComparer.Ordinal)
                ? $"{strWordBefore} takes no value."
                : oSpec.BFolderFirst
                    ? $"{strCommand} takes one folder, as its first word, and then options."
                    : $"{strCommand} takes options only: a name that begins with --, then its value.";
        return $"Unexpected argument {NameSpelling.StrShown(strWord)}. {strWhy} Nothing was run.";
    }

    private static string StrUnknown(string strCommand, string strWord)
    {
        IReadOnlyList<string> aDeclared = OptionsOf(strCommand);
        string strName = strWord[2..];
        int nEquals = strName.IndexOf('=');

        string strHint = "";
        if (NameSpelling.StrSameNameOrNull(strName, aDeclared) is string strSame)
            strHint = $" (did you mean --{strSame}?)";
        else if (nEquals > 0 && aDeclared.Contains(strName[..nEquals], StringComparer.Ordinal))
        {
            // A flag has no value to write as a second word: that advice would
            // send the caller to a second refusal ("--offline takes no value").
            bool bFlag = (s_oCommands[strCommand].AFlags ?? []).Contains(strName[..nEquals], StringComparer.Ordinal);
            strHint = bFlag
                ? $" (--{strName[..nEquals]} takes no value: write it alone)"
                : $" (write --{strName[..nEquals]} and its value as two words, without =)";
        }

        return $"{strCommand} has no option {NameSpelling.StrShown(strWord)}{strHint}. "
            + $"Its options are: {string.Join(", ", aDeclared.Select(strDeclared => "--" + strDeclared))}. "
            + "Nothing was run: an option the command does not read would be ignored, "
            + "and the command would use its default in place of the value given.";
    }
}
