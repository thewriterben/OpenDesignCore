using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using OpenDesignCore.Provenance;

namespace OpenDesignCore.Runs;

public class HandoffException(string strMessage, Exception? oCause = null) : Exception(strMessage, oCause);

/// <summary>
/// The studio did not answer <c>GET /api/state</c>. The message states that
/// and what the handoff left behind, and stops there: what to do next differs
/// by route, so each route adds its own sentence (ADR-0033). The command line
/// has <c>--offline</c>; the MCP tool has no such argument.
/// </summary>
public sealed class StudioUnreachableException(string strMessage, Exception? oCause = null)
    : HandoffException(strMessage, oCause);

public sealed record HandoffResult
{
    public required long HandoffId { get; init; }
    public required string Status { get; init; }
    public required string StagedStlPath { get; init; }
    public required string ProposalId { get; init; }
    public required string UploadProposalId { get; init; }
    public required string WillRun { get; init; }
}

/// <summary>
/// Hands a recorded run's artifact to AdvancedStudio, honestly:
///
/// AdvancedStudio still has no slicer, and that is not this repo's problem to
/// solve: a human slices the staged STL in whatever slicer they trust. What
/// the studio now has is an *upload* seam, so the file need not be moved by
/// hand. Its only write path remains POST /api/propose — propose-only, a human
/// approves in the dashboard. Dimensional compensation deliberately lives in
/// the slicer (see ADR-0011 for how a measurement gets there).
///
/// A handoff is explicit steps, each recorded:
///  1. STAGE   — copy the STL + provenance sidecar to a slicing workspace,
///               hash-named so the slicer's output can carry its origin.
///  2. VERIFY  — studio must answer GET /api/state, else fail loudly
///               (--offline records "staged-offline" instead; never silent).
///  3. UPLOAD  — with --upload &lt;name&gt;: propose putting that sliced job on the
///               printer. Guarded, because the file lands on a networked
///               device and outlives the proposal (studio ADR-0002).
///  4. PRINT   — with --print &lt;name&gt;: propose starting it.
///
/// Upload and print are two proposals, not one. They are separate effects, and
/// bundling them would hide the second behind approval of the first. Both
/// carry the design's artifact hash, so the human approving sees which design
/// the job claims to be rather than only a filename.
/// </summary>
public static class StudioHandoff
{
    public static HandoffResult Execute(
        string strArtifactsDir,
        string strLedgerPath,
        long nRunId,
        string strStageDir,
        string strStudioUrl,
        string? strGcodeFilename,
        bool bOffline,
        string? strUploadFilename = null)
    {
        // Before the ledger is opened: a refused name leaves nothing staged,
        // recorded or sent.
        PrinterFilename.Check(strGcodeFilename, "The filename to print");
        PrinterFilename.Check(strUploadFilename, "The filename to upload");

        using Ledger oLedger = new(strLedgerPath);
        RunRecord oRun = oLedger.ORunById(nRunId)
            ?? throw new HandoffException($"Run {nRunId} not found in {strLedgerPath}.");

        string strStlSrc = ArtifactStore.StrPathFor(strArtifactsDir, oRun.ArtifactSha256, ".stl");
        string strSidecarSrc = ArtifactStore.StrPathFor(strArtifactsDir, oRun.ProvenanceSha256, ".provenance.json");
        if (!File.Exists(strStlSrc))
            throw new HandoffException($"Artifact missing from store: {strStlSrc}");
        if (!File.Exists(strSidecarSrc))
            throw new HandoffException($"Provenance sidecar missing from store: {strSidecarSrc}");

        // 1. Stage, names carrying the content hash so the slicer output is traceable.
        Directory.CreateDirectory(strStageDir);
        string strStlDst = Path.Combine(strStageDir, $"{oRun.Model.Replace('/', '-')}-{oRun.ArtifactSha256[..12]}.stl");
        string strSidecarDst = strStlDst[..^4] + ".provenance.json";
        File.Copy(strStlSrc, strStlDst, overwrite: true);
        File.Copy(strSidecarSrc, strSidecarDst, overwrite: true);

        string strStatus;
        string strProposalId = "";
        string strUploadProposalId = "";
        string strWillRun = "";

        // From here the two files are in the staging folder, and a failure
        // leaves them there with no handoff row to account for them. Every
        // HandoffException below therefore ends by saying so (ADR-0033): one
        // catch, so a step added later that fails as one says it too. The
        // ledger write after it has its own ending, because by then the
        // studio may hold what was proposed.
        try
        {
            if (bOffline)
            {
                strStatus = "staged-offline";
                if (strGcodeFilename is not null || strUploadFilename is not null)
                    throw new HandoffException("--print and --upload require the studio; drop --offline.");
            }
            else
            {
                // The command line passes --studio on as typed (the MCP route
                // checks its address when it reads it). HttpClient refuses an
                // address it cannot use with an InvalidOperationException or
                // a NotSupportedException, which the catch below would not
                // see, so the address is read here first.
                if (!Uri.TryCreate(strStudioUrl, UriKind.Absolute, out Uri? oStudio)
                    || (oStudio.Scheme != Uri.UriSchemeHttp && oStudio.Scheme != Uri.UriSchemeHttps))
                {
                    throw new HandoffException(
                        $"The studio address '{strStudioUrl}' is not an absolute http or https address.");
                }

                using HttpClient oHttp = StudioClient.OCreate();

                // 2. Verify the studio answers. The message is the fact alone:
                //    what to do about it differs by route, and each route adds
                //    its own sentence.
                int nStateStatus;
                bool bStateOk;
                try
                {
                    using HttpResponseMessage oState =
                        oHttp.GetAsync($"{strStudioUrl}/api/state").GetAwaiter().GetResult();
                    nStateStatus = (int)oState.StatusCode;
                    bStateOk = oState.IsSuccessStatusCode;
                }
                catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
                {
                    throw new StudioUnreachableException(
                        $"AdvancedStudio unreachable at {strStudioUrl} ({e.Message}).", e);
                }

                // A studio that answers with an error is running, so it is
                // not reported as unreachable and no route tells the caller
                // to start it.
                if (!bStateOk)
                {
                    throw new HandoffException(
                        $"AdvancedStudio at {strStudioUrl} answered the state check with status {nStateStatus}, not success.");
                }
                strStatus = "staged";

                // 3. Propose the upload, if a sliced job was named. Two proposals
                //    rather than one: putting a file on the printer and starting a
                //    print are separate effects, and bundling them would hide the
                //    second behind approval of the first.
                if (strUploadFilename is not null)
                {
                    (strUploadProposalId, strWillRun) = OPropose(
                        oHttp, strStudioUrl, "gcode_upload", new Dictionary<string, object?>
                        {
                            ["filename"] = strUploadFilename,
                            ["design_artifact_sha256"] = oRun.ArtifactSha256,
                        });
                    strStatus = "upload-proposed";
                }

                // 4. Propose the print for an already-sliced G-code, if named. The
                //    design hash travels with it so the human approving sees which
                //    design the job claims to be, not just a filename.
                if (strGcodeFilename is not null)
                {
                    (strProposalId, strWillRun) = OPropose(
                        oHttp, strStudioUrl, "print_start", new Dictionary<string, object?>
                        {
                            ["filename"] = strGcodeFilename,
                            ["design_artifact_sha256"] = oRun.ArtifactSha256,
                        });
                    strStatus = "proposed";
                }
            }
        }
        catch (HandoffException e)
        {
            // strUploadProposalId is set only by an upload the studio
            // confirmed, so when it is set the step that failed is the print.
            string strMessage =
                $"{e.Message} {StrLeftBehind(strStlDst, strUploadProposalId, e is ProposalUnconfirmedException)}";
            throw e is StudioUnreachableException
                ? new StudioUnreachableException(strMessage, e)
                : new HandoffException(strMessage, e);
        }

        // The row is written last, so a write that fails leaves whatever the
        // studio accepted waiting there with nothing here to account for it.
        long nHandoffId;
        try
        {
            nHandoffId = oLedger.NAppendHandoff(new HandoffRecord
            {
                CreatedUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture),
                RunId = nRunId,
                ArtifactSha256 = oRun.ArtifactSha256,
                Destination = bOffline ? $"offline:{strStageDir}" : strStudioUrl,
                Status = strStatus,
                StagedPath = strStlDst,
                ProposalId = strProposalId,
            });
        }
        catch (SqliteException e)
        {
            throw new HandoffException(
                $"The handoff could not be recorded in {strLedgerPath} ({e.Message}). " +
                StrLeftUnrecorded(strStlDst, strUploadProposalId, strProposalId),
                e);
        }

