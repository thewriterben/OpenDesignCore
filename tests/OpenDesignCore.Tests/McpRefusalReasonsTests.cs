using System.Reflection;
using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using OpenDesignCore.Data;
using OpenDesignCore.Import;
using OpenDesignCore.Mcp;
using OpenDesignCore.Models;
using Xunit;

namespace OpenDesignCore.Tests;

/// <summary>
/// A refused call tells the caller why, for every tool (ADR-0031). Through
/// the wire, because that is where the reason was lost: a test that calls a
/// tool method sees the exception itself, and only the SDK decides whether
/// its message is sent.
/// </summary>
[Collection(ProcessEnvironmentCollection.StrName)]
public sealed class McpRefusalReasonsTests : IDisposable
{
    private const string StrMeasuredReference = "40.0:calibration block width, calipers";

    private readonly string? _strPrevRoot = Environment.GetEnvironmentVariable("ODC_ROOT");
    private readonly string? _strPrevRegistry = Environment.GetEnvironmentVariable(PartsRegistry.StrEnvVar);
    private readonly string _strTempDir = Directory.CreateTempSubdirectory("odc-mcp-reasons").FullName;
    private readonly string _strRoot;
    private readonly string _strRegistry;

    public McpRefusalReasonsTests()
    {
        // A root with the repository's reference data and nothing else: a
        // refused call must leave it so. Without the data folder every
        // run_enclosure ends at "data directory not found", before the model.
        _strRoot = Directory.CreateDirectory(Path.Combine(_strTempDir, "root")).FullName;
        string strFrom = Path.Combine(TestRegistry.StrRepoRoot(), "data");
        foreach (string strFile in Directory.EnumerateFiles(strFrom, "*", SearchOption.AllDirectories))
        {
            string strTo = Path.Combine(_strRoot, "data", Path.GetRelativePath(strFrom, strFile));
            Directory.CreateDirectory(Path.GetDirectoryName(strTo)!);
            File.Copy(strFile, strTo);
        }
        // Written before either variable is set: xunit does not call
        // Dispose when a constructor throws.
        _strRegistry = TestRegistry.StrWrite(Path.Combine(_strTempDir, "OpenPartsCore"));
        Environment.SetEnvironmentVariable("ODC_ROOT", _strRoot);
        Environment.SetEnvironmentVariable(PartsRegistry.StrEnvVar, _strRegistry);
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("ODC_ROOT", _strPrevRoot);
        Environment.SetEnvironmentVariable(PartsRegistry.StrEnvVar, _strPrevRegistry);
        Directory.Delete(_strTempDir, recursive: true);
    }

    private static async Task<T> OWithClientAsync<T>(Func<McpClient, Task<T>> oUse)
    {
        (McpClient oClient, Task oServerTask, CancellationTokenSource oCts) = await McpProtocolTests.OConnectAsync(bVerify: true);
        try
        {
            return await oUse(oClient);
        }
        finally
        {
            await oClient.DisposeAsync();
            oCts.Cancel();
            try { await oServerTask; } catch (OperationCanceledException) { }
        }
    }

    private static Task<CallToolResult> OCallAsync(string strTool, Dictionary<string, object?>? oArguments) =>
        OWithClientAsync(async oClient => await oClient.CallToolAsync(strTool, oArguments));

    private static string StrText(CallToolResult oResult) =>
        string.Join("\n", oResult.Content.OfType<TextContentBlock>().Select(oBlock => oBlock.Text));

    private void AssertNothingWasWritten() =>
        Assert.Equal(["data"], Directory.EnumerateFileSystemEntries(_strRoot).Select(Path.GetFileName));

    private static Dictionary<string, object?> OCradle(params (string strName, object? oValue)[] aMore)
    {
        Dictionary<string, object?> oArguments = new()
        {
            ["stlPath"] = "no-such-scan.stl",
            ["units"] = "mm",
            ["voxelMm"] = 0.3,
            ["clearanceMm"] = 0.4,
            ["scanOrigin"] = "metrology-scan",
        };
        foreach ((string strName, object? oValue) in aMore)
            oArguments[strName] = oValue;
        return oArguments;
    }

    // ── A tool with no catch of its own ────────────────────────────────

