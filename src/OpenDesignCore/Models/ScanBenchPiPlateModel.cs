using System.Numerics;
using PicoGK;

namespace OpenDesignCore.Models;

/// <summary>
/// The scan bench's plate for its Raspberry Pi, mm (ADR-0004).
///
/// <para>
/// <b>There is no default set.</b> The design document (OBC Master,
/// <c>docs/electronics-design-studio/scan-bench.md</c>, section 5.5) says "The
/// board's hole pattern is taken from the board in hand", and the plate's
/// dimensions "wait for measurements of the parts in hand". So every figure is
/// required, and a run records where the board's figures came from.
/// </para>
/// </summary>
public sealed record ScanBenchPiPlateParams
{
    // ── The frame ──

    /// <summary>
    /// Width of the post's face the plate lies on, mm. Section 5.2: every frame
    /// piece is 2020 profile, so 20. Its slot is on the face's centre line,
    /// which is where the two frame screws are put.
    /// </summary>
    public required float ProfileWidthMm { get; init; }

    /// <summary>Nominal diameter of the two screws into the T-nuts, mm. M5 is 5.</summary>
    public required float FrameScrewDiameterMm { get; init; }

    /// <summary>Distance between the two frame screws' axes, along the post, mm.</summary>
    public required float FrameScrewSpacingMm { get; init; }

    // ── The body, which sits in the panel's window ──

    /// <summary>Width of the body, across the post, mm.</summary>
    public required float BodyWidthMm { get; init; }

    /// <summary>Length of the body, along the post, mm.</summary>
    public required float BodyLengthMm { get; init; }

    /// <summary>
    /// Depth of the body, from the flange to the post's face, mm. The flange
    /// laps the panel from outside, so this is at least the panel's thickness
    /// (section 5.7: 4.76 mm foam board). Not checked here.
    /// </summary>
    public required float BodyDepthMm { get; init; }

    // ── The flange ──

    /// <summary>How far the flange stands out round the body, mm. Section 5.7: about 10.</summary>
    public required float FlangeWidthMm { get; init; }

    /// <summary>Thickness of the flange, mm.</summary>
    public required float FlangeThicknessMm { get; init; }

    // ── The board, measured on the board in hand ──

    /// <summary>Distance between the board's mounting holes across the post, mm. Measured.</summary>
    public required float BoardHolePitchXMm { get; init; }

    /// <summary>Distance between the board's mounting holes along the post, mm. Measured.</summary>
    public required float BoardHolePitchYMm { get; init; }

    /// <summary>Centre of the hole pattern from the post's centre line, mm, signed.</summary>
    public required float BoardOffsetXMm { get; init; }

    /// <summary>Centre of the hole pattern from the body's middle, along the post, mm, signed.</summary>
    public required float BoardOffsetYMm { get; init; }

    /// <summary>Nominal diameter of the screws that hold the four standoffs, mm.</summary>
    public required float StandoffScrewDiameterMm { get; init; }

    /// <summary>
    /// Gap between each screw and its hole's wall, mm per side. From a fit
    /// record for the printer and material, not from this model.
    /// </summary>
    public required float HoleClearanceMm { get; init; }

    // ── The cable slot ──

    /// <summary>Centre of the cable slot from the post's centre line, mm, signed.</summary>
    public required float CableSlotCentreXMm { get; init; }

    /// <summary>Centre of the cable slot from the body's middle, along the post, mm, signed.</summary>
    public required float CableSlotCentreYMm { get; init; }

    /// <summary>Width of the cable slot, across the post, mm.</summary>
    public required float CableSlotWidthMm { get; init; }

    /// <summary>Length of the cable slot, along the post, mm.</summary>
    public required float CableSlotLengthMm { get; init; }
}

