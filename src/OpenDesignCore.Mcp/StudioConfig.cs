using OpenDesignCore.Runs;

namespace OpenDesignCore.Mcp;

/// <summary>
/// Where <c>handoff_to_studio</c> sends a proposal: pinned by the operator in
/// the server's environment, never named by the caller (ADR-0025). The caller of
/// an MCP tool is a language model that may have read untrusted text, so an
/// address it could choose is an address that text could choose.
/// </summary>
public static class StudioConfig
{
    public const string StrEnvStudioUrl = "ODC_STUDIO_URL";

    /// <summary>
    /// The loopback address the tool used before ADR-0025, kept as the unset
    /// default. The command line's default for <c>--studio</c> is the same
    /// constant, so the two routes cannot drift apart.
    /// </summary>
    public const string StrDefaultUrl = StudioAddress.StrDefaultUrl;

    public static string StrFromEnvironment()
        => StrFrom(Environment.GetEnvironmentVariable(StrEnvStudioUrl));

    /// <summary>
    /// The studio base URL, without a trailing slash. Unset means the loopback
    /// default. Set means it must be an absolute http or https address with no
    /// credentials, query or fragment (the handoff appends <c>/api/...</c>); anything
    /// else is refused naming the variable, never replaced by the default — an
    /// operator who set it meant somewhere, and the default is somewhere else.
    /// </summary>
    public static string StrFrom(string? strValue)
    {
        if (strValue is null || strValue.Length == 0)
            return StrDefaultUrl;

        if (!Uri.TryCreate(strValue.Trim(), UriKind.Absolute, out Uri? oUri)
            || (oUri.Scheme != Uri.UriSchemeHttp && oUri.Scheme != Uri.UriSchemeHttps)
            || oUri.UserInfo.Length > 0
            || oUri.Query.Length > 0
            || oUri.Fragment.Length > 0)
        {
            throw new McpGuardException(
                $"{StrEnvStudioUrl} is '{strValue}', which is not an absolute http or https address " +
                "with no credentials, query or fragment. The operator must correct it; " +
                $"unset, it means {StrDefaultUrl}.");
        }
        return oUri.GetLeftPart(UriPartial.Path).TrimEnd('/');
    }
}
