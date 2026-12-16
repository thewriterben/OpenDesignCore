using System.Numerics;
using PicoGK;

namespace OpenDesignCore.Models;

/// <summary>
/// Inputs for <see cref="PrinterFitGaugeModel"/>. There is no default set: the
/// three probe sizes are measurements of real parts the user holds, and the
/// rest are choices about one print. All lengths in mm (ADR-0004).
/// </summary>
public sealed record PrinterFitGaugeParams
{
    /// <summary>
    /// The plane the fitted cross-sections are printed in: <c>xy</c>,
    /// <c>xz</c> or <c>yz</c>. It is the <c>orientation</c> key of the fit
    /// entry the print is read into (OpenBuildCore ADR-0011).
    /// </summary>
    public required string Orientation { get; init; }

    /// <summary>Diameter of the real cylinder tried in the hole ladder. Measured on the part.</summary>
    public required float ProbePinDiameterMm { get; init; }

    /// <summary>Thickness of the real plate edge tried in the notch ladder. Measured on the part.</summary>
    public required float ProbePlateThicknessMm { get; init; }

    /// <summary>
    /// Diameter of the real hole tried on the peg ladder, measured on the
    /// part; null for a gauge with no pegs. Refused in <c>xz</c> and
    /// <c>yz</c>, where a peg would be an unsupported horizontal cylinder.
    /// </summary>
    public required float? ProbeHoleDiameterMm { get; init; }

    /// <summary>How far each peg stands above the plate. Given exactly when there is a peg ladder.</summary>
    public required float? PegHeightMm { get; init; }

    /// <summary>Clearance per side of column 0. May be negative: an interference.</summary>
    public required float ClearanceStartMm { get; init; }

    /// <summary>Clearance per side added from one column to the next.</summary>
    public required float ClearanceStepMm { get; init; }

    /// <summary>Number of columns, 2 to <see cref="PrinterFitGaugeModel.NMaxRungs"/>.</summary>
    public required int RungCount { get; init; }

    /// <summary>Thickness of the gauge's plate: the depth of every hole and notch.</summary>
    public required float PlateThicknessMm { get; init; }

    /// <summary>Solid left between neighbouring features, and between a feature and an edge.</summary>
    public required float WallMm { get; init; }

    /// <summary>How far each notch runs in from the plate's top edge.</summary>
    public required float NotchDepthMm { get; init; }

    /// <summary>Diameter of one tally dot. Column n carries n + 1 of them.</summary>
    public required float TallyDotMm { get; init; }

    /// <summary>Drawn width of the square reference window and the square reference tongue.</summary>
    public required float ReferenceWidthMm { get; init; }

    /// <summary>
    /// Depth of the foot an upright gauge stands on, through the plate's
    /// thickness. Given exactly when the orientation is <c>xz</c> or
    /// <c>yz</c>.
    /// </summary>
    public required float? FootDepthMm { get; init; }

    /// <summary>Height of that foot up the plate. Given exactly when there is a foot.</summary>
    public required float? FootHeightMm { get; init; }
}

