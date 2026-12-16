using OpenDesignCore.Models;
using PicoGK;
using Xunit;
using Xunit.Abstractions;

namespace OpenDesignCore.Tests.Reference;

/// <summary>
/// Reference case: the printer fit gauge's voxel volume against its closed-form volume.
///
/// <para>
/// <c>printer-fit-gauge/0.1</c> is a plate with round holes, rectangular
/// notches and round tally dots cut through it, round pegs standing on it when
/// it lies flat, and a foot under it when it stands. Every one of those has an
/// exact volume. The layout is worked out again here in doubles from the
/// parameters alone, so this shares no arithmetic with the model: a column
/// laid out wrongly there moves the plate's size there and not here. See
/// <c>README.md</c> for the entry.
/// </para>
///
/// <para>
/// <b>The inputs are stated test values.</b> The model keeps no default set,
/// because its probe sizes are measurements of real parts. A volume check
/// needs numbers, not parts, so these are round figures chosen for the test
/// and describe nothing that exists.
/// </para>
/// </summary>
public sealed class PrinterFitGaugeVolumeTest(ITestOutputHelper oOutput)
{
    private const int NRungs = 4;

    /// <summary>Stated test values. Not real parts; measured on nothing.</summary>
    private static PrinterFitGaugeParams OInputs(string strOrientation)
    {
        bool bFlat = strOrientation == PrinterFitGaugeModel.StrOrientationXy;
        return new()
        {
            Orientation = strOrientation,
            ProbePinDiameterMm = 6f,
            ProbePlateThicknessMm = 3f,
            ProbeHoleDiameterMm = bFlat ? 8f : null,
            PegHeightMm = bFlat ? 4f : null,
            ClearanceStartMm = -0.1f,
            ClearanceStepMm = 0.1f,
            RungCount = NRungs,
            PlateThicknessMm = 3f,
            WallMm = 3f,
            NotchDepthMm = 6f,
            TallyDotMm = 2f,
            ReferenceWidthMm = 10f,
            FootDepthMm = bFlat ? null : 12f,
            FootHeightMm = bFlat ? null : 2f,
        };
    }

    /// <summary>The figures both closed forms are built from, in doubles.</summary>
    private sealed record Layout(
        double[] HoleMm, double[] NotchMm, double[] PegMm, double PlateUMm, double PlateVMm, int Dots);

    /// <summary>
    /// The layout, from the parameters alone.
    /// <code>
    /// c_n = start + n * step                       -0.1, 0, 0.1, 0.2
    /// hole_n  = pin + 2 c_n                        5.8, 6.0, 6.2, 6.4
    /// notch_n = probe plate + 2 c_n                2.8, 3.0, 3.2, 3.4
    /// peg_n   = probe hole - 2 c_n                 8.2, 8.0, 7.8, 7.6   (flat only)
    /// tally: three dots to a row at a pitch of two dots, so 5 dots wide (10)
    ///        and, for four columns, two rows: 3 dots high (6)
    /// column = max(tally width, largest hole, notch, peg) = 10; pitch = column + wall = 13
    /// U = wall + 4 * pitch + reference + wall = 68
    /// V = base + tally height + [wall + largest peg] + wall + largest hole + wall + notch depth
    ///     flat:    3 + 6 + (3 + 8.2) + 3 + 6.4 + 3 + 6 = 38.6
    ///     upright: (2 + 3) + 6 + 3 + 6.4 + 3 + 6       = 29.4      (base = foot height + wall)
    /// dots = 1 + 2 + 3 + 4 = 10
    /// </code>
    /// </summary>
    private static Layout OLayout(PrinterFitGaugeParams p)
    {
        double[] afClearance = [.. Enumerable.Range(0, p.RungCount)
            .Select(n => (double)p.ClearanceStartMm + n * (double)p.ClearanceStepMm)];
        double[] afHole = [.. afClearance.Select(fC => p.ProbePinDiameterMm + 2 * fC)];
        double[] afNotch = [.. afClearance.Select(fC => p.ProbePlateThicknessMm + 2 * fC)];
        double[] afPeg = p.ProbeHoleDiameterMm is float fProbeHole
            ? [.. afClearance.Select(fC => fProbeHole - 2 * fC)]
            : [];

        double fDot = p.TallyDotMm;
        int nRows = (p.RungCount + 2) / 3;
        double fTallyWidth = 5 * fDot;
        double fTallyHeight = (2 * nRows - 1) * fDot;

        double fColumn = new[] { fTallyWidth, afHole.Max(), afNotch.Max() }.Concat(afPeg).Max();
        double fPlateU = p.WallMm + p.RungCount * (fColumn + p.WallMm) + p.ReferenceWidthMm + p.WallMm;

        double fBase = (p.FootHeightMm ?? 0f) + (double)p.WallMm;
        double fLadders = fBase + fTallyHeight
            + (afPeg.Length > 0 ? p.WallMm + afPeg.Max() : 0)
            + p.WallMm + afHole.Max() + p.WallMm + p.NotchDepthMm;
        double fWindow = fBase + p.ReferenceWidthMm + p.WallMm;

        int nDots = p.RungCount * (p.RungCount + 1) / 2;
        return new Layout(afHole, afNotch, afPeg, fPlateU, Math.Max(fLadders, fWindow), nDots);
    }

