using System.Security.Cryptography;
using OpenDesignCore.Verification;
using Xunit;

namespace OpenDesignCore.Tests;

/// <summary>
/// A machines file with a measured fit block, in the shape OpenBuildCore's
/// machine record version 1 has it (its ADR-0011).
///
/// <para>SYNTHETIC. No value here was measured on anything: at the time of
/// writing no real machine record holds a fit entry, so there is no measured
/// one to copy. Every <c>how_measured</c> says so, so that a number lifted
/// from this file carries its own warning.</para>
///
/// <para>Written as JSON text and read through the real parser, as
/// <see cref="TestMachines"/> is: what is under test is agreement with another
/// repository's file format.</para>
/// </summary>
public static class TestFitMachines
{
    public const string StrBench = "fixture-bench";
    public const string StrUnmeasured = "fixture-unmeasured";
    public const string StrVersion0 = "fixture-version-0";

    public const string StrMeasuredOn = "2026-12-01";
    public const string StrValidUntil = "2027-06-01";

    /// <summary>A day inside every fixture measurement's validity.</summary>
    public static readonly DateOnly AsOf = new(2026, 12, 15);

    public const string StrHow =
        "SYNTHETIC test fixture, measured on nothing. Shaped like: printer-fit-gauge/0.1 run 0, "
        + "notch ladder, column of 2 dots, a 30.00 mm gauge block, by "
        + "examples/printer-fit-gauge/README.md";

    public static string StrMeasurement(
        string strValueMm, string strMeasuredOn = StrMeasuredOn,
        string strValidUntil = StrValidUntil, string strExtraKey = "")
        => $$"""
        {"value_mm":{{strValueMm}},"how_measured":"{{StrHow}}",
         "measured_on":"{{strMeasuredOn}}","valid_until":"{{strValidUntil}}"{{strExtraKey}}}
        """;

    public static string StrClearance(
        string strPress = "null", string strSnug = "null",
        string strSliding = "null", string strLoose = "null", string strExtraKey = "")
        => $$"""
        {"press":{{strPress}},"snug":{{strSnug}},"sliding":{{strSliding}},"loose":{{strLoose}}{{strExtraKey}}}
        """;

    public static string StrEntry(
        string strOrientation, string strClearance, string strMaterial = "pla",
        string strNozzle = "0.4", string strLayer = "0.2", string strExtraKey = "")
        => $$"""
        {"material":"{{strMaterial}}","nozzle_diameter_mm":{{strNozzle}},
         "layer_height_mm":{{strLayer}},"orientation":"{{strOrientation}}",
         "outer_offset":null,"inner_offset":null,"clearance":{{strClearance}}{{strExtraKey}}}
        """;

    /// <summary>The bench's entry for the plane the stand's notch is in as modelled.</summary>
    public static string StrXzEntry() => StrEntry("xz", StrClearance(
        strSnug: StrMeasurement("0.3"),
        strSliding: StrMeasurement("0.4"),
        strLoose: StrMeasurement("0.6")));

    /// <summary>The same key in the other plane, with a different snug, so the two cannot be confused.</summary>
    public static string StrXyEntry() => StrEntry("xy", StrClearance(
        strSnug: StrMeasurement("0.2")));

    /// <summary>One version 1 machine. <paramref name="strFit"/> is the JSON of its fit field.</summary>
    public static string StrMachineV1(string strId, string strFit)
        => $$"""
        {"schema_version":1,"machine_id":"{{strId}}","make":"Example","model":"Fixture FDM (synthetic)",
         "process":"fdm","driver":"manual","tier":0,
         "envelope_mm":{"x":180,"y":180,"z":180},"materials":["pla","petg"],
         "constraints":{"nozzle_diameter_mm":0.4,"min_feature_mm":null,"max_nozzle_temp_c":null,
           "max_bed_temp_c":null,"chamber_heated":null,"chamber_max_usable_c":null,
           "min_layer_height_mm":null,"max_layer_height_mm":null,"nozzle_type":null},
         "axis_calibration":null,"measured_throughput":null,"fit":{{strFit}},
         "source":{"citation":"SYNTHETIC. Not a real machine: a record invented for OpenDesignCore's tests. No value here was measured or read from a vendor.",
           "url":null,"retrieved":null,"note":null},
         "note":"Synthetic."}
        """;