/// <summary>
/// printer-fit-gauge/0.1: one print from which a user reads one entry of the
/// <c>fit</c> block in OpenBuildCore's machine record (its ADR-0011): an
/// offset for outer features, an offset for inner features, and a clearance
/// for a press, snug, sliding and loose fit. The design and the arithmetic
/// are ADR-0026; the reading procedure is
/// <c>examples/printer-fit-gauge/README.md</c>.
///
/// <para>
/// THE PLATE FRAME. The gauge is drawn in its own frame: u along the row of
/// columns, v up the plate from its bottom edge, w through its thickness. The
/// plate is <c>[0, U] x [0, V] x [0, T]</c>. <see cref="VecPose"/> turns that
/// frame onto the printer's axes, by a proper rotation, so a column's dots
/// read the same way round in every orientation:
/// </para>
/// <list type="bullet">
///   <item><c>xy</c>: (x, y, z) = (u, v, w). The plate lies flat.</item>
///   <item><c>xz</c>: (x, y, z) = (u, -w, v). It stands on its bottom edge along X.</item>
///   <item><c>yz</c>: (x, y, z) = (w, u, v). It stands on its bottom edge along Y.</item>
/// </list>
/// <para>
/// In every orientation the lowest point of the gauge is Z = 0.
/// </para>
///
/// <para>
/// THE COLUMNS. Column n stands for the clearance per side
/// <c>c_n = ClearanceStartMm + n * ClearanceStepMm</c>. From the bottom of the
/// plate up it carries n + 1 tally dots in rows of three, a peg of diameter
/// <c>ProbeHoleDiameterMm - 2 c_n</c> if there is a peg ladder, a hole of
/// diameter <c>ProbePinDiameterMm + 2 c_n</c>, and a notch
/// <c>ProbePlateThicknessMm + 2 c_n</c> wide, open to the top edge. Past the
/// last column are the reference window, a square hole, and above it the
/// reference tongue, a square tab on the top edge, both
/// <c>ReferenceWidthMm</c> across.
/// </para>
///
/// <para>
/// WHAT THIS MODEL DOES NOT KNOW. Anything about the print: the slicer's
/// settings, the first layer, the seam. Whether an upright gauge stays
/// standing on its foot is not checked either.
/// </para>
/// </summary>
public static class PrinterFitGaugeModel
{
    public const string StrModelId = "printer-fit-gauge/0.1";

    public const string StrOrientationXy = "xy";
    public const string StrOrientationXz = "xz";
    public const string StrOrientationYz = "yz";

    /// <summary>
    /// Most columns a gauge may have. Nine dots are three rows of three,
    /// which a reader takes in without counting twice; the limit is a choice
    /// about reading, not a measurement.
    /// </summary>
    public const int NMaxRungs = 9;

    /// <summary>Tally dots in one row.</summary>
    public const int NTallyPerRow = 3;

    public static bool BUpright(PrinterFitGaugeParams p) => p.Orientation != StrOrientationXy;

    public static bool BHasPegs(PrinterFitGaugeParams p) => p.ProbeHoleDiameterMm is not null;

    /// <summary>Clearance per side that column n stands for. This is the figure a reading records.</summary>
    public static float FClearanceMm(PrinterFitGaugeParams p, int n)
        => p.ClearanceStartMm + n * p.ClearanceStepMm;

    public static float FHoleDiameterMm(PrinterFitGaugeParams p, int n)
        => p.ProbePinDiameterMm + 2 * FClearanceMm(p, n);

    public static float FNotchWidthMm(PrinterFitGaugeParams p, int n)
        => p.ProbePlateThicknessMm + 2 * FClearanceMm(p, n);

    /// <summary>Peg diameter in column n. A peg shrinks as the clearance grows. Only with a peg ladder.</summary>
    public static float FPegDiameterMm(PrinterFitGaugeParams p, int n)
        => p.ProbeHoleDiameterMm!.Value - 2 * FClearanceMm(p, n);

    // ---- layout, all in the plate frame -------------------------------------

    /// <summary>Centre to centre of neighbouring tally dots: a dot and a dot's width of solid.</summary>
    public static float FTallyPitchMm(PrinterFitGaugeParams p) => 2 * p.TallyDotMm;

    public static int NTallyRows(PrinterFitGaugeParams p) => (p.RungCount + NTallyPerRow - 1) / NTallyPerRow;

    /// <summary>Width of a full row of dots. Every column keeps room for one, so the rows line up.</summary>
    private static float FTallyWidthMm(PrinterFitGaugeParams p)
        => (NTallyPerRow - 1) * FTallyPitchMm(p) + p.TallyDotMm;

    private static float FTallyHeightMm(PrinterFitGaugeParams p)
        => (NTallyRows(p) - 1) * FTallyPitchMm(p) + p.TallyDotMm;

    private static float FLargestHoleMm(PrinterFitGaugeParams p) => FHoleDiameterMm(p, p.RungCount - 1);