    /// <summary>
    /// Closed-form volume, by adding and taking away solids:
    /// <code>
    /// V = U * V * T                                  the plate
    ///   - sum(pi/4 * hole_n^2) * T                   the holes
    ///   - sum(notch_n) * notch_depth * T             the notches
    ///   - dots * pi/4 * dot^2 * T                    the tally dots
    ///   + sum(pi/4 * peg_n^2) * peg_height           the pegs (flat only)
    ///   + U * foot_height * (foot_depth - T)         the foot beyond the plate (upright only)
    /// </code>
    /// The reference tongue adds <c>reference^2 * T</c> above the plate and the
    /// reference window takes the same away inside it, so neither appears.
    /// <para>
    /// Flat: 7874.4 - 351.167 - 223.2 - 94.248 + 784.896 = 7990.681 mm³.
    /// Upright: 5997.6 - 351.167 - 223.2 - 94.248 + 1224 = 6552.985 mm³.
    /// </para>
    /// </summary>
    private static double FExactVolumeCubicMm(PrinterFitGaugeParams p)
    {
        Layout o = OLayout(p);
        double fT = p.PlateThicknessMm;
        double fDot = p.TallyDotMm;

        double fVolume = o.PlateUMm * o.PlateVMm * fT;
        fVolume -= o.HoleMm.Sum(f => Math.PI / 4 * f * f) * fT;
        fVolume -= o.NotchMm.Sum() * p.NotchDepthMm * fT;
        fVolume -= o.Dots * Math.PI / 4 * fDot * fDot * fT;
        if (p.PegHeightMm is float fPegHeight)
        {
            fVolume += o.PegMm.Sum(f => Math.PI / 4 * f * f) * fPegHeight;
        }

        if (p.FootDepthMm is float fFootDepth && p.FootHeightMm is float fFootHeight)
        {
            fVolume += o.PlateUMm * fFootHeight * (fFootDepth - fT);
        }

        return fVolume;
    }

    /// <summary>
    /// Exact surface area, face by face, for the tolerance.
    /// <code>
    /// the two faces:   2 U V - 2 sum(pi/4 hole_n^2) - 2 sum(notch_n) depth - 2 dots pi/4 dot^2
    /// the rim:         2 (U + V) T - sum(notch_n) T + 2 reference T
    /// walls inside:    sum(pi hole_n) T + dots pi dot T + sum(2 depth + notch_n) T + 4 reference T
    /// pegs (flat):     sum(pi peg_n) peg_height
    /// foot (upright):  2 U (foot_depth - T) + 2 foot_height (foot_depth - T)
    /// </code>
    /// Three cancellations: the window's two openings against the tongue's two
    /// faces; a peg's footprint against its top; and the strip of plate face
    /// the foot hides against the foot's own two long faces. On the rim, each
    /// notch takes its mouth out of the top edge, and the tongue trades the
    /// stretch of edge it stands on for its own top, leaving its two sides.
    /// <para>
    /// Flat: 4803.857 + 662.4 + 719.661 + 397.097 = 6583.014 mm².
    /// Upright: 3552.657 + 607.2 + 719.661 + 1260 = 6139.517 mm².
    /// </para>
    /// </summary>
    private static double FExactSurfaceAreaSqMm(PrinterFitGaugeParams p)
    {
        Layout o = OLayout(p);
        double fT = p.PlateThicknessMm;
        double fDot = p.TallyDotMm;
        double fRef = p.ReferenceWidthMm;
        double fDepth = p.NotchDepthMm;

        double fFaces = 2 * o.PlateUMm * o.PlateVMm
            - 2 * o.HoleMm.Sum(f => Math.PI / 4 * f * f)
            - 2 * o.NotchMm.Sum() * fDepth
            - 2 * o.Dots * Math.PI / 4 * fDot * fDot;
        double fRim = 2 * (o.PlateUMm + o.PlateVMm) * fT - o.NotchMm.Sum() * fT + 2 * fRef * fT;
        double fWalls = o.HoleMm.Sum(f => Math.PI * f) * fT
            + o.Dots * Math.PI * fDot * fT
            + o.NotchMm.Sum(f => 2 * fDepth + f) * fT
            + 4 * fRef * fT;

        double fArea = fFaces + fRim + fWalls;
        if (p.PegHeightMm is float fPegHeight)
        {
            fArea += o.PegMm.Sum(f => Math.PI * f) * fPegHeight;
        }

        if (p.FootDepthMm is float fFootDepth && p.FootHeightMm is float fFootHeight)
        {
            fArea += 2 * (o.PlateUMm + fFootHeight) * (fFootDepth - fT);
        }

        return fArea;
    }

