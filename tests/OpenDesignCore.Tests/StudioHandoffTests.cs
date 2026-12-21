using System.Net;
using System.Text;
using Microsoft.Data.Sqlite;
using OpenDesignCore.Provenance;
using OpenDesignCore.Runs;
using Xunit;
using Xunit.Sdk;

namespace OpenDesignCore.Tests;

/// <summary>
/// Handoff tests against a loopback stub that mimics studio-core's surface
/// (GET /api/state, POST /api/propose) as surveyed 2026-08-15. The live studio
/// is exercised manually; these pin ODC's side of the contract.
/// </summary>
public sealed class StudioHandoffTests : IDisposable
{
    private readonly string _strTempDir =
        Directory.CreateTempSubdirectory("odc-handoff-tests").FullName;

    public void Dispose() => Directory.Delete(_strTempDir, recursive: true);

    private string StrArtifactsDir => Path.Combine(_strTempDir, "artifacts");
    private string StrLedgerPath => Path.Combine(_strTempDir, "ledger.db");
    private string StrStageDir => Path.Combine(_strTempDir, "stage");

    /// <summary>Seed a run row + matching artifact/sidecar without geometry.</summary>
    private long NSeedRun()
    {
        byte[] abStl = Encoding.ASCII.GetBytes("fake-stl-bytes");
        byte[] abSidecar = Encoding.ASCII.GetBytes("""{"schema":"odc/provenance/0.2"}""");
        string strArtifact = ArtifactStore.StrStore(StrArtifactsDir, abStl, ".stl");
        string strSidecar = ArtifactStore.StrStore(StrArtifactsDir, abSidecar, ".provenance.json");

        using Ledger oLedger = new(StrLedgerPath);
        return oLedger.NAppend(new RunRecord
        {
            CreatedUtc = "2026-08-15T00:00:00.0000000Z",
            Model = "enclosure-shell/0.1",
            VoxelSizeMm = "0.20",
            InputsJson = "{}",
            VersionsJson = "{}",
            ArtifactSha256 = strArtifact,
            ProvenanceSha256 = strSidecar,
            Passed = true,
        });
    }

    /// <summary>
    /// A loopback stub that mimics studio-core, and — the point of this class —
    /// one that can say which part of itself failed.
    ///
    /// Three separate fixture defects have now been diagnosed here, and the
    /// reason it took three is recorded in the revert of the last attempt:
    /// *"every failure mode of this fixture reads identically as 'AdvancedStudio
    /// unreachable', so three plausible stories all fit the evidence and none can
    /// be told apart from the output."* A failed bind, a pump thread that never
    /// ran, a request that never arrived, and a response that was never written
    /// all surfaced as one five-second timeout wearing the costume of a defect in
    /// the handoff code.
    ///
    /// So this records what it actually managed to do, and <see cref="StrDiagnose"/>
    /// turns that into the sentence the next failure should have printed.
    /// </summary>
    internal sealed class StudioStub : IDisposable
    {
        private readonly HttpListener _oListener;
        private readonly Thread _oPump;
        private readonly ManualResetEventSlim _oPumping = new(false);
        private readonly List<string> _aRequests = [];
        private int _nAccepted;
        private int _nAnswered;
        private volatile Exception? _oPumpFault;

        public string StrUrl { get; }

        /// <summary>Snapshot, so a caller never enumerates a list the pump may still append to.</summary>
        public List<string> ARequests { get { lock (_aRequests) { return [.. _aRequests]; } } }

        /// <summary>
        /// A propose status that is no status: the stub takes the request and
        /// drops the connection without answering.
        /// </summary>
        public const int NNoAnswer = 0;