    private static float FLargestPegMm(PrinterFitGaugeParams p) => FPegDiameterMm(p, 0);

    /// <summary>Width a column needs: its widest feature.</summary>
    public static float FColumnWidthMm(PrinterFitGaugeParams p)
    {
        float fWidth = Math.Max(
            FTallyWidthMm(p), Math.Max(FLargestHoleMm(p), FNotchWidthMm(p, p.RungCount - 1)));
        return BHasPegs(p) ? Math.Max(fWidth, FLargestPegMm(p)) : fWidth;
    }

    public static float FColumnPitchMm(PrinterFitGaugeParams p) => FColumnWidthMm(p) + p.WallMm;

    /// <summary>u of column n's centre line.</summary>
    public static float FColumnCentreUMm(PrinterFitGaugeParams p, int n)
        => p.WallMm + FColumnWidthMm(p) / 2f + n * FColumnPitchMm(p);

    /// <summary>u of the reference pair's near side. Its far side is one reference width on.</summary>
    public static float FReferenceUMm(PrinterFitGaugeParams p) => p.WallMm + p.RungCount * FColumnPitchMm(p);

    /// <summary>U: the plate's length along the row of columns.</summary>
    public static float FPlateLengthMm(PrinterFitGaugeParams p)
        => FReferenceUMm(p) + p.ReferenceWidthMm + p.WallMm;

    /// <summary>v where the features start: above the foot if there is one, then a wall.</summary>
    private static float FBaseVMm(PrinterFitGaugeParams p)
        => (BUpright(p) ? p.FootHeightMm!.Value : 0f) + p.WallMm;

    /// <summary>u and v of tally dot k (0 to n) of column n. Rows fill from the bottom, left to right.</summary>
    public static Vector2 VecTallyDotUvMm(PrinterFitGaugeParams p, int n, int k)
        => new(
            FColumnCentreUMm(p, n) + (k % NTallyPerRow - (NTallyPerRow - 1) / 2f) * FTallyPitchMm(p),
            FBaseVMm(p) + p.TallyDotMm / 2f + k / NTallyPerRow * FTallyPitchMm(p));

    private static float FTallyTopVMm(PrinterFitGaugeParams p) => FBaseVMm(p) + FTallyHeightMm(p);

    /// <summary>v of the peg row's centre line. Only with a peg ladder.</summary>
    public static float FPegCentreVMm(PrinterFitGaugeParams p)
        => FTallyTopVMm(p) + p.WallMm + FLargestPegMm(p) / 2f;

    /// <summary>v of the hole row's centre line.</summary>
    public static float FHoleCentreVMm(PrinterFitGaugeParams p)
    {
        float fBelow = BHasPegs(p) ? FPegCentreVMm(p) + FLargestPegMm(p) / 2f : FTallyTopVMm(p);
        return fBelow + p.WallMm + FLargestHoleMm(p) / 2f;
    }

    /// <summary>
    /// V: the plate's height, bottom edge to the edge the notches open in.
    /// The taller of what the ladders need and what the reference window
    /// needs, so neither is ever refused for want of room.
    /// </summary>
    public static float FPlateHeightMm(PrinterFitGaugeParams p)
    {
        float fLadders = FHoleCentreVMm(p) + FLargestHoleMm(p) / 2f + p.WallMm + p.NotchDepthMm;
        float fWindow = FBaseVMm(p) + p.ReferenceWidthMm + p.WallMm;
        return Math.Max(fLadders, fWindow);
    }

    /// <summary>v of the reference window's lower side. A wall separates its upper side from the top edge.</summary>
    public static float FWindowVMm(PrinterFitGaugeParams p)
        => FPlateHeightMm(p) - p.WallMm - p.ReferenceWidthMm;

    /// <summary>Extent in u. The tongue adds nothing to it.</summary>
    public static float FOuterUMm(PrinterFitGaugeParams p) => FPlateLengthMm(p);

    /// <summary>Extent in v: the plate and the tongue standing on its top edge.</summary>
    public static float FOuterVMm(PrinterFitGaugeParams p) => FPlateHeightMm(p) + p.ReferenceWidthMm;

