using System.Numerics;
using PicoGK;

namespace OpenDesignCore.Models;

/// <summary>
/// A foot for one upright of the scan bench's frame, mm (ADR-0004).
///
/// <para>
/// <b>There is no default set.</b> The design document (OBC Master,
/// <c>docs/electronics-design-studio/scan-bench.md</c>, section 5.5) says what
/// the foot is and gives none of its sizes: they "wait for measurements of the
/// parts in hand". The profile's width and the screw's diameter are nominal
/// figures of bought parts; the rest are the caller's.
/// </para>
/// </summary>
public sealed record ScanBenchFootParams
{
    /// <summary>
    /// Width of the square extrusion the foot wraps, mm. Section 5.2: every
    /// frame piece is 2020 profile, so 20. The slots sit on its faces' centre
    /// lines, which is where the foot's slotted holes are put.
    /// </summary>
    public required float ProfileWidthMm { get; init; }

    /// <summary>Thickness of each of the two walls, mm.</summary>
    public required float WallThicknessMm { get; init; }

    /// <summary>How far the walls rise above the sole's top, mm.</summary>
    public required float WallHeightMm { get; init; }

    /// <summary>Thickness of the sole under the upright's end, mm.</summary>
    public required float SoleThicknessMm { get; init; }

    /// <summary>Nominal diameter of the screws into the T-nuts, mm. M5 is 5.</summary>
    public required float FrameScrewDiameterMm { get; init; }

    /// <summary>
    /// Gap between a screw and its slot's wall, mm per side. From a fit record
    /// for the printer and material, not from this model.
    /// </summary>
    public required float HoleClearanceMm { get; init; }

    /// <summary>
    /// Height of the lower end of each slot above the sole's top, mm: where the
    /// screw's axis is when the screw is at the bottom of its slot.
    /// </summary>
    public required float SlotLowMm { get; init; }

    /// <summary>
    /// How far the screw's axis can move up its slot, mm. This is how far the
    /// fourth foot can be lowered below the upright's end to stop a rock.
    /// </summary>
    public required float SlotTravelMm { get; init; }
}

/// <summary>
/// A printed shoe for the bottom of one of the scan bench's four uprights.
///
/// <para>
/// Section 5.5 of the design document: "an L that wraps the two outer faces at
/// the bottom of an upright, with a sole under the upright's end", "held by two
/// M5 screws into T-nuts through slotted holes". Three feet are set with the
/// upright resting on the sole; the fourth is lowered in its slots until the
/// frame stops rocking. One model, printed four times.
/// </para>
///
/// <para>
/// <b>Print orientation:</b> the sole on the bed, the walls standing. The only
/// overhang is the arch at the top of each slot, one screw hole wide. Whether a
/// printer bridges that arch cleanly is not checked here. Bed fit is not
/// checked either: for a 20 mm profile the foot is a few tens of millimetres
/// each way, against the 350 x 350 x 350 mm of the Creality K2 Plus (OBCSlicer,
/// <c>docs/specs/FIELD-SPEC.md</c>).
/// </para>
///
/// <b>What this model does not check.</b>
/// <list type="bullet">
/// <item>The soft pad under the sole. The document has not chosen one, so the
/// sole's underside is plain and carries no recess.</item>
/// <item>That the screw is long enough. A screw passes through one wall into a
/// T-nut, so its length depends on <see cref="ScanBenchFootParams.WallThicknessMm"/>,
/// and the document leaves both unsettled.</item>
/// <item>That the two outer slots of an upright are free at its foot. Corner
/// brackets on the same faces would be in the way.</item>
/// <item>Strength. No load and no material are inputs.</item>
/// </list>
///
/// <para>
/// Origin: the upright's end sits on the sole in X, Y from 0 to the profile's
/// width, with the sole's underside at Z = 0. One wall lies against the
/// upright's face at X = 0, the other against its face at Y = 0.
/// </para>
/// </summary>
public static class ScanBenchFootModel
{
    public const string StrModelId = "scan-bench-foot/0.1";