        /// <param name="strProposeResponse">The body every proposal is answered with.</param>
        /// <param name="nProposeStatus">The status every proposal is answered with, or <see cref="NNoAnswer"/>.</param>
        /// <param name="strPrintResponse">
        /// When given, a <c>print_start</c> proposal gets this body and
        /// <paramref name="nPrintStatus"/> instead, so a test can let the
        /// upload through and refuse the print.
        /// </param>
        /// <param name="nPrintStatus">The status that goes with <paramref name="strPrintResponse"/>.</param>
        public StudioStub(
            string strProposeResponse, int nProposeStatus,
            string? strPrintResponse = null, int nPrintStatus = 200, int nStateStatus = 200)
        {
            (_oListener, StrUrl) = OBind();

            // A dedicated thread, not the thread pool.
            //
            // The code under test calls the studio synchronously
            // (`GetAsync(...).GetAwaiter().GetResult()`), so a test blocks a pool
            // thread for the whole round trip while the answer needs another pool
            // thread to produce it. On a two-core runner the pool starts near two
            // threads and injects roughly one per second, so the request can sit
            // unanswered until the five-second timeout fires. A fixture should not
            // compete for the pool the code under test is blocking, whatever else
            // turns out to be true.
            //
            // This was tried once and reverted, because on a plain Thread an
            // unhandled ObjectDisposedException from a stopped listener terminates
            // the *process* where the previous Task swallowed it — a run aborted at
            // 52 of 133 tests. The cause was that only GetContext() sat inside the
            // try: stopping the listener mid-request throws from the response write
            // instead, which nothing caught. Hence the whole body below is guarded,
            // and the fault recorded rather than discarded.
            _oPump = new Thread(
                () => Pump(strProposeResponse, nProposeStatus, strPrintResponse, nPrintStatus, nStateStatus))
            {
                IsBackground = true,
                Name = "studio-stub",
            };
            _oPump.Start();

            // Bounded, and not load-bearing: HttpListener queues connections from
            // Start(), so a request arriving first is still served. It exists so
            // "the pump never ran" is a fact the diagnosis can state rather than a
            // possibility it has to hedge about.
            _oPumping.Wait(TimeSpan.FromSeconds(5));
        }

        private void Pump(
            string strProposeResponse, int nProposeStatus, string? strPrintResponse, int nPrintStatus,
            int nStateStatus)
        {
            try
            {
                _oPumping.Set();
                while (_oListener.IsListening)
                {
                    HttpListenerContext oCtx = _oListener.GetContext();
                    Interlocked.Increment(ref _nAccepted);

                    string strPath = oCtx.Request.Url?.AbsolutePath ?? "";
                    string strBody;
                    using (StreamReader oReader = new(oCtx.Request.InputStream))
                    {
                        strBody = oReader.ReadToEnd();
                    }
                    lock (_aRequests)
                    {
                        _aRequests.Add($"{oCtx.Request.HttpMethod} {strPath} {strBody}");
                    }

                    bool bPrint = strPrintResponse is not null
                        && strBody.Contains("\"action\":\"print_start\"", StringComparison.Ordinal);
                    string strProposeAnswer = bPrint ? strPrintResponse! : strProposeResponse;
                    int nProposeAnswerStatus = bPrint ? nPrintStatus : nProposeStatus;

                    if (strPath == "/api/propose" && nProposeAnswerStatus == NNoAnswer)
                    {
                        // Dropped on purpose, and counted as answered so the
                        // diagnosis below does not read it as a stalled pump.
                        oCtx.Response.Abort();
                        Interlocked.Increment(ref _nAnswered);
                        continue;
                    }

                    byte[] abResp = Encoding.UTF8.GetBytes(strPath switch
                    {
                        "/api/state" => """{"status":{"state":"ready"}}""",
                        "/api/propose" => strProposeAnswer,
                        _ => """{"error":"not found"}""",
                    });
                    oCtx.Response.StatusCode = strPath switch
                    {
                        "/api/state" => nStateStatus,
                        "/api/propose" => nProposeAnswerStatus,
                        _ => 404,
                    };
                    oCtx.Response.OutputStream.Write(abResp);
                    oCtx.Response.Close();
                    Interlocked.Increment(ref _nAnswered);
                }
            }
            catch (Exception oEx)
            {
                // Stopping the listener is the ordinary way out of GetContext(), so
                // this is usually not a fault at all. Recording it either way costs
                // nothing and means a genuine one is never invisible.
                _oPumpFault = oEx;
            }
        }

        /// <summary>
        /// What the stub managed to do, in the order it would have done it. Read
        /// this when a test reports the studio unreachable: the studio is this
        /// object, and it is in-process.
        /// </summary>
        public string StrDiagnose()
        {
            bool bStopped = !_oListener.IsListening;
            string strFault = _oPumpFault is null
                ? "none recorded"
                : $"{_oPumpFault.GetType().Name}: {_oPumpFault.Message}"
                  + (bStopped
                      ? " (expected — the listener was stopped)"
                      : " (UNEXPECTED — the listener was still running)");

            List<string> aSeen = ARequests;
            return $"""
                Stub diagnosis (the "studio" here is an in-process stub, not a daemon):
                  bound at          {StrUrl}
                  pump thread ran   {(_oPumping.IsSet ? "yes" : "NO — it never reached GetContext()")}
                  requests accepted {Volatile.Read(ref _nAccepted)}
                  responses written {Volatile.Read(ref _nAnswered)}
                  pump fault        {strFault}
                  thread pool       {ThreadPool.ThreadCount} live, {ThreadPool.PendingWorkItemCount} queued, floor {StrMinThreads()}
                  requests seen     {(aSeen.Count == 0 ? "(none)" : string.Join(" | ", aSeen))}

                {StrReading()}
                """;
        }

