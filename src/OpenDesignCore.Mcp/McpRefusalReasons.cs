using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Server;
using OpenDesignCore.Data;
using OpenDesignCore.Import;
using OpenDesignCore.Models;

namespace OpenDesignCore.Mcp;

/// <summary>
/// Passes the reason for a refused call to the caller, for every tool.
/// </summary>
/// <remarks>
/// The SDK copies only an <see cref="ModelContextProtocol.McpException"/>'s
/// message into an error result; any other exception reaches the client as
/// "An error occurred invoking '...'." and nothing else. Each tool has had to
/// catch its own model's refusals and rethrow them, and a tool that did not
/// was silent about why. Measured 2026-12-21 over stdio on the server built
/// at <c>e052b57</c>: <c>run_enclosure</c> at a voxel size above its
/// resolution floor, <c>run_enclosure</c> with a negative wall,
/// <c>run_cradle</c> with a mesh file that is not there, and
/// <c>list_parts</c> with no registry beside the working root each returned
/// that one sentence, while the command line printed the reason for the two
/// enclosure requests.
/// <para>
/// A request filter is the one place every <c>tools/call</c> passes, so the
/// conversion is made here once and a tool added later cannot leave it out
/// (ADR-0031). The catches the tools already have stay: a test that calls a
/// tool method directly does not come through here.
/// </para>
/// </remarks>
public static class McpRefusalReasons
{
    /// <summary>
    /// Adds the conversion to a server: an exception that
    /// <see cref="BIsARefusal"/> names leaves a tool call as a
    /// <see cref="McpGuardException"/> with the same message.
    /// </summary>
    public static IMcpServerBuilder WithRefusalReasons(this IMcpServerBuilder oBuilder) =>
        oBuilder.WithRequestFilters(oFilters => oFilters.AddCallToolFilter(oNext => async (oContext, oCancel) =>
        {
            try
            {
                return await oNext(oContext, oCancel);
            }
            catch (Exception e) when (BIsARefusal(e))
            {
                throw OAsRefusal(e);
            }
        }));

    /// <summary>
    /// The refusal the caller is sent for an exception on the list: the same
    /// message, with the exception itself kept as the inner one. The SDK sends
    /// the caller the message only, and its log line prints the whole chain,
    /// so the log goes on naming the type that was thrown and its throw site.
    /// Measured 2026-12-21 with the first version of this filter, which kept
    /// no inner exception: the log named <see cref="McpGuardException"/> for
    /// a missing registry and a negative wall alike, and neither throw site.
    /// </summary>
    public static McpGuardException OAsRefusal(Exception e) => new(e.Message, e);

    /// <summary>
    /// Whether an exception is a request this repository refused, with a
    /// message written for the caller to read: a model's check of its
    /// parameters, its resolution floor or its geometry, the reference data's
    /// validation, or the mesh import's.
    /// </summary>
    /// <remarks>
    /// A named list, not every exception. Anything else keeps the SDK's
    /// sentence: its message was not written for a caller, and the server's
    /// log has it. One type on the list is not the caller's to put right:
    /// <see cref="DataValidationException"/> for a registry or data folder
    /// that is not there is the server's setup. It is passed because the
    /// caller can then say what is wrong instead of trying other arguments.
    /// </remarks>
    public static bool BIsARefusal(Exception e) =>
        e is ArgumentException or ResolutionFloorException or GeometryValidationException
            or DataValidationException or ImportValidationException;
}
