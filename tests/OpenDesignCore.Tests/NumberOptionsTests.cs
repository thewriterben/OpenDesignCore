using OpenDesignCore.Runs;
using Xunit;

namespace OpenDesignCore.Tests;

/// <summary>
/// Number options on the command line: <see cref="NumberOptions"/> itself,
/// then every number option of every command, called through the
/// executable's own entry point.
///
/// <para>
/// The value that matters most is <c>2,5</c>. Until 2026-12-20 it was read as
/// 25, because the default parse takes a comma as a thousands mark, and the
/// run went on with exit code 0.
/// </para>
///
/// <para>
/// In the process-environment collection because the command tests swap
/// <see cref="Console.Out"/> and <see cref="Console.Error"/>. Every refusal
/// returns before a model runs, and the tests check that nothing was written.
/// </para>
/// </summary>
[Collection(ProcessEnvironmentCollection.StrName)]
public sealed class NumberOptionsTests : IDisposable
{
    private readonly string _strTempDir = Directory.CreateTempSubdirectory("odc-numbers-").FullName;

    public void Dispose() => Directory.Delete(_strTempDir, recursive: true);

    private static NumberOptions ONumbers(string strValue) => new(new Dictionary<string, string> { ["x-mm"] = strValue });

    private static string StrRefusals(NumberOptions oNumbers)
    {
        using StringWriter oError = new();
        oNumbers.BRefused(oError);
        return oError.ToString();
    }

    [Theory]
    [InlineData("2.5", 2.5f)]
    [InlineData("-1", -1f)]
    [InlineData("0", 0f)]
    [InlineData("1e-3", 0.001f)]
    [InlineData(".5", 0.5f)]
    [InlineData("+2", 2f)]
    public void ANumberIsRead(string strValue, float fExpected)
    {
        NumberOptions oNumbers = ONumbers(strValue);

        Assert.Equal(fExpected, oNumbers.FSingleOr("x-mm", 99f));
        Assert.Equal(fExpected, oNumbers.FSingle("x-mm"));
        Assert.Equal((double)fExpected, oNumbers.FDouble("x-mm")!.Value, 6);
        Assert.Equal("", StrRefusals(oNumbers));
    }