    /// <summary>Width of each slot, mm: the screw plus its clearance each side.</summary>
    public static float FSlotWidthMm(ScanBenchFootParams p) =>
        p.FrameScrewDiameterMm + 2 * p.HoleClearanceMm;

    /// <summary>Material between the top of a slot and the top of its wall, mm.</summary>
    public static float FSlotTopLandMm(ScanBenchFootParams p) =>
        p.WallHeightMm - (p.SlotLowMm + p.SlotTravelMm + FSlotWidthMm(p) / 2f);

    /// <summary>Material between a slot and the wall's free end, mm.</summary>
    public static float FSlotSideLandMm(ScanBenchFootParams p) =>
        (p.ProfileWidthMm - FSlotWidthMm(p)) / 2f;

    /// <summary>Overall X, mm. Y is the same: the foot is square in plan.</summary>
    public static float FOuterXMm(ScanBenchFootParams p) => p.ProfileWidthMm + p.WallThicknessMm;

    /// <summary>Overall Y, mm.</summary>
    public static float FOuterYMm(ScanBenchFootParams p) => FOuterXMm(p);

    /// <summary>Overall Z, mm.</summary>
    public static float FOuterZMm(ScanBenchFootParams p) => p.SoleThicknessMm + p.WallHeightMm;

    /// <summary>
    /// Largest voxel size at which this model is meaningful, mm: the slot's
    /// clearance, or half the thinnest wall or land, or an eighth of the slot's
    /// width, whichever is smallest. The first two are the rule of
    /// <c>webcam-stand/0.1</c>; the third keeps the open-hole gate's probe
    /// resolved (<see cref="ScanBenchSolids.FMinVoxelsAcrossAHole"/>).
    /// </summary>
    public static float FResolutionFloorMm(ScanBenchFootParams p)
    {
        float fThinnest = Math.Min(
            Math.Min(p.WallThicknessMm, p.SoleThicknessMm),
            Math.Min(FSlotTopLandMm(p), FSlotSideLandMm(p)));
        return Math.Min(
            p.HoleClearanceMm,
            Math.Min(fThinnest / 2f, FSlotWidthMm(p) / ScanBenchSolids.FMinVoxelsAcrossAHole));
    }

    public static Voxels VoxBuild(Library oLib, ScanBenchFootParams p, float fVoxelSizeMm)
    {
        ValidateParams(p);

        float fFloor = FResolutionFloorMm(p);
        if (fVoxelSizeMm > fFloor)
        {
            throw new ResolutionFloorException(
                $"{StrModelId}: voxel size {fVoxelSizeMm} mm exceeds the resolution floor "
                + $"{fFloor:F4} mm for {FSlotWidthMm(p)} mm slots with {p.HoleClearanceMm} mm "
                + $"clearance in {p.WallThicknessMm} mm walls; refusing (ADR-0003).");
        }

        float fW = p.ProfileWidthMm;
        float fWall = p.WallThicknessMm;
        float fTop = FOuterZMm(p);
        float fOver = ScanBenchSolids.FOverMm(fVoxelSizeMm);

        // Bounding solid, then cut. Subtraction only, as every model here does.
        Voxels voxFoot = ScanBenchSolids.VoxBox(
            oLib, new Vector3(-fWall, -fWall, 0), new Vector3(fW, fW, fTop));

        // Where the upright stands: open above the sole and on the two inner
        // sides. What is left is the sole and the two walls.
        voxFoot -= ScanBenchSolids.VoxBox(
            oLib,
            new Vector3(0, 0, p.SoleThicknessMm),
            new Vector3(fW + fOver, fW + fOver, fTop + fOver));

        // One slot through each wall, on the centre line of the face it lies
        // against, where the profile's own slot and its T-nut are.
        float fZLow = p.SoleThicknessMm + p.SlotLowMm;
        float fZHigh = fZLow + p.SlotTravelMm;
        float fR = FSlotWidthMm(p) / 2f;
        float fMid = fW / 2f;

        foreach (float fZ in new[] { fZLow, fZHigh })
        {
            voxFoot -= ScanBenchSolids.VoxBore(
                oLib, new Vector3(-fWall, fMid, fZ), new Vector3(0, fMid, fZ), fR, fOver);
            voxFoot -= ScanBenchSolids.VoxBore(
                oLib, new Vector3(fMid, -fWall, fZ), new Vector3(fMid, 0, fZ), fR, fOver);
        }
        voxFoot -= ScanBenchSolids.VoxBox(
            oLib,
            new Vector3(-fWall - fOver, fMid - fR, fZLow),
            new Vector3(fOver, fMid + fR, fZHigh));
        voxFoot -= ScanBenchSolids.VoxBox(
            oLib,
            new Vector3(fMid - fR, -fWall - fOver, fZLow),
            new Vector3(fMid + fR, fOver, fZHigh));

        return voxFoot;
    }