    public static string StrMachineV0(string strId)
        => $$"""
        {"schema_version":0,"machine_id":"{{strId}}","make":"Example","model":"Fixture FDM, version 0 (synthetic)",
         "process":"fdm","driver":"manual","tier":0,
         "envelope_mm":{"x":180,"y":180,"z":180},"materials":["pla"],
         "constraints":{"nozzle_diameter_mm":0.4,"min_feature_mm":0.8},
         "source":{"citation":"SYNTHETIC. Not a real machine: a record invented for OpenDesignCore's tests.",
           "retrieved":"2026-12-15"} }
        """;

    public static string StrFile(params string[] aMachines)
        => "{\"schema_version\":0,\"owner\":\"fixture\","
           + "\"note\":\"SYNTHETIC. OpenDesignCore test fixture; nothing here was measured.\","
           + "\"machines\":[" + string.Join(",", aMachines) + "]}";

    /// <summary>
    /// A bench with a fit measured in two planes, a version 1 machine with no
    /// fit measured, and a version 0 machine.
    /// </summary>
    public static string StrStandardFile() => StrFile(
        StrMachineV1(StrBench, "[" + StrXzEntry() + "," + StrXyEntry() + "]"),
        StrMachineV1(StrUnmeasured, "null"),
        StrMachineV0(StrVersion0));

    public static MachineFitRequest ORequest(
        string strMachineId = StrBench, string strMaterial = "pla", double fNozzleMm = 0.4,
        double fLayerMm = 0.2, string strOrientation = "xz", string strGrade = "snug",
        DateOnly? oAsOf = null)
        => new()
        {
            MachineId = strMachineId,
            Material = strMaterial,
            NozzleDiameterMm = fNozzleMm,
            LayerHeightMm = fLayerMm,
            Orientation = strOrientation,
            Grade = strGrade,
            AsOf = oAsOf ?? AsOf,
        };
}

public sealed class MachineFitTests : IDisposable
{
    private readonly string m_strDir =
        Directory.CreateTempSubdirectory("odc-machinefit-tests").FullName;

    public void Dispose() => Directory.Delete(m_strDir, recursive: true);

    private string StrStandard() => TestMachines.StrWrite(m_strDir, TestFitMachines.StrStandardFile());

    private string StrBenchWith(string strFit) => TestMachines.StrWrite(
        m_strDir, TestFitMachines.StrFile(TestFitMachines.StrMachineV1(TestFitMachines.StrBench, strFit)));

    private static MachineFitException ERefused(string strPath, MachineFitRequest oRequest)
        => Assert.Throws<MachineFitException>(() => MachineFitClearance.ORead(strPath, oRequest));

    // ── a number, and where it came from ─────────────────────────────────────