    /// <summary>
    /// <c>run_enclosure</c> catches nothing. Until 2026-12-21 each of these
    /// answered "An error occurred invoking 'run_enclosure'." and no more
    /// (measured over stdio at <c>e052b57</c>), while the command line printed
    /// the sentence asserted here.
    /// </summary>
    [Theory]
    [InlineData(0.5, -1.0, "The clearance must be >= 0 and the wall > 0 (--clearance-mm and --wall-mm; clearanceMm and wallMm over MCP).")]
    [InlineData(3.0, 2.4, "exceeds the resolution floor 1.2 mm")]
    public async Task AModelsRefusalReachesTheCaller(double fVoxelMm, double fWallMm, string strReason)
    {
        CallToolResult oResult = await OCallAsync("run_enclosure", new()
        {
            ["partId"] = TestRegistry.StrFixtureId,
            ["voxelMm"] = fVoxelMm,
            ["wallMm"] = fWallMm,
        });

        Assert.True(oResult.IsError);
        Assert.Contains(strReason, StrText(oResult));
        AssertNothingWasWritten();
    }

    /// <summary>
    /// A working root with no reference data. Until 2026-12-21 the caller
    /// was told only that the call failed.
    /// </summary>
    [Fact]
    public async Task AWorkingRootWithNoReferenceDataIsNamedToTheCaller()
    {
        Directory.Delete(Path.Combine(_strRoot, "data"), recursive: true);

        CallToolResult oResult = await OCallAsync(
            "run_enclosure", new() { ["partId"] = TestRegistry.StrFixtureId, ["voxelMm"] = 0.5 });

        Assert.True(oResult.IsError);
        Assert.Contains("data directory not found", StrText(oResult));
        Assert.Empty(Directory.EnumerateFileSystemEntries(_strRoot));
    }

    [Fact]
    public async Task AMeshFileThatIsNotThereIsNamedToTheCaller()
    {
        CallToolResult oResult = await OCallAsync("run_cradle", OCradle());

        Assert.True(oResult.IsError);
        Assert.Contains("Scan file not found", StrText(oResult));
    }

    [Theory]
    [InlineData("list_parts")]
    [InlineData("run_enclosure")]
    public async Task AMissingRegistryIsNamedToTheCaller(string strTool)
    {
        Environment.SetEnvironmentVariable(PartsRegistry.StrEnvVar, Path.Combine(_strTempDir, "no-registry-here"));

        CallToolResult oResult = await OCallAsync(strTool, strTool == "list_parts"
            ? null
            : new() { ["partId"] = TestRegistry.StrFixtureId, ["voxelMm"] = 0.5 });

        Assert.True(oResult.IsError);
        Assert.Contains("OpenPartsCore registry not found", StrText(oResult));
        Assert.Contains(PartsRegistry.StrEnvVar, StrText(oResult));
        AssertNothingWasWritten();
    }

    /// <summary>
    /// The list is named, not "every exception": a fault that is not a
    /// refused request keeps the SDK's sentence. A whole-number argument given
    /// a fraction fails inside the SDK's own binding with a JSON error whose
    /// message names no argument; it is the gap ADR-0031 leaves open.
    /// </summary>
    [Fact]
    public async Task AFaultThatIsNotOnTheListKeepsTheSdksSentence()
    {
        CallToolResult oResult = await OCallAsync("get_provenance", new() { ["runId"] = 1.5 });

        Assert.True(oResult.IsError);
        Assert.Equal("An error occurred invoking 'get_provenance'.", StrText(oResult));
    }

    [Fact]
    public void TheListIsTheFiveRefusalTypes()
    {
        Assert.True(McpRefusalReasons.BIsARefusal(new ArgumentException("x")));
        Assert.True(McpRefusalReasons.BIsARefusal(new ArgumentOutOfRangeException("x")));
        Assert.True(McpRefusalReasons.BIsARefusal(new ResolutionFloorException("x")));
        Assert.True(McpRefusalReasons.BIsARefusal(new GeometryValidationException("x")));
        Assert.True(McpRefusalReasons.BIsARefusal(new DataValidationException(["x"])));
        Assert.True(McpRefusalReasons.BIsARefusal(new ImportValidationException("x")));

        Assert.False(McpRefusalReasons.BIsARefusal(new InvalidOperationException("x")));
        Assert.False(McpRefusalReasons.BIsARefusal(new JsonException("x")));
        Assert.False(McpRefusalReasons.BIsARefusal(new IOException("x")));
        Assert.False(McpRefusalReasons.BIsARefusal(new NullReferenceException("x")));
    }

    /// <summary>
    /// The caller is sent the message; the server's log is sent the exception.
    /// Without the inner exception the log names McpGuardException for every
    /// refusal, and a registry that is not there reads like a negative wall.
    /// </summary>
    [Fact]
    public void ARefusalKeepsTheExceptionItWasMadeFrom()
    {
        var oThrown = new ResolutionFloorException("voxel size 3 mm exceeds the resolution floor 1.2 mm");

        McpGuardException oRefusal = McpRefusalReasons.OAsRefusal(oThrown);

        Assert.Equal(oThrown.Message, oRefusal.Message);
        Assert.Same(oThrown, oRefusal.InnerException);
        Assert.Contains(nameof(ResolutionFloorException), oRefusal.ToString());
    }

