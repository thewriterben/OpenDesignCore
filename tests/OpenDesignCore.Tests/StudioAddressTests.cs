using System.Globalization;
using System.Numerics;
using System.Text;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using OpenDesignCore.Mcp;
using OpenDesignCore.Provenance;
using OpenDesignCore.Runs;
using Xunit;

namespace OpenDesignCore.Tests;

/// <summary>
/// Where a proposal goes is the operator's choice, not the caller's (ADR-0025).
/// The caller of an MCP tool is a language model that may have read untrusted
/// text; if it can name the address, that text can.
///
/// Two loopback stubs stand in for the studio: one the operator configured, one
/// a caller names. The test is the pair: a call that names an address is refused
/// and reaches neither (ADR-0029), and the same call without it reaches the
/// configured one.
/// </summary>
[Collection(ProcessEnvironmentCollection.StrName)]
public sealed class StudioAddressTests : IDisposable
{
    private const string StrEnvStudioUrl = StudioConfig.StrEnvStudioUrl;

    private readonly string? _strPrevRoot = Environment.GetEnvironmentVariable("ODC_ROOT");
    private readonly string? _strPrevStudio = Environment.GetEnvironmentVariable(StrEnvStudioUrl);
    private readonly string _strRoot = Directory.CreateTempSubdirectory("odc-studio-address").FullName;

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("ODC_ROOT", _strPrevRoot);
        Environment.SetEnvironmentVariable(StrEnvStudioUrl, _strPrevStudio);
        Directory.Delete(_strRoot, recursive: true);
    }

    /// <summary>A run row with its artifact and sidecar, under the root the server reads.</summary>
    private long NSeedRun()
    {
        string strArtifacts = Path.Combine(_strRoot, "artifacts");
        string strArtifact = ArtifactStore.StrStore(strArtifacts, Encoding.ASCII.GetBytes("fake-stl-bytes"), ".stl");
        string strSidecar = ArtifactStore.StrStore(
            strArtifacts, Encoding.ASCII.GetBytes("""{"schema":"odc/provenance/0.2"}"""), ".provenance.json");

        using Ledger oLedger = new(Path.Combine(_strRoot, "ledger.db"));
        return oLedger.NAppend(new RunRecord
        {
            CreatedUtc = "2026-12-09T00:00:00.0000000Z",
            Model = "enclosure-shell/0.1",
            VoxelSizeMm = "0.20",
            InputsJson = "{}",
            VersionsJson = "{}",
            ArtifactSha256 = strArtifact,
            ProvenanceSha256 = strSidecar,
            Passed = true,
        });
    }

    [Fact]
    public async Task AnAddressNamedByTheCallerIsRefusedByName_AndTheSameCallWithoutItGoesToTheConfiguredOne()
    {
        long nRunId = NSeedRun();
        using StudioHandoffTests.StudioStub oConfigured = new(
            """{"confirmation_id":"configured01","will_run":"Start printing 'part.gcode'"}""", 200);
        using StudioHandoffTests.StudioStub oNamed = new(
            """{"confirmation_id":"named000001","will_run":"Start printing 'part.gcode'"}""", 200);

        Environment.SetEnvironmentVariable("ODC_ROOT", _strRoot);
        Environment.SetEnvironmentVariable(StrEnvStudioUrl, oConfigured.StrUrl);

        (McpClient oClient, Task oServerTask, CancellationTokenSource oCts) =
            await McpProtocolTests.OConnectAsync(bVerify: false);
        try
        {
            // The call that names an address. Since ADR-0029 an argument the
            // tool does not declare is refused before the tool runs, so this
            // one is refused by name. Until then (ADR-0025, measured on
            // ModelContextProtocol [2.2.0]) the SDK dropped it and the call
            // went on to the configured studio as if the caller had not asked.
            CallToolResult oRefused = await oClient.CallToolAsync("handoff_to_studio", new Dictionary<string, object?>
            {
                ["runId"] = nRunId,
                ["stageDir"] = "stage",
                ["studioUrl"] = oNamed.StrUrl,
                ["gcodeFilename"] = "part.gcode",
            });
            string strRefused = string.Join("\n", oRefused.Content.OfType<TextContentBlock>().Select(c => c.Text));

            Assert.True(oRefused.IsError, "A handoff that named an address was not refused:\n" + strRefused);
            Assert.Contains(
                "handoff_to_studio has no argument \"studioUrl\". Its arguments are: runId, stageDir, gcodeFilename.",
                strRefused);
            // The whole point: the address the caller named was never contacted.
            Assert.True(oNamed.ARequests.Count == 0,
                "The caller-named address was contacted.\n" + strRefused + "\n\n" + oNamed.StrDiagnose());
            // And a caller told no is not then served anyway.
            Assert.True(oConfigured.ARequests.Count == 0,
                "A refused handoff reached the configured studio.\n" + oConfigured.StrDiagnose());
            Assert.False(Directory.Exists(Path.Combine(_strRoot, "stage")), "A refused handoff staged files.");

            // The same call without the address: the operator's studio, and
            // the result says which address that was.
            CallToolResult oResult = await oClient.CallToolAsync("handoff_to_studio", new Dictionary<string, object?>
            {
                ["runId"] = nRunId,
                ["stageDir"] = "stage",
                ["gcodeFilename"] = "part.gcode",
            });
            string strText = string.Join("\n", oResult.Content.OfType<TextContentBlock>().Select(c => c.Text));

            Assert.False(oResult.IsError == true, "The handoff without an address was refused:\n" + strText);
            List<string> aSeen = oConfigured.ARequests;
            Assert.True(aSeen.Any(s => s.StartsWith("GET /api/state", StringComparison.Ordinal)),
                "The configured studio was not asked for its state.\n" + oConfigured.StrDiagnose());
            Assert.True(aSeen.Any(s => s.StartsWith("POST /api/propose", StringComparison.Ordinal)),
                "The configured studio received no proposal.\n" + oConfigured.StrDiagnose());
            Assert.Contains("configured01", strText);
            Assert.Contains($"\"studio_url\":\"{oConfigured.StrUrl}\"", strText);
            Assert.True(oNamed.ARequests.Count == 0,
                "The caller-named address was contacted.\n" + oNamed.StrDiagnose());
        }
        finally
        {
            await oClient.DisposeAsync();
            oCts.Cancel();
            try { await oServerTask; } catch (OperationCanceledException) { }
        }
    }

    [Fact]
    public async Task AMalformedConfiguredAddressIsRefusedNamingTheVariable_AndNothingIsStaged()
    {
        long nRunId = NSeedRun();
        Environment.SetEnvironmentVariable("ODC_ROOT", _strRoot);
        Environment.SetEnvironmentVariable(StrEnvStudioUrl, "localhost:8770");

        (McpClient oClient, Task oServerTask, CancellationTokenSource oCts) =
            await McpProtocolTests.OConnectAsync(bVerify: false);
        try
        {
            CallToolResult oResult = await oClient.CallToolAsync("handoff_to_studio", new Dictionary<string, object?>
            {
                ["runId"] = nRunId,
                ["stageDir"] = "stage",
            });
            Assert.True(oResult.IsError);
            string strText = string.Join("\n", oResult.Content.OfType<TextContentBlock>().Select(c => c.Text));
            Assert.Contains(StrEnvStudioUrl, strText);
            Assert.Contains("localhost:8770", strText);
            Assert.False(Directory.Exists(Path.Combine(_strRoot, "stage")), "A refused handoff staged files.");
        }
        finally
        {
            await oClient.DisposeAsync();
            oCts.Cancel();
            try { await oServerTask; } catch (OperationCanceledException) { }
        }
    }

    [Theory]
    [InlineData(null, StudioConfig.StrDefaultUrl)]
    [InlineData("", StudioConfig.StrDefaultUrl)]
    [InlineData("http://127.0.0.1:8770", "http://127.0.0.1:8770")]
    [InlineData("http://studio.lan:8770/", "http://studio.lan:8770")]
    [InlineData("https://studio.lan/odc/", "https://studio.lan/odc")]
    public void TheConfiguredAddressIsUsed_UnsetMeansTheLoopbackDefault(string? strValue, string strExpected)
        => Assert.Equal(strExpected, StudioConfig.StrFrom(strValue));

    [Theory]
    [InlineData(" ")]
    [InlineData("localhost:8770")]
    [InlineData("studio.lan")]
    [InlineData("/api")]
    [InlineData("ftp://studio.lan")]
    [InlineData("file:///C:/studio")]
    [InlineData("http://user:pass@studio.lan")]
    [InlineData("http://studio.lan/?x=1")]
    [InlineData("http://studio.lan/#frag")]
    public void ASetButMalformedAddressIsRefusedNamingTheVariable_NeverTheDefault(string strValue)
    {
        McpGuardException oEx = Assert.Throws<McpGuardException>(() => StudioConfig.StrFrom(strValue));
        Assert.Contains(StudioConfig.StrEnvStudioUrl, oEx.Message);
    }

    /// <summary>
    /// What an MCP caller reads when the studio is down (ADR-0033). Until
    /// 2026-12-21 the tool passed on the handoff's own sentence, which ended
    /// "rerun with --offline to record a staged-offline handoff": advice for
    /// a command line, given to a caller whose tool has no such argument.
    /// The address is one nothing listens on.
    /// </summary>
    [Fact]
    public async Task AnUnreachableStudioIsReportedToAnMcpCallerWithItsOwnAdvice_NotTheCommandLines()
    {
        long nRunId = NSeedRun();
        Environment.SetEnvironmentVariable("ODC_ROOT", _strRoot);
        Environment.SetEnvironmentVariable(StrEnvStudioUrl, "http://127.0.0.1:1");

        (McpClient oClient, Task oServerTask, CancellationTokenSource oCts) =
            await McpProtocolTests.OConnectAsync(bVerify: false);
        try
        {
            CallToolResult oResult = await oClient.CallToolAsync("handoff_to_studio", new Dictionary<string, object?>
            {
                ["runId"] = nRunId,
                ["stageDir"] = "stage",
            });
            string strText = string.Join("\n", oResult.Content.OfType<TextContentBlock>().Select(c => c.Text));

            Assert.True(oResult.IsError, "A handoff to a studio that is not there was not an error:\n" + strText);
            string strStaged = Assert.Single(Directory.GetFiles(Path.Combine(_strRoot, "stage"), "*.stl"));
            Assert.Contains("AdvancedStudio unreachable at http://127.0.0.1:1 (", strText);
            Assert.EndsWith(
                $"The STL and its sidecar are staged at {strStaged}, " +
                "but no handoff was recorded and nothing was proposed. " +
                "The operator starts studio-core; this tool has no offline mode. " +
                "Call again when the studio answers.",
                strText);
            Assert.DoesNotContain("--offline", strText);
            Assert.DoesNotContain("rerun", strText);

            using Ledger oLedger = new(Path.Combine(_strRoot, "ledger.db"));
            Assert.Empty(oLedger.AHandoffs());
        }
        finally
        {
            await oClient.DisposeAsync();
            oCts.Cancel();
            try { await oServerTask; } catch (OperationCanceledException) { }
        }
    }

    /// <summary>
    /// The same failure on the command line keeps the hint it had: there
    /// <c>--offline</c> is an option the caller can give (ADR-0033).
    /// </summary>
    [Fact]
    public void AnUnreachableStudioOnTheCommandLineKeepsItsOfflineHint()
    {
        long nRunId = NSeedRun();
        string strStage = Path.Combine(_strRoot, "stage");

        (int nExit, string strOut, string strError) = CommandLineRunner.Run(
            "handoff", "--run", nRunId.ToString(CultureInfo.InvariantCulture),
            "--stage", strStage,
            "--studio", "http://127.0.0.1:1",
            "--artifacts", Path.Combine(_strRoot, "artifacts"),
            "--ledger", Path.Combine(_strRoot, "ledger.db"));

        Assert.Equal(1, nExit);
        Assert.Equal("", strOut);
        string strStaged = Assert.Single(Directory.GetFiles(strStage, "*.stl"));
        string strLine = strError.TrimEnd();
        Assert.StartsWith("AdvancedStudio unreachable at http://127.0.0.1:1 (", strLine);
        Assert.EndsWith(
            $"The STL and its sidecar are staged at {strStaged}, " +
            "but no handoff was recorded and nothing was proposed. " +
            "Start studio-core, or rerun with --offline, and without --studio, --upload or --print, to record a staged-offline handoff.",
            strLine);
        Assert.DoesNotContain("\n", strLine);
        Assert.DoesNotContain("this tool", strLine);
    }

    /// <summary>
    /// The command line passes <c>--studio</c> on as typed; the MCP route
    /// checks its address when it reads it. An address that is not http is
    /// one line saying what was left, with no hint to start a studio
    /// (ADR-0033). Until 2026-12-21 it left as an exception the handoff
    /// command did not catch.
    /// </summary>
    [Fact]
    public void AStudioAddressThatIsNotHttpOnTheCommandLineIsOneLineSayingWhatWasLeft()
    {
        long nRunId = NSeedRun();
        string strStage = Path.Combine(_strRoot, "stage");

        (int nExit, string strOut, string strError) = CommandLineRunner.Run(
            "handoff", "--run", nRunId.ToString(CultureInfo.InvariantCulture),
            "--stage", strStage,
            "--studio", "localhost:8770",
            "--artifacts", Path.Combine(_strRoot, "artifacts"),
            "--ledger", Path.Combine(_strRoot, "ledger.db"));

        Assert.Equal(1, nExit);
        Assert.Equal("", strOut);
        string strStaged = Assert.Single(Directory.GetFiles(strStage, "*.stl"));
        Assert.Equal(
            "The studio address 'localhost:8770' is not an absolute http or https address. " +
            $"The STL and its sidecar are staged at {strStaged}, " +
            "but no handoff was recorded and nothing was proposed.",
            strError.TrimEnd());
    }

    /// <summary>
    /// The same address on <c>compensate --propose-to-profile</c>. The record
    /// is written before the proposal is tried, so the refusal says it stands,
    /// as the unreachable-studio refusal does. Until 2026-12-21 the command
    /// ended as an unhandled NotSupportedException here, after printing the
    /// record's hash.
    /// </summary>
    [Fact]
    public void AStudioAddressThatIsNotHttpOnCompensateIsOneLineSayingTheRecordStands()
    {
        string strArtifacts = Path.Combine(_strRoot, "artifacts");
        string strLedger = Path.Combine(_strRoot, "ledger.db");
        string strDesign = Path.Combine(_strRoot, "design.stl");
        string strScan = Path.Combine(_strRoot, "scan.stl");
        using (OdcLibrary oLib = new(0.2f))
        {
            PicoGK.Mesh mshDesign = PicoGK.Utils.mshCreateCube(oLib, new Vector3(20, 30, 10), Vector3.Zero);
            mshDesign.SaveToStlFile(strDesign, PicoGK.Mesh.EStlUnit.MM);
            mshDesign.mshCreateTransformed(Matrix4x4.CreateScale(0.993f))
                .SaveToStlFile(strScan, PicoGK.Mesh.EStlUnit.MM);
        }
        string strComparison = CompareRun.Execute(
            strDesign, strScan, PicoGK.Mesh.EStlUnit.MM, 0.2f,
            strArtifacts, strLedger, "test-commit", "pla",
            OpenDesignCore.Import.EScanOrigin.MetrologyScan, null, 0.05f).ReportSha256;
        // Writes machines.json into the folder it is given; the reading is discarded.
        TestMachines.OCalibrated(_strRoot);

        (int nExit, string strOut, string strError) = CommandLineRunner.Run(
            "compensate", "--comparison", strComparison,
            "--max-axis-spread-pct", "0.2",
            "--artifacts", strArtifacts, "--ledger", strLedger,
            "--propose-to-profile", "pla",
            "--machines", Path.Combine(_strRoot, "machines.json"), "--machine-id", "bench",
            "--studio", "localhost:8770");

        Assert.Equal(1, nExit);
        Assert.Contains("  record sha256:", strOut);
        Assert.Equal(
            "The studio address 'localhost:8770' is not an absolute http or https address. "
            + "The compensation record is written; only the proposal did not reach the studio.",
            strError.TrimEnd());
    }

    [Fact]
    public void TheToolTakesNoAddressParameter()
    {
        // ADR-0025, as ADR-0018's alarm is for tolerances. Adding an address or
        // a program path to this signature is meant to break this test.
        System.Reflection.MethodInfo o = typeof(OdcTools).GetMethod(nameof(OdcTools.HandoffToStudio))!;
        string[] aParams = [.. o.GetParameters().Select(p => p.Name!)];
        Assert.Equal(["runId", "stageDir", "gcodeFilename"], aParams);
    }
}