        /// <summary>
        /// Pool depth, because "no request ever arrived" points at the client, and
        /// the client blocks a pool thread while needing pool threads to send. If a
        /// failure ever shows a starved pool here, that is the reading — no fifth
        /// theory required. See TestHostThreadPool.
        /// </summary>
        private static string StrMinThreads()
        {
            ThreadPool.GetMinThreads(out int nWorker, out int nCompletionPort);
            return $"{nWorker}w/{nCompletionPort}io";
        }

        private string StrReading()
        {
            if (!_oPumping.IsSet)
            {
                return "Reading: the pump thread never started. That is a fixture defect, not "
                     + "the handoff code.";
            }
            if (Volatile.Read(ref _nAccepted) == 0)
            {
                return "Reading: the stub was listening and no request ever arrived. Look at the "
                     + "client — proxy, timeout, wrong URL — not at the pump.";
            }
            if (Volatile.Read(ref _nAnswered) < Volatile.Read(ref _nAccepted))
            {
                return "Reading: a request was accepted and not answered. The pump stalled or "
                     + "faulted mid-response; see the fault above.";
            }
            return "Reading: every request accepted was answered, so a timeout here means the "
                 + "answer arrived too late rather than not at all.";
        }

        /// <summary>
        /// A listening stub on a port that was actually free, or a failure that says
        /// so. Tries a bounded number of ports and gives up loudly rather than
        /// returning a listener that is not listening — an earlier version surfaced
        /// a failed bind as "AdvancedStudio unreachable" too.
        /// </summary>
        private static (HttpListener oListener, string strUrl) OBind()
        {
            const int nAttempts = 20;
            for (int i = 0; i < nAttempts; i++)
            {
                HttpListener oListener = new();
                string strUrl = $"http://127.0.0.1:{Random.Shared.Next(20000, 49000)}";
                oListener.Prefixes.Add(strUrl + "/");
                try
                {
                    oListener.Start();
                    return (oListener, strUrl);
                }
                catch (HttpListenerException)
                {
                    ((IDisposable)oListener).Dispose();
                }
            }
            throw new InvalidOperationException(
                $"Could not bind a loopback stub in {nAttempts} attempts. This is the test "
                + "fixture failing, not the handoff code.");
        }

        public void Dispose()
        {
            _oListener.Stop();
            _oPump.Join(TimeSpan.FromSeconds(2));
            ((IDisposable)_oListener).Dispose();
            _oPumping.Dispose();
        }
    }

    private static StudioStub OStartStub(
        string strProposeResponse = """{"confirmation_id":"abc123def456","action":"print_start","will_run":"Start printing 'part.gcode'"}""",
        int nProposeStatus = 200,
        string? strPrintResponse = null,
        int nPrintStatus = 200,
        int nStateStatus = 200)
        => new(strProposeResponse, nProposeStatus, strPrintResponse, nPrintStatus, nStateStatus);

    /// <summary>The one STL a handoff staged, by the path the handoff used.</summary>
    private string StrStagedStl() => Assert.Single(Directory.GetFiles(StrStageDir, "*.stl"));

    /// <summary>
    /// What every failure after staging has to end with when no proposal was
    /// made: where the files are, and that the ledger holds no handoff.
    /// </summary>
    private string StrStagedAndNothingProposed() =>
        $"The STL and its sidecar are staged at {StrStagedStl()}, " +
        "but no handoff was recorded and nothing was proposed.";

    private void AssertNoHandoffRecorded()
    {
        using Ledger oLedger = new(StrLedgerPath);
        Assert.Empty(oLedger.AHandoffs());
    }

    /// <summary>
    /// Makes the ledger refuse every handoff row from here on. A trigger
    /// stands in for a write the database refuses; reading still works.
    /// </summary>
    private void RefuseHandoffRows()
    {
        using SqliteConnection oConn = new($"Data Source={StrLedgerPath};Pooling=False");
        oConn.Open();
        using SqliteCommand oCmd = oConn.CreateCommand();
        oCmd.CommandText =
            "CREATE TRIGGER refuse_handoffs BEFORE INSERT ON handoffs " +
            "BEGIN SELECT RAISE(ABORT, 'the ledger refuses the row'); END;";
        oCmd.ExecuteNonQuery();
    }