    /// <summary>Extent in w: the foot's depth when upright, else the plate and its pegs.</summary>
    public static float FOuterWMm(PrinterFitGaugeParams p)
    {
        if (BUpright(p))
            return p.FootDepthMm!.Value;
        return p.PlateThicknessMm + (BHasPegs(p) ? p.PegHeightMm!.Value : 0f);
    }

    public static float FOuterXMm(PrinterFitGaugeParams p)
        => p.Orientation == StrOrientationYz ? FOuterWMm(p) : FOuterUMm(p);

    public static float FOuterYMm(PrinterFitGaugeParams p) => p.Orientation switch
    {
        StrOrientationXy => FOuterVMm(p),
        StrOrientationXz => FOuterWMm(p),
        _ => FOuterUMm(p),
    };

    public static float FOuterZMm(PrinterFitGaugeParams p)
        => BUpright(p) ? FOuterVMm(p) : FOuterWMm(p);

    /// <summary>The plate frame turned onto the printer's axes. See the class comment.</summary>
    public static Vector3 VecPose(PrinterFitGaugeParams p, float fU, float fV, float fW) => p.Orientation switch
    {
        StrOrientationXz => new Vector3(fU, -fW, fV),
        StrOrientationYz => new Vector3(fW, fU, fV),
        _ => new Vector3(fU, fV, fW),
    };

    /// <summary>
    /// Coarsest voxel the model accepts: the smaller of twice the clearance
    /// step and an eighth of the smallest feature.
    ///
    /// <para>
    /// The first term keeps the voxel no larger than the difference between
    /// neighbouring columns' drawn sizes. Measured 2026-12-15, PicoGK 2.2.0
    /// (ADR-0026 has the table): at the floor, with a step of 0.1 mm, every
    /// hole, notch and peg of the mesh was within 0.0033 mm of its drawn
    /// size. <c>GaugeAtItsFloorKeepsEveryRungApart</c> holds the built gauge
    /// to a quarter of the step there. The second term is the scan-bench parts' rule
    /// (<see cref="ScanBenchSolids.FMinVoxelsAcrossAHole"/>): the open-hole
    /// gate's probe is half a hole wide and has to be several voxels itself.
    /// </para>
    /// </summary>
    public static float FResolutionFloorMm(PrinterFitGaugeParams p)
    {
        float fSmallest = Math.Min(
            Math.Min(p.TallyDotMm, FHoleDiameterMm(p, 0)),
            Math.Min(FNotchWidthMm(p, 0), Math.Min(p.WallMm, p.PlateThicknessMm)));
        fSmallest = Math.Min(fSmallest, Math.Min(p.NotchDepthMm, p.ReferenceWidthMm));
        if (BHasPegs(p))
            fSmallest = Math.Min(fSmallest, FPegDiameterMm(p, p.RungCount - 1));

        return Math.Min(2 * p.ClearanceStepMm, fSmallest / ScanBenchSolids.FMinVoxelsAcrossAHole);
    }