    [Fact]
    public void TheNamedGradeOfTheNamedEntryIsRead()
    {
        string strPath = StrStandard();

        MachineFitClearance oFit = MachineFitClearance.ORead(strPath, TestFitMachines.ORequest());

        Assert.Equal(0.3, oFit.ValueMm);
        Assert.Equal("0.3", oFit.ValueMmAsWritten);
        Assert.Equal(TestFitMachines.StrHow, oFit.HowMeasured);
        Assert.Equal(TestFitMachines.StrMeasuredOn, oFit.MeasuredOn);
        Assert.Equal(TestFitMachines.StrValidUntil, oFit.ValidUntil);
        Assert.Equal("2026-12-15", oFit.AsOf);
        Assert.Equal(1, oFit.MachineSchemaVersion);
        // The file's identity is its bytes: a real machines file is in no repository.
        Assert.Equal(
            Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(strPath))),
            oFit.MachinesFileSha256);
    }

    [Theory]
    [InlineData("snug", 0.3)]
    [InlineData("sliding", 0.4)]
    [InlineData("loose", 0.6)]
    public void TheGradeChoosesTheNumber(string strGrade, double fExpectedMm)
    {
        MachineFitClearance oFit = MachineFitClearance.ORead(
            StrStandard(), TestFitMachines.ORequest(strGrade: strGrade));

        Assert.Equal(fExpectedMm, oFit.ValueMm);
    }

    [Fact]
    public void TheOrientationChoosesTheEntry()
    {
        // Same material, nozzle and layer height in both planes, with different
        // numbers. A reader that matched three parts of the key and not the
        // fourth would return the first entry for both.
        string strPath = StrStandard();

        double fXz = MachineFitClearance.ORead(
            strPath, TestFitMachines.ORequest(strOrientation: "xz")).ValueMm;
        double fXy = MachineFitClearance.ORead(
            strPath, TestFitMachines.ORequest(strOrientation: "xy")).ValueMm;

        Assert.Equal(0.3, fXz);
        Assert.Equal(0.2, fXy);
    }

    [Fact]
    public void ANumberIsMatchedAsOpenBuildCoreMatchesIt()
    {
        // fit_lookup compares with an absolute tolerance of 1e-9, so that
        // 0.1 + 0.1 finds 0.2. Past that, a number is another key.
        string strPath = StrStandard();

        Assert.Equal(0.3, MachineFitClearance.ORead(
            strPath, TestFitMachines.ORequest(fLayerMm: 0.1 + 0.1, fNozzleMm: 0.4 + 1e-10)).ValueMm);
        Assert.Contains("holds no fit entry", ERefused(
            strPath, TestFitMachines.ORequest(fLayerMm: 0.2 + 1e-6)).Message);
    }

    // ── no usable entry: refused, saying which way ───────────────────────────

    [Fact]
    public void AnOrientationTheRecordDoesNotHoldIsRefused()
    {
        // The bench was measured in xz and xy. A joint printed in yz gets
        // neither of them.
        MachineFitException e = ERefused(StrStandard(), TestFitMachines.ORequest(strOrientation: "yz"));

        Assert.Contains("holds no fit entry for pla, 0.4 mm nozzle, 0.2 mm layers, printed in yz", e.Message);
        Assert.Contains("printed in xz and xy", e.Message);
        Assert.Contains("not used for another", e.Message);
    }

    [Fact]
    public void AnEntryInOnePlaneIsNotUsedForAnother()
    {
        // The record holds xy only. Asking for xz must refuse, never answer
        // with the xy number.
        string strPath = StrBenchWith("[" + TestFitMachines.StrXyEntry() + "]");

        MachineFitException e = ERefused(strPath, TestFitMachines.ORequest(strOrientation: "xz"));

        Assert.Contains("printed in xz", e.Message);
        Assert.Contains("It holds that material, nozzle and layer height printed in xy", e.Message);
    }

    [Theory]
    [InlineData("petg", 0.4, 0.2)]
    [InlineData("pla", 0.6, 0.2)]
    [InlineData("pla", 0.4, 0.28)]
    public void AnotherMaterialNozzleOrLayerHeightIsRefused(string strMaterial, double fNozzleMm, double fLayerMm)
    {
        MachineFitException e = ERefused(StrStandard(), TestFitMachines.ORequest(
            strMaterial: strMaterial, fNozzleMm: fNozzleMm, fLayerMm: fLayerMm));

        Assert.Contains("holds no fit entry", e.Message);
        // What the record does hold, so the caller can see the nearest key.
        Assert.Contains("pla, 0.4 mm nozzle, 0.2 mm layers, printed in xz", e.Message);
    }

    [Fact]
    public void AGradeNobodyMeasuredIsRefused()
    {
        // press is null in the entry: not measured, which is not zero.
        MachineFitException e = ERefused(StrStandard(), TestFitMachines.ORequest(strGrade: "press"));

        Assert.Contains("no 'press' clearance measured", e.Message);
        Assert.Contains("Measured in that entry: snug, sliding, loose", e.Message);
    }

    [Fact]
    public void AMachineWithNoFitMeasuredIsRefused()
    {
        MachineFitException e = ERefused(
            StrStandard(), TestFitMachines.ORequest(strMachineId: TestFitMachines.StrUnmeasured));

        Assert.Contains("has no fit measured", e.Message);
    }

    [Fact]
    public void AVersion0RecordIsRefused()
    {
        MachineFitException e = ERefused(
            StrStandard(), TestFitMachines.ORequest(strMachineId: TestFitMachines.StrVersion0));

        Assert.Contains("version 0 record", e.Message);
    }

    [Fact]
    public void AnUnknownMachineIsRefusedNamingTheKnownOnes()
    {
        MachineFitException e = ERefused(StrStandard(), TestFitMachines.ORequest(strMachineId: "K2"));

        Assert.Contains("No machine 'K2'", e.Message);
        Assert.Contains(TestFitMachines.StrBench, e.Message);
    }

    [Fact]
    public void AMissingFileIsRefused()
    {
        MachineFitException e = ERefused(
            Path.Combine(m_strDir, "absent.json"), TestFitMachines.ORequest());

        Assert.Contains("No machine registry", e.Message);
    }

    [Fact]
    public void TwoEntriesWithOneKeyAreRefused()
    {
        // OpenBuildCore's validator refuses this file. A reader that met one
        // anyway would otherwise answer with whichever entry came first.
        string strPath = StrBenchWith(
            "[" + TestFitMachines.StrXzEntry() + "," + TestFitMachines.StrXzEntry() + "]");

        Assert.Contains("holds 2 fit entries", ERefused(strPath, TestFitMachines.ORequest()).Message);
    }

    // ── the day ──────────────────────────────────────────────────────────────

    [Fact]
    public void ValidUntilIsTheLastValidDay()
    {
        string strPath = StrStandard();

        Assert.Equal(0.3, MachineFitClearance.ORead(
            strPath, TestFitMachines.ORequest(oAsOf: new DateOnly(2027, 6, 1))).ValueMm);

        MachineFitException e = ERefused(
            strPath, TestFitMachines.ORequest(oAsOf: new DateOnly(2027, 6, 2)));
        Assert.Contains("expired", e.Message);
        Assert.Contains("valid until 2027-06-01", e.Message);
        Assert.Contains("made on 2027-06-02", e.Message);
    }

    [Fact]
    public void ARunStatedBeforeTheMeasurementWasMadeIsRefused()
    {
        // The fixture was measured on 2026-12-01. A run stated for the day
        // before has a wrong day or reads a record with a wrong measured_on;
        // either way the number is not built on. The day itself is accepted.
        string strPath = StrStandard();

        Assert.Equal(0.3, MachineFitClearance.ORead(
            strPath, TestFitMachines.ORequest(oAsOf: new DateOnly(2026, 12, 1))).ValueMm);

        MachineFitException e = ERefused(
            strPath, TestFitMachines.ORequest(oAsOf: new DateOnly(2026, 11, 30)));
        Assert.Contains("measured on 2026-12-01", e.Message);
        Assert.Contains("made on, 2026-11-30", e.Message);
        Assert.Contains("had not been made yet", e.Message);
    }

    [Fact]
    public void OnlyTheNamedGradesDatesAreJudged()
    {
        // snug has expired; loose, in the same entry, has not. Each number
        // carries its own dates, and an expired neighbour is not this one's fault.
        string strPath = StrBenchWith("[" + TestFitMachines.StrEntry("xz", TestFitMachines.StrClearance(
            strSnug: TestFitMachines.StrMeasurement("0.3", "2026-01-01", "2026-06-01"),
            strLoose: TestFitMachines.StrMeasurement("0.6"))) + "]");

        Assert.Contains("expired", ERefused(strPath, TestFitMachines.ORequest(strGrade: "snug")).Message);
        Assert.Equal(0.6, MachineFitClearance.ORead(
            strPath, TestFitMachines.ORequest(strGrade: "loose")).ValueMm);
    }

    // ── a record this reader was not written for ─────────────────────────────

    [Theory]
    [InlineData("entry", "feature_size_mm")]
    [InlineData("clearance", "interference")]
    [InlineData("measurement", "ladder")]
    public void AKeyTheSchemaDoesNotHaveIsRefusedByName(string strWhere, string strKey)
    {
        string strExtra = $",\"{strKey}\":1";
        string strMeasurement = TestFitMachines.StrMeasurement(
            "0.3", strExtraKey: strWhere == "measurement" ? strExtra : "");
        string strClearance = TestFitMachines.StrClearance(
            strSnug: strMeasurement, strExtraKey: strWhere == "clearance" ? strExtra : "");
        string strEntry = TestFitMachines.StrEntry(
            "xz", strClearance, strExtraKey: strWhere == "entry" ? strExtra : "");

        MachineFitException e = ERefused(StrBenchWith("[" + strEntry + "]"), TestFitMachines.ORequest());

        Assert.Contains($"a key '{strKey}'", e.Message);
        Assert.Contains("does not know", e.Message);
    }

    [Fact]
    public void AVersionThisReaderDoesNotKnowIsRefused()
    {
        string strPath = TestMachines.StrWrite(m_strDir, TestFitMachines.StrFile(
            TestFitMachines.StrMachineV1(TestFitMachines.StrBench, "[" + TestFitMachines.StrXzEntry() + "]")
                .Replace("\"schema_version\":1", "\"schema_version\":2")));

        Assert.Contains("version 2 record", ERefused(strPath, TestFitMachines.ORequest()).Message);
    }

    // ── a request that names no key ──────────────────────────────────────────

    [Theory]
    [InlineData("XZ", "snug", "is not an orientation")]
    [InlineData("flat", "snug", "is not an orientation")]
    [InlineData("xz", "tight", "is not a grade of fit")]
    [InlineData("xz", "Snug", "is not a grade of fit")]
    public void AnOrientationOrGradeTheRecordDoesNotUseIsRefused(
        string strOrientation, string strGrade, string strExpected)
    {
        MachineFitException e = ERefused(StrStandard(), TestFitMachines.ORequest(
            strOrientation: strOrientation, strGrade: strGrade));

        Assert.Contains(strExpected, e.Message);
    }

    [Theory]
    [InlineData(0.0, 0.2)]
    [InlineData(0.4, -0.2)]
    [InlineData(double.NaN, 0.2)]
    public void ANozzleOrLayerHeightThatIsNotAboveZeroIsRefused(double fNozzleMm, double fLayerMm)
    {
        MachineFitException e = ERefused(StrStandard(), TestFitMachines.ORequest(
            fNozzleMm: fNozzleMm, fLayerMm: fLayerMm));

        Assert.Contains("must be above zero", e.Message);
    }

    // ── what a run records ───────────────────────────────────────────────────

    [Fact]
    public void TheRecordedBlockNamesTheEntryAndTheMeasurement()
    {
        string strPath = StrStandard();

        Dictionary<string, object?> oBlock = MachineFitClearance.ORead(
            strPath, TestFitMachines.ORequest(strGrade: "loose")).ORecorded();

        Assert.Equal(TestFitMachines.StrBench, oBlock["machine_id"]);
        Assert.Equal(1, oBlock["machine_schema_version"]);
        Assert.Equal("pla", oBlock["material"]);
        Assert.Equal("0.4", oBlock["nozzle_diameter_mm"]);
        Assert.Equal("0.2", oBlock["layer_height_mm"]);
        Assert.Equal("xz", oBlock["orientation"]);
        Assert.Equal("loose", oBlock["grade"]);
        Assert.Equal("0.6", oBlock["value_mm"]);
        Assert.Equal(TestFitMachines.StrHow, oBlock["how_measured"]);
        Assert.Equal("2026-12-15", oBlock["as_of"]);
        // Canonical JSON takes no floats; the block must go through it as it is.
        Assert.NotEmpty(OpenDesignCore.Provenance.CanonicalJson.Serialize(oBlock));
    }
}
