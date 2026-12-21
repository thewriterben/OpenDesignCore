using System.Numerics;
using System.Text.Json;
using OpenDesignCore.Models;
using OpenDesignCore.Runs;
using PicoGK;
using Xunit;
using Xunit.Abstractions;

namespace OpenDesignCore.Tests;

/// <summary>
/// The stand has one fit, the notch its clip sits in, and one promise, that it
/// carries no webcam of its own. The tests are about the ways it could break
/// either while exporting cleanly.
/// </summary>
public sealed class WebcamStandTests(ITestOutputHelper oOutput) : IDisposable
{
    private readonly string _strTempDir =
        Directory.CreateTempSubdirectory("odc-webcam-stand-tests").FullName;

    public void Dispose() => Directory.Delete(_strTempDir, recursive: true);

    private string StrArtifacts => Path.Combine(_strTempDir, "artifacts");
    private string StrLedger => Path.Combine(_strTempDir, "ledger.db");

    private const string StrTestSource = "test values, not a webcam";

    /// <summary>
    /// STATED TEST VALUES. Round numbers chosen so the geometry is small and
    /// every figure is distinct. They describe no webcam and were measured on
    /// nothing; the model has no default set, so a test supplies its own.
    /// </summary>
    internal static WebcamStandParams OTestValues() => new()
    {
        ClipWidthMm = 30f,
        ClipMinGripMm = 2f,
        ClipMaxGripMm = 20f,
        ClipFrontLipDepthMm = 10f,
        GripClearanceMm = 0.5f,
        RailThicknessMm = 8f,
        RailHeightMm = 30f,
        CheekWidthMm = 4f,
        CheekHeightMm = 6f,
        BaseThicknessMm = 4f,
        BaseWidthMm = 50f,
        BaseFrontMm = 12f,
        BaseBackMm = 20f,
    };

    private WebcamStandRunResult ORun(
        WebcamStandParams? oParams = null, float? fVoxelMm = null, string strMeasuredFrom = StrTestSource)
    {
        WebcamStandParams oUse = oParams ?? OTestValues();
        return WebcamStandRun.Execute(
            oUse, strMeasuredFrom,
            fVoxelMm ?? WebcamStandModel.FResolutionFloorMm(oUse),
            StrArtifacts, StrLedger, "test-commit");
    }

    private JsonDocument OSidecar(WebcamStandRunResult oResult) => JsonDocument.Parse(
        File.ReadAllBytes(OpenDesignCore.Provenance.ArtifactStore.StrPathFor(
            StrArtifacts, oResult.ProvenanceSha256, ".provenance.json")));

    // ── no webcam of its own ─────────────────────────────────────────────────

    [Fact]
    public void TheParamsKeepNoDefaultSet()
    {
        // camera-mount has ODefault() because it was built for one board. This
        // model must not grow one: any static member handing back a filled-in
        // set is a webcam nobody measured.
        Assert.DoesNotContain(
            typeof(WebcamStandParams).GetMembers(
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic
                | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.DeclaredOnly),
            o => o is System.Reflection.MethodInfo { ReturnType: var t } && t == typeof(WebcamStandParams)
                || o is System.Reflection.PropertyInfo { PropertyType: var tp } && tp == typeof(WebcamStandParams)
                || o is System.Reflection.FieldInfo { FieldType: var tf } && tf == typeof(WebcamStandParams));

        // And every figure is `required`, so leaving one out does not compile.
        Assert.All(
            typeof(WebcamStandParams).GetProperties().Where(o => o.PropertyType == typeof(float)),
            o => Assert.True(
                o.IsDefined(typeof(System.Runtime.CompilerServices.RequiredMemberAttribute), false),
                $"{o.Name} is not required"));
    }