    /// <summary>Refuses a parameter set that draws no gauge, saying which figure and why.</summary>
    public static void ValidateParams(PrinterFitGaugeParams p)
    {
        if (p.Orientation is not (StrOrientationXy or StrOrientationXz or StrOrientationYz))
        {
            throw new ArgumentException(
                $"{StrModelId}: orientation '{p.Orientation}' is not one of xy, xz, yz, the plane "
                + "the fitted cross-sections are printed in.");
        }

        RequirePositive(p.ProbePinDiameterMm, "probe pin diameter");
        RequirePositive(p.ProbePlateThicknessMm, "probe plate thickness");
        RequirePositive(p.ClearanceStepMm, "clearance step");
        RequirePositive(p.PlateThicknessMm, "plate thickness");
        RequirePositive(p.WallMm, "wall");
        RequirePositive(p.NotchDepthMm, "notch depth");
        RequirePositive(p.TallyDotMm, "tally dot");
        RequirePositive(p.ReferenceWidthMm, "reference width");

        if (!float.IsFinite(p.ClearanceStartMm))
            throw new ArgumentException($"{StrModelId}: clearance start is not a number.");

        if (p.RungCount < 2 || p.RungCount > NMaxRungs)
        {
            throw new ArgumentException(
                $"{StrModelId}: rung count {p.RungCount} is outside 2 to {NMaxRungs}. One column "
                + "grades nothing, and a tally past nine dots is miscounted.");
        }

        if ((p.ProbeHoleDiameterMm is null) != (p.PegHeightMm is null))
        {
            throw new ArgumentException(
                $"{StrModelId}: a peg ladder needs both the probe hole diameter and the peg "
                + "height; give both or neither.");
        }

        if (BHasPegs(p))
        {
            if (BUpright(p))
            {
                throw new ArgumentException(
                    $"{StrModelId}: a peg ladder is drawn only in the xy orientation. In "
                    + $"{p.Orientation} each peg would be an unsupported horizontal cylinder.");
            }
            RequirePositive(p.ProbeHoleDiameterMm!.Value, "probe hole diameter");
            RequirePositive(p.PegHeightMm!.Value, "peg height");
        }

        if ((p.FootDepthMm is null) != (p.FootHeightMm is null) || BUpright(p) != (p.FootDepthMm is not null))
        {
            throw new ArgumentException(
                $"{StrModelId}: an upright gauge (xz, yz) stands on a foot and needs both the foot "
                + "depth and the foot height; a flat one (xy) has no foot and takes neither. "
                + $"Orientation is {p.Orientation}.");
        }

        if (BUpright(p))
        {
            RequirePositive(p.FootHeightMm!.Value, "foot height");
            if (!(p.FootDepthMm!.Value > p.PlateThicknessMm))
            {
                throw new ArgumentException(
                    $"{StrModelId}: foot depth {p.FootDepthMm.Value:F2} mm is not more than the "
                    + $"plate thickness {p.PlateThicknessMm:F2} mm, so it is no foot.");
            }
        }

        // The tight end is where a size can run out: column 0 has the smallest
        // hole and notch, the last column the smallest peg.
        if (!(FHoleDiameterMm(p, 0) > 0) || !(FNotchWidthMm(p, 0) > 0))
        {
            throw new ArgumentException(
                $"{StrModelId}: clearance start {p.ClearanceStartMm:F3} mm leaves column 0 a hole "
                + $"of {FHoleDiameterMm(p, 0):F3} mm and a notch of {FNotchWidthMm(p, 0):F3} mm. "
                + "Both must be more than nothing.");
        }

        if (BHasPegs(p) && !(FPegDiameterMm(p, p.RungCount - 1) > 0))
        {
            throw new ArgumentException(
                $"{StrModelId}: the last column's peg comes to "
                + $"{FPegDiameterMm(p, p.RungCount - 1):F3} mm. Fewer rungs, or a smaller step.");
        }
    }

    private static void RequirePositive(float fValue, string strName)
    {
        // Written as a negated comparison so that NaN is refused too.
        if (!(fValue > 0))
            throw new ArgumentException($"{StrModelId}: {strName} must be more than zero, got {fValue}.");
    }