    /// <summary>
    /// Runs the handoff and, if it reports the studio unreachable, replaces that
    /// message with one that says which part of the fixture failed.
    ///
    /// "Unreachable" is never a real result in these tests — the studio is an
    /// in-process stub — so it is always a fixture defect, and converting it to a
    /// plain test failure also keeps it from being swallowed by an Assert.Throws
    /// that was waiting for a different HandoffException entirely.
    /// </summary>
    private static T TAgainst<T>(StudioStub oStub, Func<T> fn)
    {
        try
        {
            return fn();
        }
        catch (HandoffException oEx)
            when (oEx.Message.Contains("unreachable", StringComparison.Ordinal))
        {
            throw new XunitException(oEx.Message + "\n\n" + oStub.StrDiagnose());
        }
    }

    /// <summary>
    /// The upload seam. A sliced job reaches the printer without anyone
    /// copying a file by hand, and the design hash travels with it so the
    /// human approving sees which design the job claims to be.
    /// </summary>
    [Fact]
    public void ProposesUploadCarryingTheDesignHash()
    {
        long nRunId = NSeedRun();
        using StudioStub oStub = OStartStub();
        string strUrl = oStub.StrUrl;
        HandoffResult oResult = TAgainst(oStub, () => StudioHandoff.Execute(
            StrArtifactsDir, StrLedgerPath, nRunId, StrStageDir, strUrl,
            strGcodeFilename: null, bOffline: false,
            strUploadFilename: "part.gcode"));

        Assert.Equal("upload-proposed", oResult.Status);
        Assert.Equal("abc123def456", oResult.UploadProposalId);
        Assert.Equal("", oResult.ProposalId);

        string strProposal = oStub.ARequests.Single(r => r.Contains("/api/propose"));
        Assert.Contains("\"action\":\"gcode_upload\"", strProposal);
        Assert.Contains("\"design_artifact_sha256\"", strProposal);
    }

    /// <summary>
    /// Two proposals, never one. Putting a file on a printer and starting a
    /// print are separate effects; bundling them would hide the second behind
    /// approval of the first.
    /// </summary>
    [Fact]
    public void UploadAndPrintAreSeparateProposals()
    {
        long nRunId = NSeedRun();
        using StudioStub oStub = OStartStub();
        string strUrl = oStub.StrUrl;
        HandoffResult oResult = TAgainst(oStub, () => StudioHandoff.Execute(
            StrArtifactsDir, StrLedgerPath, nRunId, StrStageDir, strUrl,
            strGcodeFilename: "part.gcode", bOffline: false,
            strUploadFilename: "part.gcode"));

        List<string> aRequests = oStub.ARequests;
        Assert.Equal(2, aRequests.Count(r => r.Contains("/api/propose")));
        Assert.NotEmpty(oResult.UploadProposalId);
        Assert.NotEmpty(oResult.ProposalId);
        Assert.Contains(aRequests, r => r.Contains("\"action\":\"gcode_upload\""));
        Assert.Contains(aRequests, r => r.Contains("\"action\":\"print_start\""));
    }

    [Fact]
    public void OfflineRefusesAnUploadRatherThanIgnoringIt()
    {
        long nRunId = NSeedRun();
        HandoffException oEx = Assert.Throws<HandoffException>(() =>
            StudioHandoff.Execute(
                StrArtifactsDir, StrLedgerPath, nRunId, StrStageDir, "http://unused",
                strGcodeFilename: null, bOffline: true, strUploadFilename: "part.gcode"));
        Assert.Contains("require the studio", oEx.Message);

        // The refusal comes after the files are staged, and says so (ADR-0033).
        Assert.EndsWith(StrStagedAndNothingProposed(), oEx.Message);
        Assert.True(File.Exists(StrStagedStl()[..^4] + ".provenance.json"));
        AssertNoHandoffRecorded();
    }

    /// <summary>
    /// A refused proposal leaves two files in the staging folder and no row
    /// in the ledger. Until 2026-12-21 the refusal did not say so, and a
    /// caller who read only the error had no way to know the folder held
    /// files the ledger did not account for (ADR-0033).
    /// </summary>
    [Fact]
    public void ARefusedProposalSaysTheFilesAreStagedAndNoHandoffWasRecorded()
    {
        long nRunId = NSeedRun();
        using StudioStub oStub = OStartStub(
            strProposeResponse: """{"detail":"the printer is busy"}""", nProposeStatus: 409);
        string strUrl = oStub.StrUrl;
        HandoffException oEx = Assert.Throws<HandoffException>(() =>
            TAgainst(oStub, () => StudioHandoff.Execute(
                StrArtifactsDir, StrLedgerPath, nRunId, StrStageDir, strUrl,
                strGcodeFilename: "part.gcode", bOffline: false)));

        Assert.StartsWith(
            """Studio rejected the print_start proposal (409): {"detail":"the printer is busy"} """, oEx.Message);
        Assert.EndsWith(StrStagedAndNothingProposed(), oEx.Message);
        Assert.True(File.Exists(StrStagedStl()[..^4] + ".provenance.json"));
        AssertNoHandoffRecorded();
    }

