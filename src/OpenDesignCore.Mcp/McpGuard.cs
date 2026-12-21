using System.Globalization;
using ModelContextProtocol;

namespace OpenDesignCore.Mcp;

/// <summary>
/// A refusal whose reason must reach the caller. Derives from
/// <see cref="McpException"/> because that is the one exception type whose
/// message the SDK copies into the error result; any other type is reported
/// to the client as "An error occurred invoking '…'" and nothing else.
/// Measured 2026-09-07 through mcpo and through Oh-Ben-Claw: every refusal
/// this surface had ever made — unoffered part, run not found, AUTO units,
/// voxel budget — had arrived as that one sentence since 2026-08-15. A refusal
/// nobody can read is silent degradation wearing an error's clothes.
/// <para>
/// The SDK copies the message and nothing else, so a refusal made from
/// another exception carries that exception as its inner one: the caller
/// reads the reason, and the server's log still names the type that was
/// thrown and where (ADR-0031).
/// </para>
/// </summary>
public sealed class McpGuardException(string strMessage, Exception? oCause = null)
    : McpException(strMessage, oCause);

/// <summary>
/// Resource guards for the agent-facing surface. A caller that can name a
/// voxel size can also name one that exhausts the machine: a 0.01 mm voxel on
/// a 30 mm part is ~10^10 voxels. These limits are refusals, not clamps —
/// silently coarsening a request would violate the no-silent-degradation rule
/// as surely as it would in the geometry layer.
/// </summary>
public static class McpGuard
{
    /// <summary>Finest voxel size an MCP caller may request, mm.</summary>
    public const float FMinVoxelMm = 0.05f;

    /// <summary>Coarsest voxel size worth accepting, mm — beyond this nothing is meaningful.</summary>
    public const float FMaxVoxelMm = 5.0f;

    /// <summary>Largest voxel count a request may imply, before it is refused.</summary>
    public const double FMaxVoxelCount = 2.0e9;

    /// <summary>Most rows <c>list_runs</c> returns in one call.</summary>
    public const int NMaxListRows = 200;

    /// <summary>
    /// Refuses a row limit outside 1 to <see cref="NMaxListRows"/>. Until
    /// 2026-12-21 <c>list_runs</c> moved such a limit into the range and
    /// answered, so a caller that asked for 500 rows got 200 and a caller
    /// that asked for none got one, with nothing in the reply to say so
    /// (ADR-0033).
    /// </summary>
    public static void CheckRowLimit(int nLimit)
    {
        if (nLimit < 1 || nLimit > NMaxListRows)
        {
            throw new McpGuardException(string.Create(
                CultureInfo.InvariantCulture,
                $"limit must be from 1 to {NMaxListRows}; the call gave {nLimit}. Nothing was listed."));
        }
    }

    public static void CheckVoxelSize(float fVoxelMm)
    {
        if (float.IsNaN(fVoxelMm) || fVoxelMm <= 0)
            throw new McpGuardException("Voxel size must be a positive number of millimetres.");
        if (fVoxelMm < FMinVoxelMm)
        {
            throw new McpGuardException(
                $"Voxel size {fVoxelMm} mm is finer than the MCP limit {FMinVoxelMm} mm. " +
                "Run it from the CLI if you genuinely need this resolution.");
        }
        if (fVoxelMm > FMaxVoxelMm)
            throw new McpGuardException($"Voxel size {fVoxelMm} mm is coarser than the MCP limit {FMaxVoxelMm} mm.");
    }

    /// <summary>Refuses a request whose bounding volume would exceed the voxel budget.</summary>
    public static void CheckVolume(double fXMm, double fYMm, double fZMm, float fVoxelMm)
    {
        double fCount = (fXMm / fVoxelMm) * (fYMm / fVoxelMm) * (fZMm / fVoxelMm);
        if (fCount > FMaxVoxelCount)
        {
            // Invariant culture: a reason the caller reads is the same on every machine.
            throw new McpGuardException(string.Create(CultureInfo.InvariantCulture,
                $"Request implies ~{fCount:E2} voxels, over the MCP budget of {FMaxVoxelCount:E2}. Use a coarser voxel size or run it from the CLI."));
        }
    }

    /// <summary>Keeps callers inside the working tree: no traversal, no absolute paths.</summary>
    public static string StrResolveInsideRoot(string strRoot, string strRelative)
    {
        if (Path.IsPathRooted(strRelative))
            throw new McpGuardException("Absolute paths are not accepted; give a path relative to the working root.");

        string strFull = Path.GetFullPath(Path.Combine(strRoot, strRelative));
        string strRootFull = Path.GetFullPath(strRoot);

        // Inside means the root itself or below a separator after it. A bare
        // StartsWith let `../proj-evil/x` through from a root named `proj`
        // (measured 2026-12-09, McpToolsTests).
        string strPrefix = Path.EndsInDirectorySeparator(strRootFull)
            ? strRootFull
            : strRootFull + Path.DirectorySeparatorChar;
        bool bIsRoot = string.Equals(strFull, Path.TrimEndingDirectorySeparator(strRootFull), StringComparison.OrdinalIgnoreCase);
        if (!bIsRoot && !strFull.StartsWith(strPrefix, StringComparison.OrdinalIgnoreCase))
            throw new McpGuardException("Path escapes the working root.");
        return strFull;
    }
}