    private static void ValidateParams(ScanBenchFootParams p)
    {
        // `!(x > 0)` and not `x <= 0`, so that NaN is refused too.
        if (!(p.ProfileWidthMm > 0) || !(p.WallThicknessMm > 0) || !(p.WallHeightMm > 0)
            || !(p.SoleThicknessMm > 0) || !(p.FrameScrewDiameterMm > 0))
        {
            throw new ArgumentException(
                $"{StrModelId}: profile width, wall thickness and height, sole thickness and "
                + "screw diameter must be > 0.");
        }
        if (!(p.HoleClearanceMm > 0))
        {
            throw new ArgumentException(
                $"{StrModelId}: holeClearanceMm must be > 0. A slot exactly the screw's size is "
                + "a press fit, and the foot has to slide on its screws.");
        }
        if (!(p.SlotTravelMm > 0))
        {
            throw new ArgumentException(
                $"{StrModelId}: slotTravelMm must be > 0. With no travel the holes are round and "
                + "the fourth foot cannot be lowered to stop the frame rocking.");
        }
        if (!(FSlotSideLandMm(p) > 0))
        {
            throw new ArgumentException(
                $"{StrModelId}: the slot, {FSlotWidthMm(p)} mm wide, is not narrower than the "
                + $"profile's face, {p.ProfileWidthMm} mm.");
        }
        if (!(p.SlotLowMm >= FSlotWidthMm(p) / 2f))
        {
            throw new ArgumentException(
                $"{StrModelId}: slotLowMm {p.SlotLowMm} mm is less than half the slot's width, "
                + $"{FSlotWidthMm(p) / 2f} mm. The slot would cut into the sole.");
        }
        if (!(FSlotTopLandMm(p) > 0))
        {
            throw new ArgumentException(
                $"{StrModelId}: the slot reaches {p.SlotLowMm + p.SlotTravelMm + FSlotWidthMm(p) / 2f} mm "
                + $"above the sole, and the wall is {p.WallHeightMm} mm high. The slot would "
                + "break out of the wall's top.");
        }
    }

    /// <summary>
    /// Validation gate: the envelope, and both ends of both slots open through
    /// their walls.
    /// </summary>
    public static void Validate(
        Library oLib, Voxels voxResult, ScanBenchFootParams p, float fVoxelSizeMm)
    {
        ScanBenchSolids.RequireEnvelope(
            StrModelId, voxResult, FOuterXMm(p), FOuterYMm(p), FOuterZMm(p), fVoxelSizeMm);

        float fZLow = p.SoleThicknessMm + p.SlotLowMm;
        float fR = FSlotWidthMm(p) / 2f;
        float fMid = p.ProfileWidthMm / 2f;

        foreach (float fZ in new[] { fZLow, fZLow + p.SlotTravelMm })
        {
            ScanBenchSolids.RequireOpenBore(
                StrModelId, oLib, voxResult,
                new Vector3(-p.WallThicknessMm, fMid, fZ), new Vector3(0, fMid, fZ),
                fR, fVoxelSizeMm, "a slot in the wall at X = 0");
            ScanBenchSolids.RequireOpenBore(
                StrModelId, oLib, voxResult,
                new Vector3(fMid, -p.WallThicknessMm, fZ), new Vector3(fMid, 0, fZ),
                fR, fVoxelSizeMm, "a slot in the wall at Y = 0");
        }
    }
}