    /// <summary>
    /// Upload and print are two proposals. When the first is accepted and the
    /// second refused, an upload proposal is waiting in the studio that no
    /// handoff row names, so "nothing was proposed" would be false: the
    /// refusal names the proposal that is waiting (ADR-0033).
    /// </summary>
    [Fact]
    public void APrintRefusedAfterTheUploadWasProposedNamesTheUploadProposalLeftWaiting()
    {
        long nRunId = NSeedRun();
        using StudioStub oStub = OStartStub(
            strPrintResponse: """{"detail":"the printer is busy"}""", nPrintStatus: 409);
        string strUrl = oStub.StrUrl;
        HandoffException oEx = Assert.Throws<HandoffException>(() =>
            TAgainst(oStub, () => StudioHandoff.Execute(
                StrArtifactsDir, StrLedgerPath, nRunId, StrStageDir, strUrl,
                strGcodeFilename: "part.gcode", bOffline: false,
                strUploadFilename: "part.gcode")));

        Assert.StartsWith("Studio rejected the print_start proposal (409): ", oEx.Message);
        Assert.EndsWith(
            $"The STL and its sidecar are staged at {StrStagedStl()}, but no handoff was recorded. " +
            "The studio accepted upload proposal abc123def456; it did not accept the print proposal.",
            oEx.Message);
        Assert.DoesNotContain("nothing was proposed", oEx.Message);
        Assert.Contains(oStub.ARequests, r => r.Contains("\"action\":\"gcode_upload\""));
        AssertNoHandoffRecorded();
    }

    /// <summary>
    /// The studio said yes and gave no id to approve. Until 2026-12-21 an
    /// answer with no <c>confirmation_id</c> member left the handoff as a
    /// <see cref="KeyNotFoundException"/>, one that is not JSON as a
    /// <see cref="System.Text.Json.JsonException"/>, and an empty id was
    /// recorded as a handoff with nothing proposed. Each is now a handoff
    /// failure, and it does not claim that nothing was proposed, because the
    /// studio accepted the request (ADR-0033).
    /// </summary>
    [Theory]
    [InlineData("{}")]
    [InlineData("""{"confirmation_id":null}""")]
    [InlineData("""{"confirmation_id":""}""")]
    [InlineData("""{"confirmation_id":" "}""")]
    [InlineData("""{"confirmation_id":7}""")]
    [InlineData("[]")]
    [InlineData("accepted")]
    [InlineData("")]
    public void AnAcceptedProposalWithNoConfirmationIdIsAFailureThatDoesNotClaimNothingWasProposed(
        string strAnswer)
    {
        long nRunId = NSeedRun();
        using StudioStub oStub = OStartStub(strProposeResponse: strAnswer, nProposeStatus: 200);
        string strUrl = oStub.StrUrl;
        HandoffException oEx = Assert.Throws<HandoffException>(() =>
            TAgainst(oStub, () => StudioHandoff.Execute(
                StrArtifactsDir, StrLedgerPath, nRunId, StrStageDir, strUrl,
                strGcodeFilename: "part.gcode", bOffline: false)));

        Assert.StartsWith(
            "Studio answered the print_start proposal (200) without a confirmation_id" +
            (strAnswer.Length == 0 ? "; its answer was empty. " : $": {strAnswer} "),
            oEx.Message);
        Assert.EndsWith(
            $"The STL and its sidecar are staged at {StrStagedStl()}, but no handoff was recorded; " +
            "whether the studio holds that proposal is not known here.",
            oEx.Message);
        Assert.DoesNotContain("nothing was proposed", oEx.Message);
        AssertNoHandoffRecorded();
    }

    /// <summary>
    /// A 4xx is the studio refusing, and the only answer read as "nothing
    /// was proposed". A server error, or a redirect that was not followed,
    /// says nothing about whether the proposal was registered first, so the
    /// message does not call it a rejection either (ADR-0033).
    /// </summary>
    [Theory]
    [InlineData(302)]
    [InlineData(500)]
    [InlineData(503)]
    public void AProposalAnsweredWithNeitherSuccessNorARefusalDoesNotClaimNothingWasProposed(int nStatus)
    {
        long nRunId = NSeedRun();
        using StudioStub oStub = OStartStub(strProposeResponse: "boom", nProposeStatus: nStatus);
        string strUrl = oStub.StrUrl;
        HandoffException oEx = Assert.Throws<HandoffException>(() =>
            TAgainst(oStub, () => StudioHandoff.Execute(
                StrArtifactsDir, StrLedgerPath, nRunId, StrStageDir, strUrl,
                strGcodeFilename: "part.gcode", bOffline: false)));

        Assert.StartsWith($"Studio answered the print_start proposal with status {nStatus}: boom ", oEx.Message);
        Assert.DoesNotContain("rejected", oEx.Message);
        Assert.EndsWith(
            $"The STL and its sidecar are staged at {StrStagedStl()}, but no handoff was recorded; " +
            "whether the studio holds that proposal is not known here.",
            oEx.Message);
        AssertNoHandoffRecorded();
    }