/// <summary>
/// A printed plate that carries a Raspberry Pi on the outer face of the scan
/// bench's side post, with a flange that closes the shroud's window round it.
///
/// <para>
/// Section 5.5 of the design document: the Pi "sits on a printed plate with
/// four standoffs, held by two M5 screws into T-nuts on the post's outer face".
/// Section 5.7: the side panel "has a window cut round" the plate, and "The
/// plate's model gains a flange about 10 mm wide that laps over the window's
/// edge from outside"; "how the cables pass the plate is drawn with the plate".
/// </para>
///
/// <para>
/// <b>How the document was read.</b> The plate is a body with a wider flange on
/// its outer face. The body sits in the panel's window with its inner face on
/// the post; the flange lies on the panel's outside. The four standoffs are
/// bought parts (the order list leaves them unpriced), so the plate carries
/// four screw holes in a rectangle, not printed posts. The cables pass through
/// one rectangular slot in the body, beside the post. The rectangle and the
/// slot are this model's reading, not the document's words.
/// </para>
///
/// <para>
/// <b>Print orientation:</b> the outer face on the bed (the flange down), the
/// body on top. No overhang, so no support. Bed fit is not checked here: a
/// plate for a Pi is on the order of a hundred millimetres each way, against
/// the 350 x 350 mm bed of the Creality K2 Plus (OBCSlicer,
/// <c>docs/specs/FIELD-SPEC.md</c>).
/// </para>
///
/// <b>What this model does not check.</b>
/// <list type="bullet">
/// <item>That the board's holes are a rectangle of these pitches, or that the
/// board, its connectors and its cooler fit the body. The board's outline is
/// not an input.</item>
/// <item>That the frame screws reach their T-nuts. They pass through the flange
/// and the whole body, which is deeper than the panel is thick, so the
/// document's M5 x 8 screws are too short for this plate as drawn. No
/// counterbore is modelled.</item>
/// <item>That the frame screws can be reached once the board is on. Their heads
/// are on the outer face, under the board.</item>
/// <item>That the cable slot lets no light into the shroud, or that it suits
/// the cables. Their width and bend are not inputs.</item>
/// <item>That the flange covers the window's edge. The window's size is not an
/// input.</item>
/// </list>
///
/// <para>
/// Origin: X runs across the post, 0 on its centre line. Y runs along the
/// post, 0 at the body's middle. Z = 0 is the outer face, the one the board
/// stands off from; the body's inner face, on the post, is the top.
/// </para>
/// </summary>
public static class ScanBenchPiPlateModel
{
    public const string StrModelId = "scan-bench-pi-plate/0.1";

    /// <summary>Diameter of each frame screw's hole, mm.</summary>
    public static float FFrameHoleDiameterMm(ScanBenchPiPlateParams p) =>
        p.FrameScrewDiameterMm + 2 * p.HoleClearanceMm;

    /// <summary>Diameter of each standoff screw's hole, mm.</summary>
    public static float FStandoffHoleDiameterMm(ScanBenchPiPlateParams p) =>
        p.StandoffScrewDiameterMm + 2 * p.HoleClearanceMm;

    /// <summary>Overall X, mm: the body and the flange on both sides.</summary>
    public static float FOuterXMm(ScanBenchPiPlateParams p) => p.BodyWidthMm + 2 * p.FlangeWidthMm;

    /// <summary>Overall Y, mm.</summary>
    public static float FOuterYMm(ScanBenchPiPlateParams p) => p.BodyLengthMm + 2 * p.FlangeWidthMm;

    /// <summary>Overall Z, mm: the flange and the body on it.</summary>
    public static float FOuterZMm(ScanBenchPiPlateParams p) => p.FlangeThicknessMm + p.BodyDepthMm;

    /// <summary>The four standoff holes' centres, mm.</summary>
    public static Vector2[] AStandoffCentresMm(ScanBenchPiPlateParams p)
    {
        float fHx = p.BoardHolePitchXMm / 2f;
        float fHy = p.BoardHolePitchYMm / 2f;
        return
        [
            new Vector2(p.BoardOffsetXMm - fHx, p.BoardOffsetYMm - fHy),
            new Vector2(p.BoardOffsetXMm + fHx, p.BoardOffsetYMm - fHy),
            new Vector2(p.BoardOffsetXMm - fHx, p.BoardOffsetYMm + fHy),
            new Vector2(p.BoardOffsetXMm + fHx, p.BoardOffsetYMm + fHy),
        ];
    }