    // ── A required argument left out ───────────────────────────────────

    [Fact]
    public async Task EveryMissingRequiredArgumentIsNamedInOneSentence()
    {
        // Before the check the SDK failed on the first one it met and said
        // only "An error occurred invoking 'run_enclosure'."
        foreach (Dictionary<string, object?>? oArguments in new Dictionary<string, object?>?[] { null, [] })
        {
            CallToolResult oResult = await OCallAsync("run_enclosure", oArguments);

            Assert.True(oResult.IsError);
            Assert.Contains(
                "run_enclosure needs partId, voxelMm, which the call did not give. Nothing was run",
                StrText(oResult));
        }
        AssertNothingWasWritten();
    }

    [Fact]
    public async Task OneMissingRequiredArgumentIsNamedAlone()
    {
        CallToolResult oResult = await OCallAsync("run_enclosure", new() { ["voxelMm"] = 0.5 });

        Assert.True(oResult.IsError);
        Assert.Contains("run_enclosure needs partId, which the call did not give.", StrText(oResult));
    }

    [Fact]
    public async Task AnUnknownNameIsAnsweredBeforeAMissingOne()
    {
        // The spelling refusal says which name to write; "needs partId" alone
        // would leave the caller to find that part_id was the attempt.
        CallToolResult oResult = await OCallAsync("run_enclosure", new() { ["part_id"] = "x", ["voxelMm"] = 0.5 });

        Assert.True(oResult.IsError);
        Assert.Contains("\"part_id\" (did you mean \"partId\"?)", StrText(oResult));
        Assert.DoesNotContain("needs partId", StrText(oResult));
    }

    [Fact]
    public async Task TheSchemasRequiredListIsTheParametersWithNoDefault()
    {
        // The check trusts the schema's "required" list to be the arguments
        // the SDK cannot bind without. If the two ever differ, the check
        // would refuse a call the tool can answer, or pass one it cannot.
        Dictionary<string, string[]> oRequiredByTool = new[] { typeof(OdcTools), typeof(OdcVerifyTools) }
            .SelectMany(oType => oType.GetMethods(BindingFlags.Public | BindingFlags.Static))
            .Select(oMethod => (oMethod, oAttribute: oMethod.GetCustomAttribute<McpServerToolAttribute>()))
            .Where(o => o.oAttribute is not null)
            .ToDictionary(
                o => o.oAttribute!.Name!,
                o => o.oMethod.GetParameters()
                    .Where(oParameter => !oParameter.HasDefaultValue)
                    .Select(oParameter => oParameter.Name!)
                    .ToArray());

        IList<McpClientTool> aTools = await OWithClientAsync(async oClient => await oClient.ListToolsAsync());

        Assert.True(aTools.Count >= 15, $"Only {aTools.Count} tools were listed.");
        foreach (McpClientTool oTool in aTools)
            Assert.Equal(oRequiredByTool[oTool.Name], McpArgumentNames.AStrRequired(oTool.ProtocolTool.InputSchema));
    }

    // ── run_cradle: the clearance and the span ─────────────────────────

    [Fact]
    public async Task RunCradle_WithNoClearance_IsRefused_AndNothingRuns()
    {
        // Until 2026-12-21 this ran at 0.40 mm, where the command line ran
        // the same scan at 0.30 mm: two cradles by route (ADR-0031).
        Dictionary<string, object?> oArguments = OCradle();
        oArguments.Remove("clearanceMm");

        CallToolResult oResult = await OCallAsync("run_cradle", oArguments);

        Assert.True(oResult.IsError);
        Assert.Contains("run_cradle needs clearanceMm, which the call did not give.", StrText(oResult));
        AssertNothingWasWritten();
    }