    private static double FMeasuredVolumeCubicMm(PrinterFitGaugeParams p, float fVoxelSizeMm)
    {
        using OdcLibrary oLib = new(fVoxelSizeMm);
        Voxels voxGauge = PrinterFitGaugeModel.VoxBuild(oLib, p, fVoxelSizeMm);
        voxGauge.CalculateProperties(out float fVolume, out BBox3 _);
        return fVolume;
    }

    [Fact]
    public void TheClosedFormsAreWhatTheirDocCommentsSay()
    {
        // The worked figures in the comments above are the reference a reader
        // checks by hand. If the code and the comment part ways, the comment
        // is the one a reviewer believed.
        PrinterFitGaugeParams oFlat = OInputs(PrinterFitGaugeModel.StrOrientationXy);
        Assert.Equal(68.0, OLayout(oFlat).PlateUMm, 6);
        Assert.Equal(38.6, OLayout(oFlat).PlateVMm, 6);
        Assert.Equal(7990.681, FExactVolumeCubicMm(oFlat), 3);
        Assert.Equal(6583.014, FExactSurfaceAreaSqMm(oFlat), 3);

        PrinterFitGaugeParams oUpright = OInputs(PrinterFitGaugeModel.StrOrientationXz);
        Assert.Equal(68.0, OLayout(oUpright).PlateUMm, 6);
        Assert.Equal(29.4, OLayout(oUpright).PlateVMm, 6);
        Assert.Equal(6552.985, FExactVolumeCubicMm(oUpright), 3);
        Assert.Equal(6139.517, FExactSurfaceAreaSqMm(oUpright), 3);
    }

    /// <summary>
    /// The comparison at two voxel sizes, flat and upright. Both must sit
    /// inside the one-voxel band, the same ceiling
    /// <see cref="EnclosureVolumeTest"/> argues for: a signed-distance field
    /// places the interface within a band around the true surface, so the
    /// worst the representation permits is about one voxel of material
    /// everywhere on that surface. The ratio of the two errors is reported
    /// and not asserted, for the reason <see cref="CameraMountVolumeTest"/>
    /// records.
    ///
    /// <para>
    /// The coarse size is the model's floor for these inputs, so this is also
    /// the gauge at the coarsest voxel it will build at. A <c>yz</c> gauge is
    /// the <c>xz</c> solid turned a quarter turn, and is left to the unit
    /// tests' envelope check.
    /// </para>
    /// </summary>
    [Theory]
    [InlineData(PrinterFitGaugeModel.StrOrientationXy)]
    [InlineData(PrinterFitGaugeModel.StrOrientationXz)]
    public void BothResolutionsSitInsideTheOneVoxelBand(string strOrientation)
    {
        PrinterFitGaugeParams oParams = OInputs(strOrientation);
        const float fCoarseMm = 0.2f;
        const float fFineMm = 0.1f;

        double fExact = FExactVolumeCubicMm(oParams);
        double fArea = FExactSurfaceAreaSqMm(oParams);

        double fCoarse = FMeasuredVolumeCubicMm(oParams, fCoarseMm);
        double fFine = FMeasuredVolumeCubicMm(oParams, fFineMm);

        double fErrCoarse = Math.Abs(fCoarse - fExact);
        double fErrFine = Math.Abs(fFine - fExact);

        oOutput.WriteLine(
            $"{strOrientation}: analytic {fExact:F3} mm³ over {fArea:F1} mm²\n"
            + $"  voxel {fCoarseMm} mm -> {fCoarse:F3} mm³, error {fErrCoarse:F3} mm³ "
            + $"({fErrCoarse / fExact * 100:F3} %), bound {fArea * fCoarseMm:F3} mm³\n"
            + $"  voxel {fFineMm} mm -> {fFine:F3} mm³, error {fErrFine:F3} mm³ "
            + $"({fErrFine / fExact * 100:F3} %), bound {fArea * fFineMm:F3} mm³\n"
            + $"  error ratio coarse/fine {fErrCoarse / Math.Max(fErrFine, 1e-9):F3} "
            + "(linear convergence in voxel size would give ~2)");

        Assert.True(
            fErrCoarse <= fArea * fCoarseMm && fErrFine <= fArea * fFineMm,
            $"one of the two resolutions left the one-voxel band: {fErrCoarse:F3} vs "
            + $"{fArea * fCoarseMm:F3} at {fCoarseMm} mm, {fErrFine:F3} vs "
            + $"{fArea * fFineMm:F3} at {fFineMm} mm. That is not discretization: it is a "
            + "geometry or measurement defect.");
    }
}