    /// <summary>Material between the cable slot and the nearest standoff hole, mm.</summary>
    public static float FSlotToStandoffMm(ScanBenchPiPlateParams p)
    {
        float fNearest = float.MaxValue;
        foreach (Vector2 vecAt in AStandoffCentresMm(p))
        {
            // Distance from a circle's centre to a rectangle, less the radius.
            float fDx = Math.Max(Math.Abs(vecAt.X - p.CableSlotCentreXMm) - p.CableSlotWidthMm / 2f, 0);
            float fDy = Math.Max(Math.Abs(vecAt.Y - p.CableSlotCentreYMm) - p.CableSlotLengthMm / 2f, 0);
            float fGap = MathF.Sqrt(fDx * fDx + fDy * fDy) - FStandoffHoleDiameterMm(p) / 2f;
            fNearest = Math.Min(fNearest, fGap);
        }
        return fNearest;
    }

    /// <summary>The thinnest piece of material left between an opening and the body's edge, mm.</summary>
    public static float FThinnestLandMm(ScanBenchPiPlateParams p)
    {
        float fHalfX = p.BodyWidthMm / 2f;
        float fHalfY = p.BodyLengthMm / 2f;
        float fFrameR = FFrameHoleDiameterMm(p) / 2f;
        float fStandoffR = FStandoffHoleDiameterMm(p) / 2f;

        float fLand = fHalfY - p.FrameScrewSpacingMm / 2f - fFrameR;
        foreach (Vector2 vecAt in AStandoffCentresMm(p))
        {
            fLand = Math.Min(fLand, fHalfX - Math.Abs(vecAt.X) - fStandoffR);
            fLand = Math.Min(fLand, fHalfY - Math.Abs(vecAt.Y) - fStandoffR);
        }
        fLand = Math.Min(fLand, fHalfX - Math.Abs(p.CableSlotCentreXMm) - p.CableSlotWidthMm / 2f);
        fLand = Math.Min(fLand, fHalfY - Math.Abs(p.CableSlotCentreYMm) - p.CableSlotLengthMm / 2f);
        return fLand;
    }

    /// <summary>
    /// Largest voxel size at which this model is meaningful, mm: the holes'
    /// clearance, or half the thinnest wall or land, or an eighth of the
    /// narrowest opening, whichever is smallest. The first two are the rule of
    /// <c>webcam-stand/0.1</c>; the third keeps the open-hole gate's probe
    /// resolved (<see cref="ScanBenchSolids.FMinVoxelsAcrossAHole"/>).
    /// </summary>
    public static float FResolutionFloorMm(ScanBenchPiPlateParams p)
    {
        float fThinnest = Math.Min(
            Math.Min(Math.Min(p.FlangeThicknessMm, p.FlangeWidthMm), p.BodyDepthMm),
            Math.Min(FThinnestLandMm(p), FSlotToStandoffMm(p)));
        float fNarrowest = Math.Min(
            Math.Min(FFrameHoleDiameterMm(p), FStandoffHoleDiameterMm(p)),
            Math.Min(p.CableSlotWidthMm, p.CableSlotLengthMm));
        return Math.Min(
            p.HoleClearanceMm,
            Math.Min(fThinnest / 2f, fNarrowest / ScanBenchSolids.FMinVoxelsAcrossAHole));
    }