    [Fact]
    public void APrintLeftUnconfirmedAfterTheUploadWasProposedNamesBoth()
    {
        long nRunId = NSeedRun();
        using StudioStub oStub = OStartStub(strPrintResponse: "{}", nPrintStatus: 200);
        string strUrl = oStub.StrUrl;
        HandoffException oEx = Assert.Throws<HandoffException>(() =>
            TAgainst(oStub, () => StudioHandoff.Execute(
                StrArtifactsDir, StrLedgerPath, nRunId, StrStageDir, strUrl,
                strGcodeFilename: "part.gcode", bOffline: false,
                strUploadFilename: "part.gcode")));

        Assert.EndsWith(
            $"The STL and its sidecar are staged at {StrStagedStl()}, but no handoff was recorded. " +
            "The studio accepted upload proposal abc123def456; " +
            "whether it holds the print proposal too is not known here.",
            oEx.Message);
        AssertNoHandoffRecorded();
    }

    /// <summary>
    /// The studio answered the state check, took the proposal and went away.
    /// Until 2026-12-21 that left the handoff as an
    /// <see cref="HttpRequestException"/>. The request was sent, so whether
    /// the studio registered it is not known (ADR-0033).
    /// </summary>
    [Fact]
    public void AProposalThatGetsNoAnswerIsAFailureThatDoesNotClaimNothingWasProposed()
    {
        long nRunId = NSeedRun();
        using StudioStub oStub = OStartStub(strProposeResponse: "", nProposeStatus: StudioStub.NNoAnswer);
        string strUrl = oStub.StrUrl;
        HandoffException oEx = Assert.Throws<HandoffException>(() =>
            TAgainst(oStub, () => StudioHandoff.Execute(
                StrArtifactsDir, StrLedgerPath, nRunId, StrStageDir, strUrl,
                strGcodeFilename: "part.gcode", bOffline: false)));

        Assert.StartsWith($"The print_start proposal got no answer from the studio at {strUrl} (", oEx.Message);
        Assert.EndsWith(
            $"The STL and its sidecar are staged at {StrStagedStl()}, but no handoff was recorded; " +
            "whether the studio holds that proposal is not known here.",
            oEx.Message);

        // Sent once: a proposal that got no answer is not sent again.
        Assert.Single(oStub.ARequests, r => r.StartsWith("POST /api/propose", StringComparison.Ordinal));
        AssertNoHandoffRecorded();
    }

    /// <summary>
    /// The command line passes <c>--studio</c> on as typed. An address
    /// HttpClient cannot use failed there, after the copy, as an exception
    /// type nothing caught, so the failure never said what it left (ADR-0033).
    /// </summary>
    [Theory]
    [InlineData("foo")]
    [InlineData("localhost:8770")]
    [InlineData("ftp://localhost:8770")]
    [InlineData("")]
    public void AStudioAddressThatIsNotHttpIsAFailureThatSaysWhatItLeft(string strAddress)
    {
        long nRunId = NSeedRun();
        HandoffException oEx = Assert.Throws<HandoffException>(() => StudioHandoff.Execute(
            StrArtifactsDir, StrLedgerPath, nRunId, StrStageDir,
            strAddress, strGcodeFilename: "part.gcode", bOffline: false));

        Assert.Equal(
            $"The studio address '{strAddress}' is not an absolute http or https address. " +
            StrStagedAndNothingProposed(),
            oEx.Message);
        AssertNoHandoffRecorded();
    }