    [Fact]
    public void ARunRecordsEveryInputAndWhereTheClipFiguresCameFrom()
    {
        WebcamStandParams oParams = OTestValues();
        WebcamStandRunResult oResult = ORun(oParams);

        Assert.True(File.Exists(oResult.ArtifactPath));
        using JsonDocument oDoc = OSidecar(oResult);
        JsonElement oRoot = oDoc.RootElement;

        Assert.Equal(WebcamStandModel.StrModelId, oRoot.GetProperty("model").GetString());
        Assert.Equal("test-commit", oRoot.GetProperty("commit").GetString());
        Assert.False(string.IsNullOrWhiteSpace(oRoot.GetProperty("voxel_size_mm").GetString()));

        JsonElement oInputs = oRoot.GetProperty("inputs");
        Assert.Equal(StrTestSource, oInputs.GetProperty("measured_from").GetString());
        Assert.Equal("30.00", oInputs.GetProperty("clip_width_mm").GetString());
        Assert.Equal("2.00", oInputs.GetProperty("clip_min_grip_mm").GetString());
        Assert.Equal("20.00", oInputs.GetProperty("clip_max_grip_mm").GetString());
        Assert.Equal("10.00", oInputs.GetProperty("clip_front_lip_depth_mm").GetString());
        Assert.Equal("0.50", oInputs.GetProperty("grip_clearance_mm").GetString());
        Assert.Equal("8.00", oInputs.GetProperty("rail_thickness_mm").GetString());
        Assert.Equal("30.00", oInputs.GetProperty("rail_height_mm").GetString());
        Assert.Equal("4.00", oInputs.GetProperty("cheek_width_mm").GetString());
        Assert.Equal("6.00", oInputs.GetProperty("cheek_height_mm").GetString());
        Assert.Equal("4.00", oInputs.GetProperty("base_thickness_mm").GetString());
        Assert.Equal("50.00", oInputs.GetProperty("base_width_mm").GetString());
        Assert.Equal("12.00", oInputs.GetProperty("base_front_mm").GetString());
        Assert.Equal("20.00", oInputs.GetProperty("base_back_mm").GetString());

        // One input per figure of the record, plus measured_from: a figure added
        // to the model and forgotten here would leave the sidecar unable to
        // reproduce the part.
        Assert.Equal(
            typeof(WebcamStandParams).GetProperties().Count(o => o.PropertyType == typeof(float)) + 1,
            oInputs.EnumerateObject().Count());

        Assert.Equal("31.00", oRoot.GetProperty("derived").GetProperty("notch_width_mm").GetString());
    }

    [Fact]
    public void ABlankMeasuredFromIsRefused()
    {
        ArgumentException e = Assert.Throws<ArgumentException>(() => ORun(strMeasuredFrom: "  "));
        Assert.Contains("measured", e.Message);
    }

    [Fact]
    public void TheSameInputsGiveTheSameBytes()
    {
        WebcamStandRunResult oFirst = ORun();
        WebcamStandRunResult oSecond = ORun();
        Assert.Equal(oFirst.ArtifactSha256, oSecond.ArtifactSha256);
        Assert.Equal(oFirst.ProvenanceSha256, oSecond.ProvenanceSha256);
    }

    // ── the resolution floor ─────────────────────────────────────────────────

    [Fact]
    public void AVoxelCoarserThanTheFloorIsRefused()
    {
        WebcamStandParams oParams = OTestValues();
        float fFloor = WebcamStandModel.FResolutionFloorMm(oParams);

        ResolutionFloorException e = Assert.Throws<ResolutionFloorException>(
            () => ORun(oParams, fVoxelMm: fFloor * 1.5f));
        Assert.Contains("resolution floor", e.Message);
        Assert.False(
            Directory.Exists(StrArtifacts) && Directory.EnumerateFileSystemEntries(StrArtifacts).Any(),
            "a refused run left an artifact behind");
    }

    [Fact]
    public void AtTheFloorTheNotchStillClearsTheClip()
    {
        // The floor is the coarsest voxel the model accepts, so it is the run
        // where the one fit this part has is least well made. If the notch
        // comes out narrower than the clip there, the floor is too generous.
        WebcamStandParams oParams = OTestValues();
        float fFloor = WebcamStandModel.FResolutionFloorMm(oParams);

        double fNotch = FMeasuredNotchWidthMm(oParams, fFloor);
        oOutput.WriteLine(
            $"floor {fFloor} mm: notch measures {fNotch:F3} mm, nominal "
            + $"{WebcamStandModel.FNotchWidthMm(oParams):F3} mm, clip {oParams.ClipWidthMm} mm");

        Assert.True(
            fNotch > oParams.ClipWidthMm,
            $"at the floor ({fFloor} mm) the notch measures {fNotch:F3} mm, which does not "
            + $"clear a {oParams.ClipWidthMm} mm clip.");
    }

    // ── the clearance is an input of its own ─────────────────────────────────

    [Fact]
    public void TheClearanceWidensTheNotchByItselfOnEachSide()
    {
        // Measured against its absence, not read off the parameter: the same
        // stand with 1 mm more clearance must have a notch 2 mm wider in the
        // voxel field. A clearance that was accepted and ignored would export
        // just as cleanly.
        WebcamStandParams oTight = OTestValues();
        WebcamStandParams oLoose = oTight with { GripClearanceMm = oTight.GripClearanceMm + 1.0f };
        const float fVoxelMm = 0.25f;

        double fTight = FMeasuredNotchWidthMm(oTight, fVoxelMm);
        double fLoose = FMeasuredNotchWidthMm(oLoose, fVoxelMm);
        oOutput.WriteLine($"notch {fTight:F3} mm -> {fLoose:F3} mm for +1.0 mm clearance per side");

        Assert.InRange(fLoose - fTight, 2.0 - fVoxelMm, 2.0 + fVoxelMm);
        Assert.InRange(
            fTight,
            WebcamStandModel.FNotchWidthMm(oTight) - fVoxelMm,
            WebcamStandModel.FNotchWidthMm(oTight) + fVoxelMm);
    }

