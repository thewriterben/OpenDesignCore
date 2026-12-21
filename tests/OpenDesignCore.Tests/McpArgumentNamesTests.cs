using System.Reflection;
using System.Text.Json;
using ModelContextProtocol;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using OpenDesignCore.Mcp;
using Xunit;

namespace OpenDesignCore.Tests;

/// <summary>
/// An argument name a tool does not declare is refused before the tool runs.
/// Through the wire, because the names exist only there: the SDK drops an
/// unknown name before it calls the tool method, so no test that calls the
/// method can see one.
/// </summary>
[Collection(ProcessEnvironmentCollection.StrName)]
public sealed class McpArgumentNamesTests : IDisposable
{
    private readonly string? _strPrevRoot = Environment.GetEnvironmentVariable("ODC_ROOT");
    private readonly string? _strPrevRegistry = Environment.GetEnvironmentVariable(OpenDesignCore.Data.PartsRegistry.StrEnvVar);
    private readonly string _strTempDir = Directory.CreateTempSubdirectory("odc-mcp-args").FullName;
    private readonly string _strRoot;

    public McpArgumentNamesTests()
    {
        // An empty root: a refused call must leave it empty.
        _strRoot = Directory.CreateDirectory(Path.Combine(_strTempDir, "root")).FullName;
        // Written before either variable is set: xunit does not call
        // Dispose when a constructor throws.
        string strRegistry = TestRegistry.StrWrite(Path.Combine(_strTempDir, "OpenPartsCore"));
        Environment.SetEnvironmentVariable("ODC_ROOT", _strRoot);
        Environment.SetEnvironmentVariable(OpenDesignCore.Data.PartsRegistry.StrEnvVar, strRegistry);
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("ODC_ROOT", _strPrevRoot);
        Environment.SetEnvironmentVariable(OpenDesignCore.Data.PartsRegistry.StrEnvVar, _strPrevRegistry);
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

    [Fact]
    public async Task AnOptionalArgumentInAnotherSpellingIsRefused_AndNothingRuns()
    {
        // Before the check this call ran at the default clearance and said nothing.
        CallToolResult oResult = await OCallAsync("run_enclosure", new()
        {
            ["partId"] = TestRegistry.StrFixtureId,
            ["voxelMm"] = 0.5,
            ["clearance_mm"] = 0.9,
        });

        Assert.True(oResult.IsError);
        string strText = StrText(oResult);
        Assert.Contains("run_enclosure has no argument \"clearance_mm\" (did you mean \"clearanceMm\"?).", strText);
        Assert.Contains("Its arguments are: partId, voxelMm, clearanceMm, wallMm.", strText);
        Assert.Contains("Nothing was run", strText);
        Assert.Empty(Directory.EnumerateFileSystemEntries(_strRoot));
    }

    [Fact]
    public async Task RequiredArgumentsInAnotherSpellingAreNamed_NotLeftToTheSdksBareSentence()
    {
        CallToolResult oResult = await OCallAsync("run_enclosure", new()
        {
            ["part_id"] = TestRegistry.StrFixtureId,
            ["voxel_mm"] = 0.5,
        });

        Assert.True(oResult.IsError);
        string strText = StrText(oResult);
        Assert.Contains("\"part_id\" (did you mean \"partId\"?), \"voxel_mm\" (did you mean \"voxelMm\"?)", strText);
        Assert.Empty(Directory.EnumerateFileSystemEntries(_strRoot));
    }

    [Theory]
    [InlineData("includeReason", false)]
    [InlineData("IncludeReasons", true)]
    [InlineData("include_reasons", true)]
    public async Task ANameThatIsNearlyRightIsRefused_AndOnlyAnotherSpellingIsOffered(string strName, bool bOffered)
    {
        CallToolResult oResult = await OCallAsync("list_parts", new() { [strName] = true });

        Assert.True(oResult.IsError);
        string strText = StrText(oResult);
        Assert.Contains($"list_parts has no argument \"{strName}\"", strText);
        Assert.Contains("Its arguments are: includeReasons, fullCitations.", strText);
        Assert.Equal(bOffered, strText.Contains("(did you mean \"includeReasons\"?)", StringComparison.Ordinal));
        Assert.Equal(bOffered, strText.Contains("did you mean", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("clearance_mm", "clearanceMm")]
    [InlineData("ClearanceMm", "clearanceMm")]
    [InlineData("clearance-mm", "clearanceMm")]
    [InlineData("CLEARANCE_MM", "clearanceMm")]
    [InlineData("part_id", "partId")]
    // Letters short, a letter over, a different word, or nothing left to
    // compare: not a spelling of any name.
    [InlineData("clearanceM", null)]
    [InlineData("clearanceMms", null)]
    [InlineData("clearance", null)]
    [InlineData("gap_mm", null)]
    [InlineData("", null)]
    [InlineData("_", null)]
    public void OnlyTheSameNameInAnotherSpellingIsOffered(string strUnknown, string? strExpected) =>
        Assert.Equal(strExpected, McpArgumentNames.StrSuggestionOrNull(
            strUnknown, ["partId", "voxelMm", "clearanceMm", "wallMm"]));

    [Fact]
    public void ANeighbouringNameIsNeverOffered()
    {
        // The pairs that sit one or two letters apart in the real tools.
        string[] aDeclared = ["boardHolePitchXMm", "boardHolePitchYMm", "clipMinGripMm", "clipMaxGripMm"];

        Assert.Null(McpArgumentNames.StrSuggestionOrNull("boardHolePitchZMm", aDeclared));
        Assert.Null(McpArgumentNames.StrSuggestionOrNull("boardHolePitchMm", aDeclared));
        Assert.Null(McpArgumentNames.StrSuggestionOrNull("clipMidGripMm", aDeclared));
        Assert.Equal("boardHolePitchYMm", McpArgumentNames.StrSuggestionOrNull("board_hole_pitch_y_mm", aDeclared));
    }

    [Fact]
    public void TwoDeclaredNamesInOneSpellingOfferNeither()
    {
        // No tool has such a pair today; if one ever does, a guess between them is a coin toss.
        Assert.Null(McpArgumentNames.StrSuggestionOrNull("part-id", ["partId", "part_id"]));
    }

    [Fact]
    public void ARefusalShowsEightUnknownNamesAndCountsTheRest_InOneOrder()
    {
        string[] aGiven = ["k", "j", "i", "h", "g", "f", "e", "d", "c", "b", "a", "partId"];

        McpGuardException oError = Assert.Throws<McpGuardException>(() =>
            McpArgumentNames.Check("some_tool", aGiven, ["partId"]));

        Assert.StartsWith(
            "some_tool has no argument \"a\", \"b\", \"c\", \"d\", \"e\", \"f\", \"g\", \"h\" and 3 more. "
            + "Its arguments are: partId. Nothing was run",
            oError.Message);
        Assert.DoesNotContain("\"i\"", oError.Message);
    }

    [Fact]
    public void ACallersNameCannotPassForPartOfTheRefusal()
    {
        string strLong = new('x', McpArgumentNames.NMaxShownNameLength + 30);
        string strForged = "a\". Its arguments are: studioUrl.\nNothing";

        McpGuardException oError = Assert.Throws<McpGuardException>(() =>
            McpArgumentNames.Check("some_tool", [strLong, strForged], ["partId"]));

        Assert.Contains("\"" + new string('x', McpArgumentNames.NMaxShownNameLength) + "...\"", oError.Message);
        Assert.DoesNotContain(new string('x', McpArgumentNames.NMaxShownNameLength + 1), oError.Message);
        // The quote and the line break arrive escaped, inside the name's own quotes.
        Assert.DoesNotContain("\n", oError.Message);
        Assert.DoesNotContain("a\". Its", oError.Message);
        Assert.Contains("Its arguments are: partId.", oError.Message);
    }

    [Fact]
    public void ANameCutInsideATwoUnitCharacterIsStillRefusedWithItsReason()
    {
        // 63 letters, then one character that takes two UTF-16 units: a cut
        // at 64 units would keep half of it.
        string strName = new string('x', McpArgumentNames.NMaxShownNameLength - 1) + "\U0001F600" + "tail";

        McpGuardException oError = Assert.Throws<McpGuardException>(() =>
            McpArgumentNames.Check("some_tool", [strName], ["partId"]));

        Assert.Contains("\"" + new string('x', McpArgumentNames.NMaxShownNameLength - 1) + "...\"", oError.Message);
    }

    [Fact]
    public async Task TheDeclaredNameStillReachesTheTool()
    {
        // The effect against its absence: the same tool, with and without the
        // argument, both accepted and answering differently.
        // list_parts reads the repository's data folder, so it gets the real root.
        Environment.SetEnvironmentVariable("ODC_ROOT", TestRegistry.StrRepoRoot());
        CallToolResult oWithout = await OCallAsync("list_parts", new());
        CallToolResult oWith = await OCallAsync("list_parts", new() { ["includeReasons"] = true });

        Assert.NotEqual(true, oWithout.IsError);
        Assert.NotEqual(true, oWith.IsError);
        Assert.True(StrText(oWith).Length > StrText(oWithout).Length,
            "includeReasons: true did not lengthen the answer, so it did not reach the tool.");
    }

    [Fact]
    public async Task AToolWithNoArgumentsRefusesAny_AndAnswersWithNone()
    {
        CallToolResult oRefused = await OCallAsync("list_models", new() { ["bogus"] = 1 });
        Assert.True(oRefused.IsError);
        Assert.Contains("list_models has no argument \"bogus\". list_models takes no arguments.", StrText(oRefused));

        Assert.NotEqual(true, (await OCallAsync("list_models", new())).IsError);
        Assert.NotEqual(true, (await OCallAsync("list_models", null)).IsError);
    }

    [Fact]
    public async Task ACallToAToolTheServerDoesNotHaveIsStillTheSdksOwnError()
    {
        McpProtocolException oError = await Assert.ThrowsAsync<McpProtocolException>(() =>
            OCallAsync("no_such_tool", new() { ["a"] = 1 }));
        Assert.Contains("Unknown tool", oError.Message);
    }

    [Fact]
    public async Task EveryToolsSchemaDeclaresExactlyItsMethodsParameters()
    {
        // The check trusts the schema to list what the SDK binds. If the two
        // ever differ, the check would refuse a real argument or pass a dead one.
        Dictionary<string, string[]> oParametersByTool = new[] { typeof(OdcTools), typeof(OdcVerifyTools) }
            .SelectMany(oType => oType.GetMethods(BindingFlags.Public | BindingFlags.Static))
            .Select(oMethod => (oMethod, oAttribute: oMethod.GetCustomAttribute<McpServerToolAttribute>()))
            .Where(o => o.oAttribute is not null)
            .ToDictionary(
                o => o.oAttribute!.Name!,
                o => o.oMethod.GetParameters().Select(oParameter => oParameter.Name!).ToArray());

        IList<McpClientTool> aTools = await OWithClientAsync(async oClient => await oClient.ListToolsAsync());

        Assert.Equal(oParametersByTool.Keys.Order(StringComparer.Ordinal), aTools.Select(oTool => oTool.Name).Order(StringComparer.Ordinal));
        Assert.True(aTools.Count >= 15, $"Only {aTools.Count} tools were listed.");
        foreach (McpClientTool oTool in aTools)
        {
            IReadOnlyList<string> aDeclared = McpArgumentNames.AStrDeclared(oTool.ProtocolTool.InputSchema);
            Assert.Equal(oParametersByTool[oTool.Name], aDeclared);
            McpArgumentNames.Check(oTool.Name, aDeclared, aDeclared);
        }
    }

    [Fact]
    public async Task TheShippedServerRefusesToo()
    {
        // The other tests build their own server. This one starts the real
        // program, so it fails if Program.cs stops registering the check.
        await using McpClient oClient = await McpClient.CreateAsync(new StdioClientTransport(new StdioClientTransportOptions
        {
            Command = "dotnet",
            Arguments = [Path.Combine(AppContext.BaseDirectory, "opendesigncore-mcp.dll")],
            EnvironmentVariables = new Dictionary<string, string?> { ["ODC_ROOT"] = _strRoot },
        }));

        CallToolResult oRefused = await oClient.CallToolAsync("list_models", new Dictionary<string, object?> { ["bogus"] = 1 });
        Assert.True(oRefused.IsError);
        Assert.Contains("list_models takes no arguments.", StrText(oRefused));

        Assert.NotEqual(true, (await oClient.CallToolAsync("list_models")).IsError);
    }
}