    /// <summary>
    /// A studio that answers the state check with an error is running. Until
    /// 2026-12-21 it was reported as unreachable, and each route then told
    /// the caller to start it (ADR-0033).
    /// </summary>
    [Theory]
    [InlineData(404)]
    [InlineData(500)]
    [InlineData(503)]
    public void AStudioThatAnswersTheStateCheckWithAnErrorIsNotCalledUnreachable(int nStatus)
    {
        long nRunId = NSeedRun();
        using StudioStub oStub = OStartStub(nStateStatus: nStatus);
        string strUrl = oStub.StrUrl;
        HandoffException oEx = Assert.Throws<HandoffException>(() =>
            TAgainst(oStub, () => StudioHandoff.Execute(
                StrArtifactsDir, StrLedgerPath, nRunId, StrStageDir, strUrl,
                strGcodeFilename: "part.gcode", bOffline: false)));

        Assert.Equal(
            $"AdvancedStudio at {strUrl} answered the state check with status {nStatus}, not success. " +
            StrStagedAndNothingProposed(),
            oEx.Message);
        Assert.DoesNotContain(oStub.ARequests, r => r.StartsWith("POST", StringComparison.Ordinal));
        AssertNoHandoffRecorded();
    }

    [Fact]
    public void AnUploadRefusedOnItsOwnStopsBeforeThePrintAndSaysNothingWasProposed()
    {
        long nRunId = NSeedRun();
        using StudioStub oStub = OStartStub(
            strProposeResponse: "no", nProposeStatus: 409,
            strPrintResponse: """{"confirmation_id":"print789"}""");
        string strUrl = oStub.StrUrl;
        HandoffException oEx = Assert.Throws<HandoffException>(() =>
            TAgainst(oStub, () => StudioHandoff.Execute(
                StrArtifactsDir, StrLedgerPath, nRunId, StrStageDir, strUrl,
                strGcodeFilename: "part.gcode", bOffline: false,
                strUploadFilename: "part.gcode")));

        Assert.Equal(
            "Studio rejected the gcode_upload proposal (409): no " + StrStagedAndNothingProposed(),
            oEx.Message);
        Assert.DoesNotContain(oStub.ARequests, r => r.Contains("print_start", StringComparison.Ordinal));
        AssertNoHandoffRecorded();
    }

    /// <summary>
    /// The ledger row is written last, after the studio has accepted what
    /// was proposed. A write that failed there left as a database exception,
    /// with proposals waiting in the studio that no message named (ADR-0033).
    /// </summary>
    [Theory]
    [InlineData(true, true, ". The studio accepted upload proposal abc123def456 and print proposal print789.")]
    [InlineData(true, false, ". The studio accepted upload proposal abc123def456.")]
    [InlineData(false, true, ". The studio accepted print proposal print789.")]
    [InlineData(false, false, " and nothing was proposed.")]
    public void AHandoffTheLedgerCannotRecordNamesWhatTheStudioAccepted(
        bool bUpload, bool bPrint, string strEnding)
    {
        long nRunId = NSeedRun();
        RefuseHandoffRows();
        using StudioStub oStub = OStartStub(
            strPrintResponse: """{"confirmation_id":"print789","will_run":"Start printing"}""");
        string strUrl = oStub.StrUrl;
        HandoffException oEx = Assert.Throws<HandoffException>(() =>
            TAgainst(oStub, () => StudioHandoff.Execute(
                StrArtifactsDir, StrLedgerPath, nRunId, StrStageDir, strUrl,
                strGcodeFilename: bPrint ? "part.gcode" : null, bOffline: false,
                strUploadFilename: bUpload ? "part.gcode" : null)));

        Assert.StartsWith($"The handoff could not be recorded in {StrLedgerPath} (", oEx.Message);
        Assert.Contains("the ledger refuses the row", oEx.Message);
        Assert.EndsWith(
            $"The STL and its sidecar are staged at {StrStagedStl()}, but no handoff was recorded{strEnding}",
            oEx.Message);
        AssertNoHandoffRecorded();
    }

    [Fact]
    public void AnOfflineHandoffTheLedgerCannotRecordSaysNothingWasProposed()
    {
        long nRunId = NSeedRun();
        RefuseHandoffRows();
        HandoffException oEx = Assert.Throws<HandoffException>(() => StudioHandoff.Execute(
            StrArtifactsDir, StrLedgerPath, nRunId, StrStageDir,
            "http://127.0.0.1:1", strGcodeFilename: null, bOffline: true));

        Assert.StartsWith($"The handoff could not be recorded in {StrLedgerPath} (", oEx.Message);
        Assert.EndsWith(StrStagedAndNothingProposed(), oEx.Message);
        AssertNoHandoffRecorded();
    }

    [Fact]
    public void AStudioRefusalNamesTheActionItRefused()
    {
        long nRunId = NSeedRun();
        using StudioStub oStub = OStartStub(
            strProposeResponse: """{"detail":"no file named part.gcode in the staging directory"}""",
            nProposeStatus: 400);
        string strUrl = oStub.StrUrl;
        // A name ODC's own check accepts, so the refusal is the studio's.
        HandoffException oEx = Assert.Throws<HandoffException>(() =>
            TAgainst(oStub, () => StudioHandoff.Execute(
                StrArtifactsDir, StrLedgerPath, nRunId, StrStageDir, strUrl,
                strGcodeFilename: null, bOffline: false,
                strUploadFilename: "part.gcode")));

        Assert.Contains("gcode_upload proposal", oEx.Message);
        Assert.Contains("staging directory", oEx.Message);
    }

