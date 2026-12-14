using OpenDesignCore.Models;
using PicoGK;
using Xunit;
using Xunit.Abstractions;

namespace OpenDesignCore.Tests.Reference;

/// <summary>
/// Reference case: the webcam stand's voxel volume against its closed-form volume.
///
/// <para>
/// <c>webcam-stand/0.1</c> is three kinds of box: a base plate, a mast, and two
/// cheeks left by the notch in the mast's top. The model builds it by cutting a
/// bounding box; this computes it the other way, by adding the solids up, so
/// the two share no arithmetic. See <c>README.md</c> for the entry.
/// </para>
///
/// <para>
/// <b>The inputs are stated test values.</b> The model keeps no default set,
/// because the clip figures are measurements of one real webcam. A volume
/// check needs numbers, not a webcam, so these are round figures chosen for
/// the test and describe nothing that exists.
/// </para>
/// </summary>
public sealed class WebcamStandVolumeTest(ITestOutputHelper oOutput)
{
    /// <summary>Stated test values. Not a webcam; measured on nothing.</summary>
    private static WebcamStandParams OInputs() => new()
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

    /// <summary>
    /// Closed-form volume, by adding solids:
    /// <code>
    /// V = V_base + V_mast + 2 * V_cheek
    /// V_base  = base_width * (base_front + rail_thickness + base_back) * base_thickness
    /// V_mast  = (clip_width + 2*clearance + 2*cheek_width) * rail_thickness * (rail_height - base_thickness)
    /// V_cheek = cheek_width * rail_thickness * cheek_height
    /// </code>
    /// For the stated inputs: 8000 + 8112 + 2 * 192 = 16496 mm³.
    /// </summary>
    private static double FExactVolumeCubicMm(WebcamStandParams p)
    {
        double fMastX = p.ClipWidthMm + (2.0 * p.GripClearanceMm) + (2.0 * p.CheekWidthMm);
        double fBase = (double)p.BaseWidthMm
            * ((double)p.BaseFrontMm + p.RailThicknessMm + p.BaseBackMm) * p.BaseThicknessMm;
        double fMast = fMastX * p.RailThicknessMm * ((double)p.RailHeightMm - p.BaseThicknessMm);
        double fCheek = (double)p.CheekWidthMm * p.RailThicknessMm * p.CheekHeightMm;
        return fBase + fMast + (2 * fCheek);
    }

    /// <summary>
    /// Exact surface area, face by face, for the tolerance.
    ///
    /// <para>
    /// The mast covers a mast-sized patch of the base's top; the notch floor and
    /// the two cheek tops together are a mast-sized patch facing up again. The
    /// two cancel, which is why neither appears in the sum below.
    /// </para>
    /// For the stated inputs: 4000 + 720 + 2444 + 192 + 96 = 7452 mm².
    /// </summary>
    private static double FExactSurfaceAreaSqMm(WebcamStandParams p)
    {
        double fBaseX = p.BaseWidthMm;
        double fBaseY = (double)p.BaseFrontMm + p.RailThicknessMm + p.BaseBackMm;
        double fMastX = p.ClipWidthMm + (2.0 * p.GripClearanceMm) + (2.0 * p.CheekWidthMm);
        double fMastZ = (double)p.RailHeightMm - p.BaseThicknessMm;

        double fBaseTopAndBottom = 2 * fBaseX * fBaseY;
        double fBaseSides = 2 * (fBaseX + fBaseY) * p.BaseThicknessMm;
        double fMastSides = 2 * (fMastX + p.RailThicknessMm) * fMastZ;
        // Each cheek: an outer and an inner face across the rail's thickness...
        double fCheekSides = 4.0 * p.RailThicknessMm * p.CheekHeightMm;
        // ...and a front and a back face across its own width.
        double fCheekFronts = 4.0 * p.CheekWidthMm * p.CheekHeightMm;

        return fBaseTopAndBottom + fBaseSides + fMastSides + fCheekSides + fCheekFronts;
    }

    private static double FMeasuredVolumeCubicMm(WebcamStandParams p, float fVoxelSizeMm)
    {
        using OdcLibrary oLib = new(fVoxelSizeMm);
        Voxels voxStand = WebcamStandModel.VoxBuild(oLib, p, fVoxelSizeMm);
        voxStand.CalculateProperties(out float fVolume, out BBox3 _);
        return fVolume;
    }