        return new HandoffResult
        {
            HandoffId = nHandoffId,
            Status = strStatus,
            StagedStlPath = strStlDst,
            ProposalId = strProposalId,
            UploadProposalId = strUploadProposalId,
            WillRun = strWillRun,
        };
    }

    /// <summary>
    /// A proposal was sent and this side cannot tell whether the studio is
    /// holding it: the studio answered without an id, answered with a status
    /// that is neither success nor a 4xx refusal, or did not answer. It never
    /// leaves <see cref="Execute"/>, which
    /// uses it to choose how the failure's last sentence ends.
    /// </summary>
    private sealed class ProposalUnconfirmedException(string strMessage, Exception? oCause = null)
        : HandoffException(strMessage, oCause);

    /// <summary>
    /// What a handoff that failed after staging left behind (ADR-0033). The
    /// files are always there. Whether anything is waiting in the studio
    /// depends on how far the handoff got, and the sentence claims only what
    /// this side knows.
    /// </summary>
    private static string StrLeftBehind(string strStlDst, string strUploadProposalId, bool bUnconfirmed)
    {
        string strStaged = StrStagedUnrecorded(strStlDst);
        if (strUploadProposalId.Length > 0)
        {
            return $"{strStaged}. The studio accepted upload proposal {strUploadProposalId}; " +
                (bUnconfirmed
                    ? "whether it holds the print proposal too is not known here."
                    : "it did not accept the print proposal.");
        }

        return bUnconfirmed
            ? $"{strStaged}; whether the studio holds that proposal is not known here."
            : $"{strStaged} and nothing was proposed.";
    }

    /// <summary>
    /// What a handoff left behind when every step succeeded and the ledger
    /// row could not be written (ADR-0033). Both ids are ones the studio
    /// gave, so here the sentence can name everything that is waiting.
    /// </summary>
    private static string StrLeftUnrecorded(
        string strStlDst, string strUploadProposalId, string strPrintProposalId)
    {
        string strStaged = StrStagedUnrecorded(strStlDst);
        return (strUploadProposalId.Length > 0, strPrintProposalId.Length > 0) switch
        {
            (true, true) =>
                $"{strStaged}. The studio accepted upload proposal {strUploadProposalId} " +
                $"and print proposal {strPrintProposalId}.",
            (true, false) => $"{strStaged}. The studio accepted upload proposal {strUploadProposalId}.",
            (false, true) => $"{strStaged}. The studio accepted print proposal {strPrintProposalId}.",
            _ => $"{strStaged} and nothing was proposed.",
        };
    }

    private static string StrStagedUnrecorded(string strStlDst)
        => $"The STL and its sidecar are staged at {strStlDst}, but no handoff was recorded";

    /// <summary>
    /// Register one proposal and return its confirmation id and prompt.
    ///
    /// Nothing here approves anything: the studio holds the pending action and
    /// a human releases it where the machine is (ADR-0009). This engine only
    /// ever learns the id it was given.
    ///
    /// Every way this can fail is a <see cref="HandoffException"/>. Until
    /// 2026-12-21 an accepted answer with no <c>confirmation_id</c> member, one
    /// that was not JSON, and a connection lost after the request was sent each
    /// left as another exception type, and an empty id was returned as an id
    /// (ADR-0033).
    /// </summary>
    private static (string strId, string strWillRun) OPropose(
        HttpClient oHttp, string strStudioUrl, string strAction,
        Dictionary<string, object?> oParams)
    {
        int nStatus;
        bool bSuccess;
        string strBody;
        try
        {
            using HttpResponseMessage oResp = oHttp.PostAsJsonAsync(
                $"{strStudioUrl}/api/propose",
                new Dictionary<string, object?>
                {
                    ["action"] = strAction,
                    ["params"] = oParams,
                }).GetAwaiter().GetResult();

            nStatus = (int)oResp.StatusCode;
            bSuccess = oResp.IsSuccessStatusCode;
            strBody = oResp.Content.ReadAsStringAsync().GetAwaiter().GetResult();
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            // The request may have arrived before the connection was lost.
            throw new ProposalUnconfirmedException(
                $"The {strAction} proposal got no answer from the studio at {strStudioUrl} ({e.Message}).", e);
        }

        if (!bSuccess)
        {
            // A 4xx is the studio refusing the request, and the only answer
            // read here as "nothing was registered". Any other status that
            // is not success (a 5xx, or a redirect that was not followed)
            // says nothing about whether the proposal was registered first,
            // so it is not called a rejection.
            throw nStatus is >= 400 and < 500
                ? new HandoffException($"Studio rejected the {strAction} proposal ({nStatus}): {strBody}")
                : new ProposalUnconfirmedException(
                    $"Studio answered the {strAction} proposal with status {nStatus}: {strBody}");
        }

        string? strId = null;
        string strWillRun = "";
        try
        {
            using JsonDocument oDoc = JsonDocument.Parse(strBody);
            if (oDoc.RootElement.ValueKind == JsonValueKind.Object)
            {
                if (oDoc.RootElement.TryGetProperty("confirmation_id", out JsonElement oId)
                    && oId.ValueKind == JsonValueKind.String)
                {
                    strId = oId.GetString();
                }

                if (oDoc.RootElement.TryGetProperty("will_run", out JsonElement oWill)
                    && oWill.ValueKind == JsonValueKind.String)
                {
                    strWillRun = oWill.GetString() ?? "";
                }
            }
        }
        catch (JsonException)
        {
            // Not JSON, so it carries no id: reported below with the rest.
        }

        if (string.IsNullOrWhiteSpace(strId))
        {
            throw new ProposalUnconfirmedException(
                $"Studio answered the {strAction} proposal ({nStatus}) without a confirmation_id" +
                (strBody.Length == 0 ? "; its answer was empty." : $": {strBody}"));
        }

        return (strId, strWillRun);
    }
}