    [Fact]
    public void StagesVerifiesAndRecords()
    {
        long nRunId = NSeedRun();
        using StudioStub oStub = OStartStub();
        string strUrl = oStub.StrUrl;
        HandoffResult oResult = TAgainst(oStub, () => StudioHandoff.Execute(
            StrArtifactsDir, StrLedgerPath, nRunId, StrStageDir, strUrl,
            strGcodeFilename: null, bOffline: false));

        Assert.Equal("staged", oResult.Status);
        Assert.True(File.Exists(oResult.StagedStlPath));
        Assert.True(File.Exists(oResult.StagedStlPath[..^4] + ".provenance.json"));
        Assert.Contains("enclosure-shell-0.1-", Path.GetFileName(oResult.StagedStlPath));

        using Ledger oLedger = new(StrLedgerPath);
        HandoffRecord oRow = Assert.Single(oLedger.AHandoffs());
        Assert.Equal(nRunId, oRow.RunId);
        Assert.Equal("staged", oRow.Status);
        Assert.Equal("", oRow.ProposalId);
    }

    [Fact]
    public void ProposesPrintAndRecordsConfirmationId()
    {
        long nRunId = NSeedRun();
        using StudioStub oStub = OStartStub();
        string strUrl = oStub.StrUrl;
        HandoffResult oResult = TAgainst(oStub, () => StudioHandoff.Execute(
            StrArtifactsDir, StrLedgerPath, nRunId, StrStageDir, strUrl,
            strGcodeFilename: "part.gcode", bOffline: false));

        Assert.Equal("proposed", oResult.Status);
        Assert.Equal("abc123def456", oResult.ProposalId);

        // No lock: ARequests hands back a snapshot rather than the live list.
        string strPropose = Assert.Single(
            oStub.ARequests, s => s.StartsWith("POST /api/propose", StringComparison.Ordinal));
        Assert.Contains("\"print_start\"", strPropose);
        Assert.Contains("\"part.gcode\"", strPropose);

        using Ledger oLedger = new(StrLedgerPath);
        Assert.Equal("abc123def456", Assert.Single(oLedger.AHandoffs()).ProposalId);
    }

    [Fact]
    public void UnreachableStudio_FailsLoudly()
    {
        long nRunId = NSeedRun();
        StudioUnreachableException oEx = Assert.Throws<StudioUnreachableException>(() => StudioHandoff.Execute(
            StrArtifactsDir, StrLedgerPath, nRunId, StrStageDir,
            "http://127.0.0.1:1", strGcodeFilename: null, bOffline: false));
        Assert.StartsWith("AdvancedStudio unreachable at http://127.0.0.1:1 (", oEx.Message);

        // The fact and what was left behind, and no advice: which advice is
        // true depends on the route, so each route adds its own (ADR-0033).
        // Until 2026-12-21 this message told every caller to rerun with
        // --offline, and the MCP tool, which has no such argument, passed
        // that on.
        Assert.EndsWith(StrStagedAndNothingProposed(), oEx.Message);
        Assert.DoesNotContain("--offline", oEx.Message);
        Assert.DoesNotContain("rerun", oEx.Message);
        Assert.DoesNotContain("studio-core", oEx.Message);
        Assert.True(File.Exists(StrStagedStl()[..^4] + ".provenance.json"));

        AssertNoHandoffRecorded(); // nothing recorded as if it succeeded
    }

    [Fact]
    public void Offline_RecordsStagedOffline()
    {
        long nRunId = NSeedRun();
        HandoffResult oResult = StudioHandoff.Execute(
            StrArtifactsDir, StrLedgerPath, nRunId, StrStageDir,
            "http://127.0.0.1:1", strGcodeFilename: null, bOffline: true);

        Assert.Equal("staged-offline", oResult.Status);
        using Ledger oLedger = new(StrLedgerPath);
        Assert.StartsWith("offline:", Assert.Single(oLedger.AHandoffs()).Destination);
    }

    [Fact]
    public void OfflineWithPrint_IsContradictoryAndRefused()
    {
        long nRunId = NSeedRun();
        Assert.Throws<HandoffException>(() => StudioHandoff.Execute(
            StrArtifactsDir, StrLedgerPath, nRunId, StrStageDir,
            "http://127.0.0.1:1", strGcodeFilename: "part.gcode", bOffline: true));
    }
}