    [Theory]
    [InlineData("metrology-scan")]
    [InlineData("cad-export")]
    public async Task RunCradle_WithASpanAndNoReference_IsRefused_AndNothingRuns(string strOrigin)
    {
        // Measured over stdio at e052b57: this call made the same cradle as
        // the call without the span, and said nothing about it.
        CallToolResult oResult = await OCallAsync(
            "run_cradle", OCradle(("scanOrigin", strOrigin), ("scaleReferenceSpan", 5.0)));

        Assert.True(oResult.IsError);
        Assert.Contains("scaleReferenceSpan is given without scaleReference, so it would not be used", StrText(oResult));
        AssertNothingWasWritten();
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-3.0)]
    public async Task RunCradle_WithAReferenceAndASpanThatIsNotPositive_IsRefused(double fSpan)
    {
        // Measured over stdio at e052b57: a span of -3 was read as no span,
        // and the cradle was made.
        CallToolResult oResult = await OCallAsync(
            "run_cradle", OCradle(("scaleReference", StrMeasuredReference), ("scaleReferenceSpan", fSpan)));

        Assert.True(oResult.IsError);
        Assert.Contains("measured span must be positive", StrText(oResult));
        AssertNothingWasWritten();
    }

    [Fact]
    public async Task RunCradle_PhotogrammetryWithASpanAndNoReference_KeepsItsOlderAnswer()
    {
        CallToolResult oResult = await OCallAsync(
            "run_cradle", OCradle(("scanOrigin", "photogrammetry"), ("scaleReferenceSpan", 5.0)));

        Assert.True(oResult.IsError);
        Assert.Contains("scale-free", StrText(oResult));
    }

    [Fact]
    public async Task RunCradle_WithASpanGivenAsNull_IsACallWithNoSpan()
    {
        // The span is optional and may be sent as null: the call goes on to
        // the mesh, which is not there.
        CallToolResult oResult = await OCallAsync("run_cradle", OCradle(("scaleReferenceSpan", null)));

        Assert.True(oResult.IsError);
        Assert.Contains("Scan file not found", StrText(oResult));
    }

    // ── A reason names what the caller typed ───────────────────────────

    /// <summary>
    /// Until 2026-12-21 this reason told an MCP caller to give
    /// <c>--scale-ref-span</c>, an option only the command line has. The span
    /// is checked before the mesh is read, so no scan file is needed.
    /// </summary>
    [Fact]
    public async Task RunCradle_PhotogrammetryWithAReferenceAndNoSpan_NamesTheMcpArgument()
    {
        CallToolResult oResult = await OCallAsync(
            "run_cradle", OCradle(("scanOrigin", "photogrammetry"), ("scaleReference", StrMeasuredReference)));

        Assert.True(oResult.IsError);
        Assert.Contains("(--scale-ref-span; scaleReferenceSpan over MCP)", StrText(oResult));
        AssertNothingWasWritten();
    }

    /// <summary>
    /// Until 2026-12-21 this reason named the C# property <c>MarginMm</c>;
    /// the caller typed <c>marginMm</c>.
    /// </summary>
    [Fact]
    public async Task RunModulePlate_ANegativeMargin_NamesTheMcpArgument()
    {
        TestRegistry.StrWriteEntry(
            _strRegistry, "electronic", "test-board.json", ModulePlateTests.OTestRecord().ToJsonString());

        CallToolResult oResult = await OCallAsync("run_module_plate", new()
        {
            ["partId"] = ModulePlateTests.StrTestId,
            ["plateThicknessMm"] = 3.0,
            ["marginMm"] = -1.0,
            ["postHeightMm"] = 5.0,
            ["postDiameterMm"] = 8.0,
            ["screwDiameterMm"] = 3.0,
            ["holeClearanceMm"] = 0.5,
            ["voxelMm"] = 0.5,
        });

        Assert.True(oResult.IsError);
        Assert.Contains("the margin (--margin-mm; marginMm over MCP) must be 0 or more", StrText(oResult));
        AssertNothingWasWritten();
    }

    // ── The program itself ─────────────────────────────────────────────

    [Fact]
    public async Task TheShippedServerPassesTheReasonToo()
    {
        // The other tests build their own server. This one starts the real
        // program, so it fails if Program.cs stops registering the filter.
        await using McpClient oClient = await McpClient.CreateAsync(new StdioClientTransport(new StdioClientTransportOptions
        {
            Command = "dotnet",
            Arguments = [Path.Combine(AppContext.BaseDirectory, "opendesigncore-mcp.dll")],
            EnvironmentVariables = new Dictionary<string, string?>
            {
                ["ODC_ROOT"] = _strRoot,
                [PartsRegistry.StrEnvVar] = _strRegistry,
            },
        }));

        CallToolResult oRefused = await oClient.CallToolAsync("run_enclosure", new Dictionary<string, object?>
        {
            ["partId"] = TestRegistry.StrFixtureId,
            ["voxelMm"] = 0.5,
            ["wallMm"] = -1.0,
        });
        Assert.True(oRefused.IsError);
        Assert.Contains("The clearance must be >= 0 and the wall > 0 (--clearance-mm and --wall-mm; clearanceMm and wallMm over MCP).", StrText(oRefused));

        CallToolResult oMissing = await oClient.CallToolAsync("run_enclosure", new Dictionary<string, object?> { ["voxelMm"] = 0.5 });
        Assert.True(oMissing.IsError);
        Assert.Contains("run_enclosure needs partId, which the call did not give.", StrText(oMissing));
    }
}
