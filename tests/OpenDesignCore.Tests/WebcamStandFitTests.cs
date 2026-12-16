using System.Text.Json;
using OpenDesignCore.Models;
using OpenDesignCore.Runs;
using OpenDesignCore.Verification;
using PicoGK;
using Xunit;
using Xunit.Abstractions;

namespace OpenDesignCore.Tests;

/// <summary>
/// The stand's clearance read from a machine record's fit block (ADR-0027).
///
/// <para>Each test compares a linked run with the same run without the link.
/// A link that read the record and built with some other number, or that
/// recorded a measurement the geometry did not use, would export cleanly; so
/// the comparison is made on the exported STL and on the sidecar.</para>
///
/// <para>The record is a fixture (<see cref="TestFitMachines"/>). No real
/// machine record holds a measured fit entry yet, so nothing here says a stand
/// built this way fits a webcam.</para>
/// </summary>
public sealed class WebcamStandFitTests(ITestOutputHelper oOutput) : IDisposable
{
    private readonly string _strTempDir =
        Directory.CreateTempSubdirectory("odc-webcam-stand-fit-tests").FullName;

    public void Dispose() => Directory.Delete(_strTempDir, recursive: true);

    private string StrArtifacts => Path.Combine(_strTempDir, "artifacts");
    private string StrLedger => Path.Combine(_strTempDir, "ledger.db");

    private const string StrTestSource = "test values, not a webcam";

    /// <summary>Voxel size every run here uses: fine enough for each clearance in the tests.</summary>
    private const float FVoxelMm = 0.25f;

    private MachineFitClearance OFit(string strGrade = "loose", string? strFile = null)
        => MachineFitClearance.ORead(
            TestMachines.StrWrite(
                Path.Combine(_strTempDir, "record"), strFile ?? TestFitMachines.StrStandardFile()),
            TestFitMachines.ORequest(strGrade: strGrade));

    /// <summary>A bench whose xz entry holds the one clearance given, as its loose grade.</summary>
    private static string StrFileWithLoose(string strValueMm) => TestFitMachines.StrFile(
        TestFitMachines.StrMachineV1(TestFitMachines.StrBench, "[" + TestFitMachines.StrEntry(
            "xz", TestFitMachines.StrClearance(strLoose: TestFitMachines.StrMeasurement(strValueMm))) + "]"));

    private WebcamStandRunResult OTyped(float fClearanceMm)
        => WebcamStandRun.Execute(
            WebcamStandTests.OTestValues() with { GripClearanceMm = fClearanceMm },
            StrTestSource, FVoxelMm, StrArtifacts, StrLedger, "test-commit");

    private WebcamStandRunResult OLinked(MachineFitClearance oFit)
        => WebcamStandRun.Execute(
            WebcamStandTests.OTestValues() with { GripClearanceMm = WebcamStandRun.FGripClearanceMm(oFit) },
            StrTestSource, FVoxelMm, StrArtifacts, StrLedger, "test-commit", oFit);

    private JsonDocument OSidecar(WebcamStandRunResult oResult) => JsonDocument.Parse(
        File.ReadAllBytes(OpenDesignCore.Provenance.ArtifactStore.StrPathFor(
            StrArtifacts, oResult.ProvenanceSha256, ".provenance.json")));

    /// <summary>Width of the notch in a run's exported STL, read back from disk.</summary>
    private static double FNotchInArtifactMm(WebcamStandRunResult oResult, float fClearanceMm)
    {
        using OdcLibrary oLib = new(FVoxelMm);
        Voxels voxStand = new(Mesh.mshFromStlFile(oResult.ArtifactPath, Mesh.EStlUnit.MM, 1.0f, null, oLib));
        return WebcamStandTests.FNotchWidthOfMm(
            oLib, voxStand, WebcamStandTests.OTestValues() with { GripClearanceMm = fClearanceMm });
    }

    // ── the link, against its absence ────────────────────────────────────────

    [Fact]
    public void TheRecordsNumberIsTheNotchThatIsExported()
    {
        // The record says 1.5 mm per side; the typed run says 0.5. If the link
        // reads the record and the geometry takes it, the exported notch is
        // 2 mm wider. Measured on the two STL files, not read off a parameter.
        MachineFitClearance oFit = OFit(strFile: StrFileWithLoose("1.5"));

        WebcamStandRunResult oTyped = OTyped(0.5f);
        WebcamStandRunResult oLinked = OLinked(oFit);

        double fTyped = FNotchInArtifactMm(oTyped, 0.5f);
        double fLinked = FNotchInArtifactMm(oLinked, 1.5f);
        oOutput.WriteLine(
            $"notch in the STL: typed 0.5 mm -> {fTyped:F3} mm, record 1.5 mm -> {fLinked:F3} mm");

        Assert.InRange(fLinked - fTyped, 2.0 - FVoxelMm, 2.0 + FVoxelMm);
        Assert.InRange(fLinked, 33.0 - FVoxelMm, 33.0 + FVoxelMm);

        using JsonDocument oSidecar = OSidecar(oLinked);
        Assert.Equal("33.00", oSidecar.RootElement.GetProperty("derived").GetProperty("notch_width_mm").GetString());
        Assert.Equal("1.50", oSidecar.RootElement.GetProperty("inputs").GetProperty("grip_clearance_mm").GetString());
    }

