using System.Reflection;
using System.Text.Json.Nodes;
using Xunit;

namespace OpenDesignCore.Tests;

/// <summary>
/// <c>--voxel-mm</c> on the command line (ADR-0003): <see cref="VoxelOption"/>
/// itself, then each of the eight commands that run a model, called through
/// the executable's own entry point.
///
/// <para>
/// In the process-environment collection because the command tests swap
/// <see cref="Console.Out"/> and <see cref="Console.Error"/>, which are
/// process-global like the environment. Every refusal returns before a model
/// runs, so those write nothing to disk; the runs write to a temp folder.
/// </para>
/// </summary>
[Collection(ProcessEnvironmentCollection.StrName)]
public sealed class VoxelOptionTests : IDisposable
{
    private readonly string _strTempDir = Directory.CreateTempSubdirectory("odc-voxel-").FullName;

    public void Dispose() => Directory.Delete(_strTempDir, recursive: true);

    private static Dictionary<string, string> OOpts(string strValue) => new() { ["voxel-mm"] = strValue };

    [Theory]
    [InlineData("0.2", 0.2f)]
    [InlineData("0.0625", 0.0625f)]
    [InlineData("1e-3", 0.001f)]
    public void BTryRead_AcceptsAFinitePositiveNumber(string strValue, float fExpected)
    {
        Assert.True(VoxelOption.BTryRead(OOpts(strValue), out float fVoxelMm, out string strError), strError);
        Assert.Equal(fExpected, fVoxelMm);
        Assert.Equal("", strError);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-0")]
    [InlineData("-1")]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    [InlineData("-Infinity")]
    [InlineData("1e40")] // past float's range: .NET reads it as Infinity, not as an error
    public void BTryRead_RefusesANumberThatIsNotAVoxelSize(string strValue)
    {
        Assert.False(VoxelOption.BTryRead(OOpts(strValue), out _, out string strError));
        Assert.Contains("finite number of millimetres above zero", strError);
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("0.2mm")]
    [InlineData("0,1")]
    public void BTryRead_RefusesTextThatIsNotANumber(string strValue)
    {
        Assert.False(VoxelOption.BTryRead(OOpts(strValue), out _, out string strError));
        Assert.Contains("is not a number of millimetres", strError);
    }

    [Fact]
    public void BTryRead_RefusesAMissingValue()
    {
        Assert.False(VoxelOption.BTryRead(new Dictionary<string, string>(), out _, out string strError));
        Assert.Contains("required and takes no default", strError);
    }

    /// <summary>
    /// Each command with the flags it checks before <c>--voxel-mm</c>, so the
    /// voxel is the first thing it can refuse. None of the files named exists:
    /// no command opens one before the voxel check.
    /// </summary>
    public static TheoryData<string[]> Commands => new()
    {
        new[] { "run-enclosure" },
        new[] { "run-cradle", "--stl", "scan.stl", "--units", "mm" },
        new[] { "compare", "--design", "design.stl", "--scan", "scan.stl", "--units", "mm" },
        new[] { "run-calibration-block", "--instrument-accuracy-mm", "0.02" },
        new[] { "run-lens-gauge" },
        new[] { "run-camera-mount" },
        new[] { "run-sensor-node-enclosure" },
        new[] { "run-module-plate", "--part", "electronic/esp32-s3-wroom-1" },
    };

    [Theory]
    [MemberData(nameof(Commands))]
    public void Command_RefusesAVoxelSizeThatIsNotOne_WithExitCode2(string[] aCommand)
    {
        foreach (string strValue in new[] { "0", "-1", "NaN", "Infinity", "abc" })
        {
            (int nExit, _, string strError) = Run([.. aCommand, "--voxel-mm", strValue]);
            Assert.True(nExit == 2, $"{aCommand[0]} --voxel-mm {strValue}: exit {nExit}, stderr: {strError}");
            Assert.Contains($"--voxel-mm {(strValue == "abc" ? "'abc'" : strValue)} is not", strError);
        }
    }

    [Theory]
    [MemberData(nameof(Commands))]
    public void Command_RefusesAMissingVoxelSize_WithExitCode2(string[] aCommand)
    {
        (int nExit, _, string strError) = Run(aCommand);
        Assert.True(nExit == 2, $"{aCommand[0]}: exit {nExit}, stderr: {strError}");
        Assert.Contains("--voxel-mm is required and takes no default", strError);
    }

    /// <summary>
    /// The two commands that fell back to the model's floor until 2026-12-20
    /// now refuse, and name the floor so the caller can choose.
    /// </summary>
    [Theory]
    [InlineData("run-calibration-block --instrument-accuracy-mm 0.02", "block", 0.2f)]
    [InlineData("run-lens-gauge", "gauge", 0.0625f)]
    public void FormerlyDefaultedCommand_NamesTheFloorWhenTheVoxelIsMissing(
        string strCommand, string strWhat, float fFloorMm)
    {
        (int nExit, _, string strError) = Run(strCommand.Split(' '));
        Assert.Equal(2, nExit);
        Assert.Contains($"This {strWhat}'s resolution floor is {fFloorMm:F4} mm", strError);
    }

    /// <summary>
    /// The floor note says what is accepted, so it follows only a missing
    /// value: after a refused 0 it would read as if 0 were acceptable.
    /// </summary>
    [Theory]
    [InlineData("run-calibration-block --instrument-accuracy-mm 0.02 --voxel-mm 0")]
    [InlineData("run-lens-gauge --voxel-mm abc")]
    public void FormerlyDefaultedCommand_NamesNoFloorWhenTheVoxelIsGivenAndWrong(string strCommand)
    {
        (int nExit, _, string strError) = Run(strCommand.Split(' '));
        Assert.Equal(2, nExit);
        Assert.DoesNotContain("resolution floor", strError);
    }

    /// <summary>
    /// Each voxel size is finer than that model's floor and differs from it, so
    /// a command that dropped the value and fell back to the floor would print
    /// and record another figure. A value equal to the default would hide that,
    /// as scale 1.0 hid an ignored scale argument (CLAUDE.md).
    /// </summary>
    public static TheoryData<string[], string, string> Runs => new()
    {
        {
            new[] { "run-calibration-block", "--instrument-accuracy-mm", "0.02", "--voxel-mm", "0.15" },
            "--voxel-mm 0.1500", "0.1500"
        },
        { new[] { "run-lens-gauge", "--voxel-mm", "0.05" }, "(voxel 0.0500 mm)", "0.0500" },
        {
            // Floor for these figures: the 0.25 mm hole clearance.
            new[]
            {
                "run-module-plate", "--part", "electronic/sparkfun-15440-bme280-qwiic", "--voxel-mm", "0.2",
                "--plate-thickness-mm", "2", "--margin-mm", "1", "--post-height-mm", "4",
                "--post-diameter-mm", "6", "--screw-diameter-mm", "2.5", "--hole-clearance-mm", "0.25",
            },
            "(voxel 0.2000 mm)", "0.2000"
        },
    };

    [Theory]
    [MemberData(nameof(Runs))]
    public void Command_RunsWithTheVoxelSizeGiven_AndRecordsIt(
        string[] aCommand, string strPrinted, string strRecorded)
    {
        string strArtifacts = Path.Combine(_strTempDir, "artifacts");
        List<string> aArgs = [.. aCommand, "--artifacts", strArtifacts, "--ledger", Path.Combine(_strTempDir, "ledger.db")];
        if (aCommand[0] == "run-module-plate")
        {
            // The board comes from the registry: skipped without a sibling
            // OpenPartsCore checkout, as ModulePlateTests is.
            string? strParts = TestRegistry.StrSiblingRegistryOrNull();
            if (strParts is null)
                return;
            aArgs.AddRange(["--parts", strParts]);
        }

        (int nExit, string strOut, string strError) = Run([.. aArgs]);
        Assert.True(nExit == 0, $"exit {nExit}, stderr: {strError}");
        Assert.Contains(strPrinted, strOut);
        string[] aSidecars = Directory.GetFiles(strArtifacts, "*.provenance.json", SearchOption.AllDirectories);
        Assert.NotEmpty(aSidecars);
        foreach (string strSidecar in aSidecars)
            Assert.Equal(
                new string?[] { strRecorded },
                AVoxelSizesIn(JsonNode.Parse(File.ReadAllText(strSidecar))).Distinct().ToArray());
    }

    private static IEnumerable<string?> AVoxelSizesIn(JsonNode? oNode) => oNode switch
    {
        JsonObject o => o.SelectMany(kv => kv.Key == "voxel_size_mm" ? [kv.Value?.ToString()] : AVoxelSizesIn(kv.Value)),
        JsonArray a => a.SelectMany(AVoxelSizesIn),
        _ => [],
    };

    private static (int nExit, string strOut, string strError) Run(params string[] aArgs)
    {
        MethodInfo oEntry = typeof(VoxelOption).Assembly.EntryPoint
            ?? throw new InvalidOperationException("The OpenDesignCore assembly has no entry point.");
        TextWriter oSavedOut = Console.Out;
        TextWriter oSavedError = Console.Error;
        using StringWriter oOut = new();
        using StringWriter oError = new();
        Console.SetOut(oOut);
        Console.SetError(oError);
        try
        {
            object? oExit = oEntry.Invoke(null, new object[] { aArgs });
            return ((int)oExit!, oOut.ToString(), oError.ToString());
        }
        finally
        {
            Console.SetOut(oSavedOut);
            Console.SetError(oSavedError);
        }
    }
}