    [Fact]
    public void TheClosedFormIsWhatItsDocCommentSays()
    {
        // The worked figures in the comments above are the reference a reader
        // checks by hand. If the code and the comment part ways, the comment
        // is the one a reviewer believed.
        Assert.Equal(16496.0, FExactVolumeCubicMm(OInputs()), 6);
        Assert.Equal(7452.0, FExactSurfaceAreaSqMm(OInputs()), 6);
    }

    [Fact]
    public void VoxelVolumeMatchesAnalyticVolumeWithinOneVoxelOfSurface()
    {
        WebcamStandParams oParams = OInputs();
        const float fVoxelSizeMm = 0.25f;

        double fExact = FExactVolumeCubicMm(oParams);
        double fArea = FExactSurfaceAreaSqMm(oParams);

        // Same argument as EnclosureVolumeTest: a signed-distance field places
        // the interface within a band around the true surface, so the worst the
        // representation permits is being wrong by about one voxel of material
        // everywhere on that surface. Scales with two declared inputs, so it is
        // not an epsilon. A ceiling, not a claim about PicoGK's accuracy.
        double fBound = fArea * fVoxelSizeMm;

        double fMeasured = FMeasuredVolumeCubicMm(oParams, fVoxelSizeMm);
        double fError = Math.Abs(fMeasured - fExact);

        oOutput.WriteLine(
            $"analytic {fExact:F3} mm³, voxel {fMeasured:F3} mm³, "
            + $"error {fError:F3} mm³ ({fError / fExact * 100:F3} %), "
            + $"bound {fBound:F3} mm³ (area {fArea:F1} mm² × voxel {fVoxelSizeMm} mm), "
            + $"{fError / fBound * 100:F2} % of bound");

        Assert.True(
            fError <= fBound,
            $"Voxel volume {fMeasured:F3} mm³ differs from the analytic {fExact:F3} mm³ by "
            + $"{fError:F3} mm³, beyond the {fBound:F3} mm³ a one-voxel band over "
            + $"{fArea:F1} mm² of surface permits. That is not discretization — it is a "
            + "geometry or measurement defect.");
    }

    /// <summary>
    /// The same comparison at two voxel sizes. Both must sit inside their
    /// bound; the ratio of the two errors is reported and not asserted, for the
    /// reason <see cref="CameraMountVolumeTest"/> records: a direction rule
    /// assumes the error is surface discretisation, and where the error is
    /// already far below the one-voxel band that assumption does not hold.
    /// </summary>
    [Fact]
    public void BothResolutionsSitInsideTheOneVoxelBand()
    {
        WebcamStandParams oParams = OInputs();
        const float fCoarseMm = 0.5f;
        const float fFineMm = 0.25f;

        double fExact = FExactVolumeCubicMm(oParams);
        double fArea = FExactSurfaceAreaSqMm(oParams);

        double fCoarse = FMeasuredVolumeCubicMm(oParams, fCoarseMm);
        double fFine = FMeasuredVolumeCubicMm(oParams, fFineMm);

        double fErrCoarse = Math.Abs(fCoarse - fExact);
        double fErrFine = Math.Abs(fFine - fExact);

        oOutput.WriteLine(
            $"analytic {fExact:F3} mm³\n"
            + $"  voxel {fCoarseMm} mm -> {fCoarse:F3} mm³, error {fErrCoarse:F3} mm³ "
            + $"({fErrCoarse / fExact * 100:F3} %)\n"
            + $"  voxel {fFineMm} mm -> {fFine:F3} mm³, error {fErrFine:F3} mm³ "
            + $"({fErrFine / fExact * 100:F3} %)\n"
            + $"  error ratio coarse/fine {fErrCoarse / Math.Max(fErrFine, 1e-9):F3} "
            + "(linear convergence in voxel size would give ~2)");

        Assert.True(
            fErrCoarse <= fArea * fCoarseMm && fErrFine <= fArea * fFineMm,
            $"one of the two resolutions left the one-voxel band: {fErrCoarse:F3} vs "
            + $"{fArea * fCoarseMm:F3} at {fCoarseMm} mm, {fErrFine:F3} vs "
            + $"{fArea * fFineMm:F3} at {fFineMm} mm.");
    }
}
