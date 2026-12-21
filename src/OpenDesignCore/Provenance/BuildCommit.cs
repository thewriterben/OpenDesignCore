using System.Reflection;
using OpenDesignCore.Data;

namespace OpenDesignCore.Provenance;

/// <summary>
/// The commit this build of OpenDesignCore was made from, for the
/// <c>commit</c> field of a provenance sidecar (ADR-0032).
/// </summary>
/// <remarks>
/// <para>
/// The .NET SDK writes the checkout's HEAD into the assembly's informational
/// version when it builds inside a git checkout: <c>0.1.0+</c> and the 40 hex
/// characters. A build from a tree with no <c>.git</c> gets <c>0.1.0</c> alone.
/// Both were measured on 2026-12-21; no project file here sets either.
/// </para>
/// <para>
/// It is HEAD at build time. It does not mark uncommitted changes, and it
/// does not depend on the folder a run is started in.
/// </para>
/// </remarks>
public static class BuildCommit
{
    /// <summary>What a sidecar records when the build carries no commit.</summary>
    public const string StrUnknown = "unknown";

    /// <summary>
    /// The commit stamped into this assembly, 40 lowercase hex characters, or
    /// <see cref="StrUnknown"/>.
    /// </summary>
    public static string StrCurrent { get; } = StrFromInformationalVersion(
        typeof(BuildCommit).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion);

    /// <summary>
    /// The commit in an informational version: the text after the first
    /// <c>+</c> when that is exactly 40 hex characters. Anything else, a
    /// short hash included, is <see cref="StrUnknown"/>, so a value that is
    /// not a whole commit never reaches a sidecar as one.
    /// </summary>
    public static string StrFromInformationalVersion(string? strVersion)
    {
        if (strVersion is null)
            return StrUnknown;
        int nPlus = strVersion.IndexOf('+');
        if (nPlus < 0)
            return StrUnknown;
        return GitHead.StrIfSha(strVersion[(nPlus + 1)..]) ?? StrUnknown;
    }
}