    public static Voxels VoxBuild(Library oLib, ScanBenchPiPlateParams p, float fVoxelSizeMm)
    {
        ValidateParams(p);

        float fFloor = FResolutionFloorMm(p);
        if (fVoxelSizeMm > fFloor)
        {
            throw new ResolutionFloorException(
                $"{StrModelId}: voxel size {fVoxelSizeMm} mm exceeds the resolution floor "
                + $"{fFloor:F4} mm for holes with {p.HoleClearanceMm} mm clearance in a plate "
                + $"with a {p.FlangeThicknessMm} mm flange; refusing (ADR-0003).");
        }

        float fHalfX = FOuterXMm(p) / 2f;
        float fHalfY = FOuterYMm(p) / 2f;
        float fBodyX = p.BodyWidthMm / 2f;
        float fBodyY = p.BodyLengthMm / 2f;
        float fTop = FOuterZMm(p);
        float fOver = ScanBenchSolids.FOverMm(fVoxelSizeMm);

        // Bounding solid, then cut. Subtraction only, as every model here does.
        Voxels voxPlate = ScanBenchSolids.VoxBox(
            oLib, new Vector3(-fHalfX, -fHalfY, 0), new Vector3(fHalfX, fHalfY, fTop));

        // Above the flange, everything round the body comes off.
        float fZ0 = p.FlangeThicknessMm;
        float fZ1 = fTop + fOver;
        voxPlate -= ScanBenchSolids.VoxBox(
            oLib, new Vector3(-fHalfX - fOver, -fHalfY - fOver, fZ0), new Vector3(-fBodyX, fHalfY + fOver, fZ1));
        voxPlate -= ScanBenchSolids.VoxBox(
            oLib, new Vector3(fBodyX, -fHalfY - fOver, fZ0), new Vector3(fHalfX + fOver, fHalfY + fOver, fZ1));
        voxPlate -= ScanBenchSolids.VoxBox(
            oLib, new Vector3(-fHalfX - fOver, -fHalfY - fOver, fZ0), new Vector3(fHalfX + fOver, -fBodyY, fZ1));
        voxPlate -= ScanBenchSolids.VoxBox(
            oLib, new Vector3(-fHalfX - fOver, fBodyY, fZ0), new Vector3(fHalfX + fOver, fHalfY + fOver, fZ1));

        foreach ((Vector2 vecAt, float fDiameter, string _) in AHoles(p))
        {
            voxPlate -= ScanBenchSolids.VoxBore(
                oLib, new Vector3(vecAt, 0), new Vector3(vecAt, fTop), fDiameter / 2f, fOver);
        }

        voxPlate -= ScanBenchSolids.VoxBox(
            oLib,
            new Vector3(
                p.CableSlotCentreXMm - p.CableSlotWidthMm / 2f,
                p.CableSlotCentreYMm - p.CableSlotLengthMm / 2f,
                -fOver),
            new Vector3(
                p.CableSlotCentreXMm + p.CableSlotWidthMm / 2f,
                p.CableSlotCentreYMm + p.CableSlotLengthMm / 2f,
                fTop + fOver));

        return voxPlate;
    }

    /// <summary>The six round holes: where each is, how wide, and what it is for.</summary>
    private static List<(Vector2 vecAt, float fDiameter, string strWhat)> AHoles(ScanBenchPiPlateParams p)
    {
        float fHalfSpacing = p.FrameScrewSpacingMm / 2f;
        List<(Vector2, float, string)> aHoles =
        [
            (new Vector2(0, -fHalfSpacing), FFrameHoleDiameterMm(p), "a frame screw hole"),
            (new Vector2(0, fHalfSpacing), FFrameHoleDiameterMm(p), "a frame screw hole"),
        ];
        foreach (Vector2 vecAt in AStandoffCentresMm(p))
            aHoles.Add((vecAt, FStandoffHoleDiameterMm(p), "a standoff screw hole"));
        return aHoles;
    }

