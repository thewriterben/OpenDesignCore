using System.Globalization;

namespace OpenDesignCore;

/// <summary>
/// Reads <c>--voxel-mm</c> for every command that runs a model. Voxel size is
/// an explicit input to every model run and takes no default (ADR-0003).
/// </summary>
/// <remarks>
/// <para>
/// Refuses a missing value, text that is not a number, and a number that is
/// not finite or not above zero. A value coarser than a model's resolution
/// floor is left to the model, which works the floor out from its own figures
/// and refuses it there.
/// </para>
/// <para>
/// Until 2026-12-20 each command parsed the flag itself and none checked the
/// number, so 0, -1, NaN and Infinity reached the models. Every model's floor
/// check reads <c>voxel &gt; floor</c>, which 0, -1 and NaN pass. Infinity
/// fails it, but <c>compare</c> has no floor check. <c>run-calibration-block</c>
/// and <c>run-lens-gauge</c> also took a missing value as the model's floor
/// and stopped with an unhandled exception on text that was not a number.
/// </para>
/// <para>
/// The MCP server also refuses values outside 0.05 to 5 mm (<c>McpGuard</c>).
/// This does not, because the MCP refusal sends a caller who needs a finer
/// grid to the command line.
/// </para>
/// </remarks>
internal static class VoxelOption
{
    /// <summary>
    /// The caller's voxel size, or false with the reason it was refused.
    /// </summary>
    public static bool BTryRead(
        IReadOnlyDictionary<string, string> oOpts,
        out float fVoxelMm,
        out string strError)
    {
        fVoxelMm = 0f;
        if (!oOpts.TryGetValue("voxel-mm", out string? strValue))
        {
            strError = "--voxel-mm is required and takes no default: voxel size is an explicit "
                + "input to every model run (ADR-0003).";
            return false;
        }

        // NumberStyles.Float, not the default: the default also takes a comma
        // as a thousands separator, so "0,2" (a decimal comma) read as 2 mm.
        bool bParsed = float.TryParse(
            strValue, NumberStyles.Float, CultureInfo.InvariantCulture, out fVoxelMm);

        if (!bParsed)
        {
            strError = $"--voxel-mm '{strValue}' is not a number of millimetres.";
            return false;
        }
        if (!float.IsFinite(fVoxelMm) || fVoxelMm <= 0f)
        {
            strError = $"--voxel-mm {strValue} is not a voxel size: it must be a finite number "
                + "of millimetres above zero.";
            return false;
        }
        strError = "";
        return true;
    }
}
