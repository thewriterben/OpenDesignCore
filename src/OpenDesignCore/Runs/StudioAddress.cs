namespace OpenDesignCore.Runs;

/// <summary>
/// The studio address both studio calls share: the default when none is
/// named, and the test an address must pass before an HTTP client is made
/// for it.
///
/// <para>
/// The default lives here, in the core assembly, because both routes need it
/// and only one of them can see the other: the command line passes it for an
/// unset <c>--studio</c>, and the MCP server's <c>StudioConfig</c> uses it for
/// an unset <c>ODC_STUDIO_URL</c>. Written out in each place, a change to one
/// would leave the routes sending to different studios.
/// </para>
///
/// <para>
/// The test exists because HttpClient refuses an address it cannot use with
/// a <see cref="NotSupportedException"/> (an unknown scheme, including the
/// one <c>localhost:8770</c> parses to) or an
/// <see cref="InvalidOperationException"/> (a relative address), neither of
/// which a caller catching <see cref="HttpRequestException"/> sees. Measured
/// on 2026-12-21 for <c>compensate --propose-to-profile</c>: each ended the
/// command as an unhandled exception after the compensation record was
/// written.
/// </para>
/// </summary>
public static class StudioAddress
{
    /// <summary>The loopback address of a studio on this machine, used when none is named.</summary>
    public const string StrDefaultUrl = "http://localhost:8770";

    /// <summary>True when the address is absolute and its scheme is http or https.</summary>
    public static bool BIsHttp(string strUrl)
        => Uri.TryCreate(strUrl, UriKind.Absolute, out Uri? oUri)
           && (oUri.Scheme == Uri.UriSchemeHttp || oUri.Scheme == Uri.UriSchemeHttps);

    /// <summary>The first sentence of a refusal for an address that fails <see cref="BIsHttp"/>.</summary>
    public static string StrNotHttp(string strUrl)
        => $"The studio address '{strUrl}' is not an absolute http or https address.";
}