    /// <summary>Builds the gauge in the orientation its parameters name.</summary>
    public static Voxels VoxBuild(Library oLib, PrinterFitGaugeParams p, float fVoxelSizeMm)
    {
        ValidateParams(p);

        float fFloor = FResolutionFloorMm(p);
        if (fVoxelSizeMm > fFloor)
        {
            throw new ResolutionFloorException(
                $"{StrModelId}: voxel size {fVoxelSizeMm:F4} mm is coarser than the resolution "
                + $"floor {fFloor:F4} mm. The floor is the smaller of twice the clearance step "
                + $"({2 * p.ClearanceStepMm:F4} mm), which keeps neighbouring columns apart, and "
                + "an eighth of the smallest feature.");
        }

        float fOver = ScanBenchSolids.FOverMm(fVoxelSizeMm);
        float fT = p.PlateThicknessMm;
        float fU = FPlateLengthMm(p);
        float fV = FPlateHeightMm(p);
        float fRef = p.ReferenceWidthMm;
        float fRefU = FReferenceUMm(p);

        // Solid first: the plate, the tongue on its top edge, the foot, the pegs.
        Voxels vox = VoxBoxUvw(oLib, p, new Vector3(0, 0, 0), new Vector3(fU, fV, fT));

        // The tongue starts inside the plate's top wall so the two are one solid.
        vox += VoxBoxUvw(
            oLib, p,
            new Vector3(fRefU, fV - p.WallMm / 2f, 0),
            new Vector3(fRefU + fRef, fV + fRef, fT));

        if (BUpright(p))
        {
            float fHalf = p.FootDepthMm!.Value / 2f;
            vox += VoxBoxUvw(
                oLib, p,
                new Vector3(0, 0, fT / 2f - fHalf),
                new Vector3(fU, p.FootHeightMm!.Value, fT / 2f + fHalf));
        }

        if (BHasPegs(p))
        {
            for (int n = 0; n < p.RungCount; n++)
            {
                vox += VoxPeg(
                    oLib, p, FColumnCentreUMm(p, n), FPegCentreVMm(p),
                    FPegDiameterMm(p, n) / 2f, fT / 2f, fT + p.PegHeightMm!.Value);
            }
        }

        // Then the cuts: holes, notches, tally dots, the reference window.
        for (int n = 0; n < p.RungCount; n++)
        {
            float fCentreU = FColumnCentreUMm(p, n);

            vox -= VoxThroughBore(oLib, p, fCentreU, FHoleCentreVMm(p), FHoleDiameterMm(p, n) / 2f, fOver);

            float fHalfNotch = FNotchWidthMm(p, n) / 2f;
            vox -= VoxBoxUvw(
                oLib, p,
                new Vector3(fCentreU - fHalfNotch, fV - p.NotchDepthMm, -fOver),
                new Vector3(fCentreU + fHalfNotch, fV + fOver, fT + fOver));

            for (int k = 0; k <= n; k++)
            {
                Vector2 vecDot = VecTallyDotUvMm(p, n, k);
                vox -= VoxThroughBore(oLib, p, vecDot.X, vecDot.Y, p.TallyDotMm / 2f, fOver);
            }
        }

        vox -= VoxBoxUvw(
            oLib, p,
            new Vector3(fRefU, FWindowVMm(p), -fOver),
            new Vector3(fRefU + fRef, FWindowVMm(p) + fRef, fT + fOver));

        return vox;
    }

    /// <summary>
    /// The gate before export. The envelope is checked against the analytic
    /// one, and because an envelope cannot see a hole, every hole, notch and
    /// tally dot and the window are each probed for material: a closed tally
    /// dot is a column read as its neighbour.
    /// </summary>
    public static void Validate(Library oLib, Voxels voxResult, PrinterFitGaugeParams p, float fVoxelSizeMm)
    {
        ScanBenchSolids.RequireEnvelope(
            StrModelId, voxResult, FOuterXMm(p), FOuterYMm(p), FOuterZMm(p), fVoxelSizeMm);

        float fT = p.PlateThicknessMm;
        float fV = FPlateHeightMm(p);

        for (int n = 0; n < p.RungCount; n++)
        {
            float fCentreU = FColumnCentreUMm(p, n);

            ScanBenchSolids.RequireOpenBore(
                StrModelId, oLib, voxResult,
                VecPose(p, fCentreU, FHoleCentreVMm(p), 0), VecPose(p, fCentreU, FHoleCentreVMm(p), fT),
                FHoleDiameterMm(p, n) / 2f, fVoxelSizeMm, $"the hole of column {n}");

            float fQuarterNotch = FNotchWidthMm(p, n) / 4f;
            RequireOpenBoxUvw(
                oLib, voxResult, p,
                new Vector3(fCentreU - fQuarterNotch, fV - 0.75f * p.NotchDepthMm, 0.25f * fT),
                new Vector3(fCentreU + fQuarterNotch, fV - 0.25f * p.NotchDepthMm, 0.75f * fT),
                $"the notch of column {n}");

            for (int k = 0; k <= n; k++)
            {
                Vector2 vecDot = VecTallyDotUvMm(p, n, k);
                ScanBenchSolids.RequireOpenBore(
                    StrModelId, oLib, voxResult,
                    VecPose(p, vecDot.X, vecDot.Y, 0), VecPose(p, vecDot.X, vecDot.Y, fT),
                    p.TallyDotMm / 2f, fVoxelSizeMm, $"tally dot {k} of column {n}");
            }
        }

        float fRef = p.ReferenceWidthMm;
        RequireOpenBoxUvw(
            oLib, voxResult, p,
            new Vector3(FReferenceUMm(p) + 0.25f * fRef, FWindowVMm(p) + 0.25f * fRef, 0.25f * fT),
            new Vector3(FReferenceUMm(p) + 0.75f * fRef, FWindowVMm(p) + 0.75f * fRef, 0.75f * fT),
            "the reference window");
    }