    [Theory]
    [InlineData("2,5")] // a decimal comma: read as 25 until 2026-12-20
    [InlineData("1,000")]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("2.5mm")]
    [InlineData("0x10")]
    public void TextThatIsNotANumberIsRefused_AndTheReadIsNotAValue(string strValue)
    {
        NumberOptions oNumbers = ONumbers(strValue);

        Assert.True(float.IsNaN(oNumbers.FSingleOr("x-mm", 99f)));
        Assert.Equal($"--x-mm '{strValue}' is not a number. Write it with a decimal point and no unit, such as 2.5.",
            StrRefusals(oNumbers).TrimEnd());

        NumberOptions oAsDouble = ONumbers(strValue);
        Assert.True(double.IsNaN(oAsDouble.FDoubleRequired("x-mm", "missing")));
        Assert.Contains($"--x-mm '{strValue}' is not a number.", StrRefusals(oAsDouble));
    }

    [Theory]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    [InlineData("-Infinity")]
    [InlineData("1e40")] // past float's range: .NET reads it as Infinity, not as an error
    public void ANumberThatIsNotFiniteIsRefused(string strValue)
    {
        NumberOptions oNumbers = ONumbers(strValue);

        Assert.True(float.IsNaN(oNumbers.FSingleRequired("x-mm", "missing")));
        Assert.Equal($"--x-mm {strValue} is not a finite number.", StrRefusals(oNumbers).TrimEnd());
    }

    [Fact]
    public void ADoubleKeepsItsOwnRange()
    {
        // 1e40 is past float's range and inside double's.
        NumberOptions oNumbers = ONumbers("1e40");
        Assert.Equal(1e40, oNumbers.FDouble("x-mm"));
        Assert.Equal("", StrRefusals(oNumbers));

        NumberOptions oPast = ONumbers("1e400");
        Assert.True(double.IsNaN(oPast.FDouble("x-mm")!.Value));
        Assert.Equal("--x-mm 1e400 is not a finite number.", StrRefusals(oPast).TrimEnd());
    }

    [Fact]
    public void AnOptionThatIsNotGiven_TakesItsDefault_OrIsNull_OrIsRefusedInTheCallersWords()
    {
        NumberOptions oNumbers = new(new Dictionary<string, string>());

        Assert.Equal(2.4f, oNumbers.FSingleOr("wall-mm", 2.4f));
        Assert.Null(oNumbers.FSingle("wall-mm"));
        Assert.Null(oNumbers.FDouble("bbox-tol-mm"));
        Assert.Equal(7, oNumbers.NInt32Or("bore-count", 7));
        Assert.Null(oNumbers.BSwitch("lens-on-low-z-face"));
        Assert.Equal("", StrRefusals(oNumbers));

        Assert.True(float.IsNaN(oNumbers.FSingleRequired("tolerance-mm", "--tolerance-mm is required.")));
        Assert.True(double.IsNaN(oNumbers.FDoubleRequired("volume-tol-pct", "--volume-tol-pct is required.")));
        Assert.Equal(0, oNumbers.NInt64Required("run", "--run is required."));
        Assert.Equal(
            ["--tolerance-mm is required.", "--volume-tol-pct is required.", "--run is required."],
            StrRefusals(oNumbers).Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries));
    }

    [Theory]
    [InlineData("7", 7)]
    [InlineData("-3", -3)]
    public void AWholeNumberIsRead(string strValue, int nExpected)
    {
        NumberOptions oNumbers = new(new Dictionary<string, string> { ["n"] = strValue });

        Assert.Equal(nExpected, oNumbers.NInt32Or("n", 99));
        Assert.Equal(nExpected, oNumbers.NInt64Required("n", "missing"));
        Assert.Equal("", StrRefusals(oNumbers));
    }

    [Theory]
    [InlineData("2,5")]
    [InlineData("1,000")]
    [InlineData("2.5")]
    [InlineData("1e2")]
    [InlineData("abc")]
    [InlineData("NaN")]
    [InlineData("")]
    public void TextThatIsNotAWholeNumberIsRefused(string strValue)
    {
        NumberOptions oNumbers = new(new Dictionary<string, string> { ["n"] = strValue });

        Assert.Equal(0, oNumbers.NInt32Or("n", 99));
        Assert.Equal(0, oNumbers.NInt64Required("n", "missing"));
        Assert.Equal(
            [$"--n '{strValue}' is not a whole number.", $"--n '{strValue}' is not a whole number."],
            StrRefusals(oNumbers).Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries));
    }

    [Fact]
    public void ASwitchTakesTrueOrFalse_AndNothingElse()
    {
        Assert.True(new NumberOptions(new Dictionary<string, string> { ["s"] = "true" }).BSwitch("s"));
        Assert.False(new NumberOptions(new Dictionary<string, string> { ["s"] = "False" }).BSwitch("s"));

        NumberOptions oNumbers = new(new Dictionary<string, string> { ["s"] = "yes" });
        Assert.False(oNumbers.BSwitch("s"));
        Assert.Equal("--s 'yes' is not true or false.", StrRefusals(oNumbers).TrimEnd());
    }

    /// <summary>
    /// Every number option of every command: the arguments that reach its
    /// read, the option, and how it is read (f: float, d: double, n: whole).
    /// </summary>
    public static TheoryData<string[], string, char> NumberOptionsByCommand()
    {
        string[] aCradle =
        [
            "run-cradle", "--stl", "scan.stl", "--units", "mm", "--voxel-mm", "0.3", "--clearance-mm", "0.3",
            "--scan-origin", "cad-export",
        ];
        string[] aCompare = ["compare", "--design", "design.stl", "--scan", "scan.stl", "--units", "mm", "--voxel-mm", "0.3"];
        // --nominal-step-z-mm belongs to the --measured form: given with --scan it
        // is refused for that before its value is read (ADR-0030).
        string[] aCompareMeasured =
            ["compare", "--design", "design.stl", "--measured", "40x60x4x25", "--units", "mm", "--voxel-mm", "0.3"];
        string[] aBlock = ["run-calibration-block", "--instrument-accuracy-mm", "0.02", "--voxel-mm", "0.15"];
        string[] aGauge = ["run-lens-gauge", "--voxel-mm", "0.05"];
        string[] aMount = ["run-camera-mount", "--voxel-mm", "0.1", "--tolerance-mm", "0.2"];
        string[] aPlate =
        [
            "run-module-plate", "--part", "electronic/esp32-s3-wroom-1", "--voxel-mm", "0.2",
            "--plate-thickness-mm", "2", "--margin-mm", "1", "--post-height-mm", "4",
            "--post-diameter-mm", "6", "--screw-diameter-mm", "2.5", "--hole-clearance-mm", "0.25",
        ];
        string[] aVerify = ["verify-artifact", "--run", "1", "--volume-tol-pct", "1"];

        TheoryData<string[], string, char> oData = [];
        void Add(string[] aCommand, char chKind, params string[] aOptions)
        {
            foreach (string strOption in aOptions)
                oData.Add(aCommand, strOption, chKind);
        }

        Add(["run-enclosure", "--voxel-mm", "0.3"], 'f', "clearance-mm", "wall-mm");
        Add(aCradle, 'f', "scale", "clearance-mm", "wall-mm", "split");
        Add(aCradle, 'd', "scale-ref-span");
        Add(aCompare, 'f', "instrument-accuracy-mm", "scan-accuracy-mm");
        Add(aCompareMeasured, 'f', "nominal-step-z-mm");
        Add(aCompare, 'd', "scale-ref-span");
        Add(aBlock, 'f', "instrument-accuracy-mm", "x-mm", "y-mm", "z-mm", "step-z-mm", "tall-depth-y-mm");
        Add(aGauge, 'f',
            "bore-start-mm", "bore-step-mm", "bore-spacing-mm", "edge-margin-mm", "plate-thickness-mm", "tally-dot-mm");
        Add(aGauge, 'n', "bore-count");
        Add(aMount, 'f',
            "barrel-diameter-mm", "bore-diameter-mm", "barrel-free-length-mm", "lip-diameter-mm",
            "axis-to-usb-edge-mm", "board-length-mm", "floor-drop-mm", "bore-land-mm", "plate-thickness-mm",
            "lip-pocket-mm", "base-thickness-mm", "base-front-mm", "base-back-mm", "width-mm",
            "plate-headroom-mm", "lens-tip-from-pcb-mm", "lens-axis-from-low-x-edge-mm", "tolerance-mm");
        Add(["run-sensor-node-enclosure", "--voxel-mm", "0.1"], 'f', "tolerance-mm");
        Add(aPlate, 'f',
            "plate-thickness-mm", "margin-mm", "post-height-mm", "post-diameter-mm", "screw-diameter-mm",
            "hole-clearance-mm");
        Add(["compensate", "--comparison", "0000"], 'd', "max-axis-spread-pct");
        Add(["handoff"], 'n', "run");
        Add(aVerify, 'n', "run");
        Add(aVerify, 'd', "volume-tol-pct", "bbox-tol-mm");
        Add(["render-thumbnail"], 'n', "run");
        return oData;
    }

    [Theory]
    [MemberData(nameof(NumberOptionsByCommand))]
    public void Command_RefusesAValueThatIsNotANumber_WithExitCode2_AndWritesNothing(
        string[] aCommand, string strOption, char chKind)
    {
        // An option is given once (ADR-0030), so where aCommand already
        // carries the option under test, its value there is the one replaced.
        int nGiven = Array.IndexOf(aCommand, $"--{strOption}");
        string[] aNotText = ["2,5", "abc", "2.5mm", ""];
        string[] aNotFinite = chKind switch
        {
            'f' => ["NaN", "Infinity", "1e40"],
            'd' => ["NaN", "Infinity", "1e400"],
            _ => [],
        };
        string[] aNotWhole = chKind == 'n' ? ["2.5", "NaN"] : [];
        string[] aStores = ["--artifacts", Path.Combine(_strTempDir, "artifacts"), "--ledger", Path.Combine(_strTempDir, "ledger.db")];

        foreach (string strValue in (string[])[.. aNotText, .. aNotFinite, .. aNotWhole])
        {
            string[] aArgs = nGiven >= 0
                ? [.. aCommand[..(nGiven + 1)], strValue, .. aCommand[(nGiven + 2)..], .. aStores]
                : [.. aCommand, .. aStores, $"--{strOption}", strValue];
            (int nExit, string strOut, string strError) = CommandLineRunner.Run(aArgs);

            string strCase = $"{aCommand[0]} --{strOption} '{strValue}': exit {nExit}, stderr: {strError}";
            Assert.True(nExit == 2, strCase);
            string strExpected = chKind == 'n'
                ? $"--{strOption} '{strValue}' is not a whole number."
                : Array.IndexOf(aNotFinite, strValue) >= 0
                    ? $"--{strOption} {strValue} is not a finite number."
                    : $"--{strOption} '{strValue}' is not a number.";
            Assert.Contains(strExpected, strError);
            Assert.Equal("", strOut);
        }
        Assert.Empty(Directory.EnumerateFileSystemEntries(_strTempDir));
    }

    [Fact]
    public void CameraMount_RefusesASwitchThatIsNotTrueOrFalse_WithExitCode2()
    {
        (int nExit, _, string strError) = CommandLineRunner.Run(
            "run-camera-mount", "--voxel-mm", "0.1", "--tolerance-mm", "0.2", "--lens-on-low-z-face", "yes");

        Assert.True(nExit == 2, strError);
        Assert.Contains("--lens-on-low-z-face 'yes' is not true or false.", strError);
    }

    /// <summary>
    /// A required number that is not given keeps the command's own words; one
    /// that is given and wrong is named for what is wrong with it. Until
    /// 2026-12-20 both printed "is required".
    /// </summary>
    [Fact]
    public void ARequiredNumber_MissingAndWrong_AreToldApart()
    {
        string[] aPlate = ["run-module-plate", "--part", "electronic/esp32-s3-wroom-1", "--voxel-mm", "0.2"];

        (int nExit, _, string strError) = CommandLineRunner.Run(aPlate);
        Assert.Equal(2, nExit);
        foreach (string strFlag in new[]
        {
            "plate-thickness-mm", "margin-mm", "post-height-mm", "post-diameter-mm", "screw-diameter-mm",
            "hole-clearance-mm",
        })
        {
            Assert.Contains($"--{strFlag} is required and takes no default (ADR-0028).", strError);
        }

        (nExit, _, strError) = CommandLineRunner.Run(
        [
            .. aPlate, "--plate-thickness-mm", "2", "--margin-mm", "2,5", "--post-height-mm", "4",
            "--post-diameter-mm", "6", "--screw-diameter-mm", "2.5", "--hole-clearance-mm", "0.25",
        ]);
        Assert.Equal(2, nExit);
        Assert.Equal(
            "--margin-mm '2,5' is not a number. Write it with a decimal point and no unit, such as 2.5.",
            strError.TrimEnd());

        (nExit, _, strError) = CommandLineRunner.Run("run-sensor-node-enclosure", "--voxel-mm", "0.1");
        Assert.Equal(2, nExit);
        Assert.Contains("--tolerance-mm is required", strError);

        (nExit, _, strError) = CommandLineRunner.Run("handoff");
        Assert.Equal(2, nExit);
        Assert.Contains("--run <ledger run id> is required.", strError);
    }

    /// <summary>
    /// <c>--measured</c> keeps the comma as its separator between repeated
    /// readings, so a comma never reaches the parse; what did reach it, until
    /// 2026-12-20, was a reading that is not finite.
    /// </summary>
    [Theory]
    [InlineData("20x20xNaN")]
    [InlineData("20x20xInfinity")]
    [InlineData("20x20x1e40")]
    [InlineData("20x20,-Infinity,20x15")]
    public void Measured_RefusesAReadingThatIsNotFinite(string strMeasured)
    {
        ArgumentException oRefusal =
            Assert.Throws<ArgumentException>(() => CompareRun.AParseMeasured(strMeasured));
        Assert.Contains("--measured must be finite numbers", oRefusal.Message);
    }

    [Fact]
    public void Measured_StillTakesRepeatedReadingsSeparatedByCommas()
    {
        float[][] aValues = CompareRun.AParseMeasured("20.1,20.2x30x1.5e1");

        Assert.Equal([20.1f, 20.2f], aValues[0]);
        Assert.Equal([30f], aValues[1]);
        Assert.Equal([15f], aValues[2]);
    }
}