    private static void ValidateParams(ScanBenchPiPlateParams p)
    {
        // `!(x > 0)` and not `x <= 0`, so that NaN is refused too.
        if (!(p.ProfileWidthMm > 0) || !(p.FrameScrewDiameterMm > 0) || !(p.FrameScrewSpacingMm > 0)
            || !(p.BodyWidthMm > 0) || !(p.BodyLengthMm > 0) || !(p.BodyDepthMm > 0)
            || !(p.FlangeWidthMm > 0) || !(p.FlangeThicknessMm > 0))
        {
            throw new ArgumentException(
                $"{StrModelId}: profile width, the frame screws' diameter and spacing, the "
                + "body's width, length and depth, and the flange's width and thickness must be > 0.");
        }
        if (!(p.HoleClearanceMm > 0))
        {
            throw new ArgumentException(
                $"{StrModelId}: holeClearanceMm must be > 0. A hole exactly the screw's size is "
                + "a press fit, which this model does not claim to make.");
        }
        if (!(p.BoardHolePitchXMm > 0) || !(p.BoardHolePitchYMm > 0) || !(p.StandoffScrewDiameterMm > 0)
            || !float.IsFinite(p.BoardOffsetXMm) || !float.IsFinite(p.BoardOffsetYMm))
        {
            throw new ArgumentException(
                $"{StrModelId}: the board's hole pitches and its standoff screws' diameter must "
                + "be > 0 and its offsets numbers. They are measurements of the board; none has a default.");
        }
        if (!(p.CableSlotWidthMm > 0) || !(p.CableSlotLengthMm > 0)
            || !float.IsFinite(p.CableSlotCentreXMm) || !float.IsFinite(p.CableSlotCentreYMm))
        {
            throw new ArgumentException(
                $"{StrModelId}: the cable slot's width and length must be > 0 and its centre numbers.");
        }

        float fFrameHole = FFrameHoleDiameterMm(p);
        float fStandoffHole = FStandoffHoleDiameterMm(p);
        float fStrip = p.ProfileWidthMm / 2f;

        if (fFrameHole >= p.ProfileWidthMm)
        {
            throw new ArgumentException(
                $"{StrModelId}: the frame screws' holes, {fFrameHole} mm, are not narrower than "
                + $"the post's face, {p.ProfileWidthMm} mm.");
        }
        if (p.FrameScrewSpacingMm <= fFrameHole)
        {
            throw new ArgumentException(
                $"{StrModelId}: the frame screws are {p.FrameScrewSpacingMm} mm apart and their "
                + $"holes are {fFrameHole} mm wide. The two holes would run together.");
        }
        if (p.BoardHolePitchXMm <= fStandoffHole || p.BoardHolePitchYMm <= fStandoffHole)
        {
            throw new ArgumentException(
                $"{StrModelId}: the board's holes are {p.BoardHolePitchXMm} x {p.BoardHolePitchYMm} mm "
                + $"apart and the plate's are {fStandoffHole} mm wide. They would run together.");
        }

        // A standoff's screw goes in from the body's inner face. Under the post
        // there is no way to it, and the post's slot is no seat for its head.
        foreach (Vector2 vecAt in AStandoffCentresMm(p))
        {
            if (Math.Abs(vecAt.X) - fStandoffHole / 2f < fStrip)
            {
                throw new ArgumentException(
                    $"{StrModelId}: the standoff hole at X = {vecAt.X} mm lies under the post, "
                    + $"which covers X from {-fStrip} to {fStrip} mm. Its screw could not be fitted.");
            }
        }

        // The cables come round the post's side, so their slot is beside it.
        if (Math.Abs(p.CableSlotCentreXMm) - p.CableSlotWidthMm / 2f < fStrip)
        {
            throw new ArgumentException(
                $"{StrModelId}: the cable slot, centred at X = {p.CableSlotCentreXMm} mm and "
                + $"{p.CableSlotWidthMm} mm wide, lies under the post, which covers X from "
                + $"{-fStrip} to {fStrip} mm.");
        }

        if (!(FThinnestLandMm(p) > 0))
        {
            throw new ArgumentException(
                $"{StrModelId}: an opening breaks out of the body's edge. The body is "
                + $"{p.BodyWidthMm} x {p.BodyLengthMm} mm; the frame holes, the four standoff "
                + "holes and the cable slot must all lie inside it.");
        }
        if (!(FSlotToStandoffMm(p) > 0))
        {
            throw new ArgumentException(
                $"{StrModelId}: the cable slot runs into a standoff hole.");
        }
    }

    /// <summary>
    /// Validation gate: the envelope, all six round holes open from face to
    /// face, and the cable slot open.
    /// </summary>
    public static void Validate(
        Library oLib, Voxels voxResult, ScanBenchPiPlateParams p, float fVoxelSizeMm)
    {
        ScanBenchSolids.RequireEnvelope(
            StrModelId, voxResult, FOuterXMm(p), FOuterYMm(p), FOuterZMm(p), fVoxelSizeMm);

        foreach ((Vector2 vecAt, float fDiameter, string strWhat) in AHoles(p))
        {
            ScanBenchSolids.RequireOpenBore(
                StrModelId, oLib, voxResult,
                new Vector3(vecAt, 0), new Vector3(vecAt, FOuterZMm(p)),
                fDiameter / 2f, fVoxelSizeMm, strWhat);
        }

        ScanBenchSolids.RequireOpenBox(
            StrModelId, oLib, voxResult,
            new Vector3(
                p.CableSlotCentreXMm - p.CableSlotWidthMm / 4f,
                p.CableSlotCentreYMm - p.CableSlotLengthMm / 4f,
                0),
            new Vector3(
                p.CableSlotCentreXMm + p.CableSlotWidthMm / 4f,
                p.CableSlotCentreYMm + p.CableSlotLengthMm / 4f,
                FOuterZMm(p)),
            "the cable slot");
    }
}