    /// <summary>A box given by two corners in the plate frame, turned into the printed pose.</summary>
    private static Voxels VoxBoxUvw(Library oLib, PrinterFitGaugeParams p, Vector3 vecMinUvw, Vector3 vecMaxUvw)
    {
        Vector3 vecA = VecPose(p, vecMinUvw.X, vecMinUvw.Y, vecMinUvw.Z);
        Vector3 vecB = VecPose(p, vecMaxUvw.X, vecMaxUvw.Y, vecMaxUvw.Z);
        return ScanBenchSolids.VoxBox(oLib, Vector3.Min(vecA, vecB), Vector3.Max(vecA, vecB));
    }

    private static void RequireOpenBoxUvw(
        Library oLib, Voxels voxResult, PrinterFitGaugeParams p,
        Vector3 vecMinUvw, Vector3 vecMaxUvw, string strWhat)
    {
        Vector3 vecA = VecPose(p, vecMinUvw.X, vecMinUvw.Y, vecMinUvw.Z);
        Vector3 vecB = VecPose(p, vecMaxUvw.X, vecMaxUvw.Y, vecMaxUvw.Z);
        ScanBenchSolids.RequireOpenBox(
            StrModelId, oLib, voxResult, Vector3.Min(vecA, vecB), Vector3.Max(vecA, vecB), strWhat);
    }

    /// <summary>A round bore through the plate's thickness at (u, v).</summary>
    private static Voxels VoxThroughBore(
        Library oLib, PrinterFitGaugeParams p, float fU, float fV, float fRadiusMm, float fOverMm)
        => ScanBenchSolids.VoxBore(
            oLib, VecPose(p, fU, fV, 0), VecPose(p, fU, fV, p.PlateThicknessMm), fRadiusMm, fOverMm);

    /// <summary>
    /// A flat-ended peg along w at (u, v), from <paramref name="fW0Mm"/> to
    /// <paramref name="fW1Mm"/>: a lattice beam, whose ends are hemispheres,
    /// clipped to the span by a box.
    /// </summary>
    private static Voxels VoxPeg(
        Library oLib, PrinterFitGaugeParams p, float fU, float fV, float fRadiusMm, float fW0Mm, float fW1Mm)
    {
        Voxels voxBeam = Voxels.voxLatticeBeam(
            oLib, VecPose(p, fU, fV, fW0Mm - fRadiusMm - 1f), fRadiusMm,
            VecPose(p, fU, fV, fW1Mm + fRadiusMm + 1f), fRadiusMm);
        return voxBeam.voxBoolIntersect(VoxBoxUvw(
            oLib, p,
            new Vector3(fU - fRadiusMm - 1f, fV - fRadiusMm - 1f, fW0Mm),
            new Vector3(fU + fRadiusMm + 1f, fV + fRadiusMm + 1f, fW1Mm)));
    }
}