    [Fact]
    public void TheSameNumberTypedGivesTheSameStlAndAnotherSidecar()
    {
        // The link changes where the number comes from and nothing else: the
        // part is the part a typed 0.6 gives, byte for byte. What differs is
        // the account of it.
        MachineFitClearance oFit = OFit("loose");
        Assert.Equal(0.6, oFit.ValueMm);

        WebcamStandRunResult oTyped = OTyped(0.6f);
        WebcamStandRunResult oLinked = OLinked(oFit);

        Assert.Equal(oTyped.ArtifactSha256, oLinked.ArtifactSha256);
        Assert.NotEqual(oTyped.ProvenanceSha256, oLinked.ProvenanceSha256);
    }

    [Fact]
    public void ALinkedRunRecordsTheMeasurementItBuiltWith()
    {
        MachineFitClearance oFit = OFit("loose");

        using JsonDocument oSidecar = OSidecar(OLinked(oFit));
        JsonElement oBlock = oSidecar.RootElement.GetProperty("inputs").GetProperty("grip_clearance_fit");

        Assert.Equal(TestFitMachines.StrBench, oBlock.GetProperty("machine_id").GetString());
        Assert.Equal(1, oBlock.GetProperty("machine_schema_version").GetInt32());
        Assert.Equal(oFit.MachinesFileSha256, oBlock.GetProperty("machines_file_sha256").GetString());
        Assert.Equal("pla", oBlock.GetProperty("material").GetString());
        Assert.Equal("0.4", oBlock.GetProperty("nozzle_diameter_mm").GetString());
        Assert.Equal("0.2", oBlock.GetProperty("layer_height_mm").GetString());
        Assert.Equal("xz", oBlock.GetProperty("orientation").GetString());
        Assert.Equal("loose", oBlock.GetProperty("grade").GetString());
        Assert.Equal("0.6", oBlock.GetProperty("value_mm").GetString());
        Assert.Equal(TestFitMachines.StrHow, oBlock.GetProperty("how_measured").GetString());
        Assert.Equal(TestFitMachines.StrMeasuredOn, oBlock.GetProperty("measured_on").GetString());
        Assert.Equal(TestFitMachines.StrValidUntil, oBlock.GetProperty("valid_until").GetString());
        Assert.Equal("2026-12-15", oBlock.GetProperty("as_of").GetString());

        // The caveat no longer says the run does not know where the gap came
        // from, and says what the link cannot check.
        string strCaveats = oSidecar.RootElement.GetProperty("caveats").GetRawText();
        Assert.DoesNotContain("does not know where its value came from", strCaveats);
        Assert.Contains("READ from the machine record", strCaveats);
        Assert.Contains("which ladder", strCaveats);
    }

    [Fact]
    public void ATypedRunRecordsNoMeasurement()
    {
        // A typed run's sidecar is the one it wrote before the link existed:
        // no block, and the caveat that it does not know the gap's source.
        using JsonDocument oSidecar = OSidecar(OTyped(0.6f));

        Assert.False(oSidecar.RootElement.GetProperty("inputs").TryGetProperty("grip_clearance_fit", out _));
        Assert.Contains(
            "does not know where its value came from",
            oSidecar.RootElement.GetProperty("caveats").GetRawText());
    }

    [Fact]
    public void TwoLinkedRunsOfOneRecordAreTheSameRun()
    {
        // The day is an argument and the file is named by its hash, so nothing
        // in a linked sidecar depends on when or where the run was made.
        WebcamStandRunResult oFirst = OLinked(OFit("loose"));
        WebcamStandRunResult oSecond = OLinked(OFit("loose"));

        Assert.Equal(oFirst.ArtifactSha256, oSecond.ArtifactSha256);
        Assert.Equal(oFirst.ProvenanceSha256, oSecond.ProvenanceSha256);
    }

    // ── a source the geometry did not use ────────────────────────────────────

    [Fact]
    public void AMeasurementNamedForAnotherNumberIsRefused()
    {
        // Built with 0.5 and recorded as the record's 0.6 would be a sidecar
        // that names a measurement the part was not made from.
        MachineFitClearance oFit = OFit("loose");

        ArgumentException e = Assert.Throws<ArgumentException>(() => WebcamStandRun.Execute(
            WebcamStandTests.OTestValues() with { GripClearanceMm = 0.5f },
            StrTestSource, FVoxelMm, StrArtifacts, StrLedger, "test-commit", oFit));

        Assert.Contains("one source", e.Message);
        Assert.False(File.Exists(StrLedger));
    }

    [Theory]
    [InlineData("-0.05")]
    [InlineData("0")]
    public void ARecordedInterferenceOrNoGapIsRefused(string strValueMm)
    {
        // A press fit is a true record and a negative number. The notch takes
        // a clip that is lifted in and out; the run says so and builds nothing.
        MachineFitClearance oFit = OFit(strFile: StrFileWithLoose(strValueMm));

        ArgumentException e = Assert.Throws<ArgumentException>(() => OLinked(oFit));

        Assert.Contains("must be above zero", e.Message);
        Assert.Contains(strValueMm, e.Message);
        Assert.False(File.Exists(StrLedger));
    }
}
