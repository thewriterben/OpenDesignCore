using System.Numerics;
using PicoGK;

namespace OpenDesignCore.Models;

/// <summary>
/// A printed washer for the scan bench's shroud panels, mm (ADR-0004).
///
/// <para>
/// <b>There is no default set.</b> The design document (OBC Master,
/// <c>docs/electronics-design-studio/scan-bench.md</c>, section 5.7) gives the
/// washer as "about 20 mm across" and 2 mm thick under an M5 screw. "About" is
/// not a dimension, and the hole's clearance is a property of the printer, so
/// the caller states every figure.
/// </para>
/// </summary>
public sealed record ScanBenchWasherParams
{
    /// <summary>Outside diameter, mm. Section 5.7: about 20.</summary>
    public required float OuterDiameterMm { get; init; }

    /// <summary>Thickness, mm. Section 5.7: 2.</summary>
    public required float ThicknessMm { get; init; }

    /// <summary>Nominal diameter of the screw through it, mm. M5 is 5.</summary>
    public required float ScrewDiameterMm { get; init; }

    /// <summary>
    /// Gap between the screw and the hole's wall, mm per side. From a fit
    /// record for the printer and material, not from this model.
    /// </summary>
    public required float HoleClearanceMm { get; init; }
}

/// <summary>
/// A flat disc with one screw hole, which spreads an M5 screw's head over a
/// foam board panel so the board is not crushed. Sixteen hold the scan bench's
/// fixed shroud panels (section 5.7 of the design document).
///
/// <para>
/// <b>Print orientation:</b> flat, either face on the bed. No overhang, so no
/// support. Bed fit is not checked here: at the section's 20 mm the washer is
/// far inside the 350 x 350 mm bed of the Creality K2 Plus (OBCSlicer,
/// <c>docs/specs/FIELD-SPEC.md</c>).
/// </para>
///
/// <b>What this model does not check.</b>
/// <list type="bullet">
/// <item>That the washer spreads the load enough for the board. The board's
/// crush strength is not an input.</item>
/// <item>That the screw's head is wider than the hole.</item>
/// </list>
///
/// <para>Origin: the hole's axis is the Z axis; the lower face is at Z = 0.</para>
/// </summary>
public static class ScanBenchWasherModel
{
    public const string StrModelId = "scan-bench-washer/0.1";

    /// <summary>Diameter of the hole, mm: the screw plus its clearance each side.</summary>
    public static float FHoleDiameterMm(ScanBenchWasherParams p) =>
        p.ScrewDiameterMm + 2 * p.HoleClearanceMm;

    /// <summary>Width of the ring of material round the hole, mm.</summary>
    public static float FRingWidthMm(ScanBenchWasherParams p) =>
        (p.OuterDiameterMm - FHoleDiameterMm(p)) / 2f;

    public static float FOuterXMm(ScanBenchWasherParams p) => p.OuterDiameterMm;
    public static float FOuterYMm(ScanBenchWasherParams p) => p.OuterDiameterMm;
    public static float FOuterZMm(ScanBenchWasherParams p) => p.ThicknessMm;

    /// <summary>
    /// Largest voxel size at which this model is meaningful, mm: the hole's
    /// clearance, or half the thinnest wall, or an eighth of the hole, whichever
    /// is smallest. The first two are the rule of <c>webcam-stand/0.1</c>; the
    /// third keeps the open-hole gate's probe resolved
    /// (<see cref="ScanBenchSolids.FMinVoxelsAcrossAHole"/>).
    /// </summary>
    public static float FResolutionFloorMm(ScanBenchWasherParams p) =>
        Math.Min(
            p.HoleClearanceMm,
            Math.Min(
                Math.Min(p.ThicknessMm, FRingWidthMm(p)) / 2f,
                FHoleDiameterMm(p) / ScanBenchSolids.FMinVoxelsAcrossAHole));

    public static Voxels VoxBuild(Library oLib, ScanBenchWasherParams p, float fVoxelSizeMm)
    {
        ValidateParams(p);

        float fFloor = FResolutionFloorMm(p);
        if (fVoxelSizeMm > fFloor)
        {
            throw new ResolutionFloorException(
                $"{StrModelId}: voxel size {fVoxelSizeMm} mm exceeds the resolution floor "
                + $"{fFloor:F4} mm for a {FHoleDiameterMm(p)} mm hole with {p.HoleClearanceMm} mm "
                + $"clearance in a washer {p.ThicknessMm} mm thick; refusing (ADR-0003).");
        }

        float fOver = ScanBenchSolids.FOverMm(fVoxelSizeMm);

        Voxels voxWasher = ScanBenchSolids.VoxDiscZ(oLib, p.OuterDiameterMm / 2f, 0, p.ThicknessMm);
        voxWasher -= ScanBenchSolids.VoxBore(
            oLib, Vector3.Zero, new Vector3(0, 0, p.ThicknessMm), FHoleDiameterMm(p) / 2f, fOver);
        return voxWasher;
    }

    private static void ValidateParams(ScanBenchWasherParams p)
    {
        // `!(x > 0)` and not `x <= 0`, so that NaN is refused too.
        if (!(p.OuterDiameterMm > 0) || !(p.ThicknessMm > 0) || !(p.ScrewDiameterMm > 0))
        {
            throw new ArgumentException(
                $"{StrModelId}: outer diameter, thickness and screw diameter must be > 0.");
        }
        if (!(p.HoleClearanceMm > 0))
        {
            throw new ArgumentException(
                $"{StrModelId}: holeClearanceMm must be > 0. A hole exactly the screw's size is "
                + "a press fit, which this model does not claim to make.");
        }
        if (!(FRingWidthMm(p) > 0))
        {
            throw new ArgumentException(
                $"{StrModelId}: the hole, {FHoleDiameterMm(p)} mm, is not smaller than the "
                + $"washer, {p.OuterDiameterMm} mm. Nothing would be left round it.");
        }
    }

    /// <summary>Validation gate: the envelope, and the hole open from face to face.</summary>
    public static void Validate(
        Library oLib, Voxels voxResult, ScanBenchWasherParams p, float fVoxelSizeMm)
    {
        ScanBenchSolids.RequireEnvelope(
            StrModelId, voxResult, FOuterXMm(p), FOuterYMm(p), FOuterZMm(p), fVoxelSizeMm);
        ScanBenchSolids.RequireOpenBore(
            StrModelId, oLib, voxResult, Vector3.Zero, new Vector3(0, 0, p.ThicknessMm),
            FHoleDiameterMm(p) / 2f, fVoxelSizeMm, "the screw hole");
    }
}