    /// <summary>
    /// Width of the notch as the voxel field has it. A probe box sits inside
    /// the rail's thickness, in the middle of the cheeks' height, and reaches
    /// half a cheek into each cheek. What it holds of the stand is the two
    /// cheek halves; the rest of its width is the notch.
    /// </summary>
    internal static double FMeasuredNotchWidthMm(WebcamStandParams p, float fVoxelSizeMm)
    {
        using OdcLibrary oLib = new(fVoxelSizeMm);
        return FNotchWidthOfMm(oLib, WebcamStandModel.VoxBuild(oLib, p, fVoxelSizeMm), p);
    }

    /// <summary>
    /// The same measurement on a stand that is already a voxel field, so that
    /// a run's exported STL can be measured as well as the model's own field.
    /// <paramref name="p"/> places the probe; the width comes from the field.
    /// </summary>
    internal static double FNotchWidthOfMm(OdcLibrary oLib, Voxels voxStand, WebcamStandParams p)
    {
        float fProbeX = WebcamStandModel.FNotchWidthMm(p) + p.CheekWidthMm;
        float fProbeY = p.RailThicknessMm / 2f;
        float fProbeZ = p.CheekHeightMm / 2f;
        Voxels voxProbe = new(Utils.mshCreateCube(
            oLib,
            new Vector3(fProbeX, fProbeY, fProbeZ),
            new Vector3(0, p.RailThicknessMm / 2f, p.RailHeightMm + p.CheekHeightMm / 2f)));

        voxProbe.CalculateProperties(out float fProbeVolume, out BBox3 _);
        voxStand.voxBoolIntersect(voxProbe).CalculateProperties(out float fHeld, out BBox3 _);

        // Divided by the probe's own measured section, so the probe's
        // discretisation in Y and Z cancels instead of being charged to the notch.
        double fSection = fProbeVolume / fProbeX;
        return fProbeX - (fHeld / fSection);
    }

    // ── what the model refuses ───────────────────────────────────────────────

    [Fact]
    public void ARailTheClipCannotHoldIsRefused()
    {
        WebcamStandParams o = OTestValues();

        ArgumentException eThin = Assert.Throws<ArgumentException>(
            () => ORun(o with { RailThicknessMm = o.ClipMinGripMm - 0.5f }));
        Assert.Contains("grip range", eThin.Message);

        ArgumentException eThick = Assert.Throws<ArgumentException>(
            () => ORun(o with { RailThicknessMm = o.ClipMaxGripMm + 0.5f }));
        Assert.Contains("grip range", eThick.Message);
    }

    [Fact]
    public void ARailSoLowTheFrontLipLandsOnTheBaseIsRefused()
    {
        WebcamStandParams o = OTestValues();
        ArgumentException e = Assert.Throws<ArgumentException>(
            () => ORun(o with { RailHeightMm = o.BaseThicknessMm + o.ClipFrontLipDepthMm }));
        Assert.Contains("front lip", e.Message);
    }

    [Fact]
    public void ABaseNarrowerThanTheMastIsRefused()
    {
        WebcamStandParams o = OTestValues();
        ArgumentException e = Assert.Throws<ArgumentException>(
            () => ORun(o with { BaseWidthMm = WebcamStandModel.FMastWidthMm(o) - 1f }));
        Assert.Contains("narrower than the mast", e.Message);
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(-0.2f)]
    [InlineData(float.NaN)]
    public void AClearanceThatIsNotAGapIsRefused(float fClearanceMm)
    {
        ArgumentException e = Assert.Throws<ArgumentException>(
            () => ORun(OTestValues() with { GripClearanceMm = fClearanceMm }));
        Assert.Contains("gripClearanceMm must be > 0", e.Message);
    }

    [Fact]
    public void ABaseExactlyAsWideAsTheMastBuilds()
    {
        // The side cuts are skipped when there is nothing to cut. That branch
        // has to produce a stand, not a zero-width subtraction.
        WebcamStandParams o = OTestValues();
        o = o with { BaseWidthMm = WebcamStandModel.FMastWidthMm(o), BaseFrontMm = 0f };
        Assert.True(File.Exists(ORun(o).ArtifactPath));
    }
}
