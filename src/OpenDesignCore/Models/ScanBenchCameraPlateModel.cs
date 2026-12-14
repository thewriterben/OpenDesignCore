using System.Numerics;
using PicoGK;

namespace OpenDesignCore.Models;

/// <summary>Which way the camera plate's rib runs.</summary>
public enum ScanBenchRibAxis
{
    /// <summary>Parallel to the extrusion the plate is screwed to.</summary>
    AlongExtrusion,

    /// <summary>Across the extrusion, the way the plate's arm reaches.</summary>
    AcrossExtrusion,
}

/// <summary>
/// The scan bench's camera plate, mm (ADR-0004).
///
/// <para>
/// <b>There is no default set.</b> The design document (OBC Master,
/// <c>docs/electronics-design-studio/scan-bench.md</c>, section 5.5) could not
/// read the camera maker's drawing, and says the plate's dimensions "wait for
/// measurements of the parts in hand". So every figure is required. The rib's
/// three figures and its direction are measurements of the camera that will
/// hang on the print; a set typed here would be a camera nobody measured.
/// </para>
/// </summary>
public sealed record ScanBenchCameraPlateParams
{
    // ── The frame ──

    /// <summary>
    /// Width of the extrusion's face the plate lies on, mm. Section 5.2: every
    /// frame piece is 2020 profile, so 20. Its slot is on the face's centre
    /// line, which is where the two frame screws are put.
    /// </summary>
    public required float ProfileWidthMm { get; init; }

    /// <summary>Length of the plate along the extrusion, mm.</summary>
    public required float PlateLengthMm { get; init; }

    /// <summary>Thickness of the plate, mm.</summary>
    public required float PlateThicknessMm { get; init; }

    /// <summary>Nominal diameter of the two screws into the T-nuts, mm. M5 is 5.</summary>
    public required float FrameScrewDiameterMm { get; init; }

    /// <summary>Distance between the two frame screws' axes, along the extrusion, mm.</summary>
    public required float FrameScrewSpacingMm { get; init; }

    // ── The camera's screw ──

    /// <summary>
    /// Nominal diameter of the screw into the camera's tripod socket, mm. The
    /// document names a 1/4 inch, 20 threads to the inch screw: 6.35.
    /// </summary>
    public required float TripodScrewDiameterMm { get; init; }

    /// <summary>
    /// Diameter of that screw's head, mm. Measured on the screw in hand: the
    /// document has not chosen one. The head sits on the plate's back, beside
    /// the extrusion, so the reach has to clear it.
    /// </summary>
    public required float TripodHeadDiameterMm { get; init; }

    /// <summary>
    /// Gap between each screw and its hole's wall, mm per side. From a fit
    /// record for the printer and material, not from this model.
    /// </summary>
    public required float HoleClearanceMm { get; init; }

    // ── The arm ──

    /// <summary>
    /// The extrusion's edge to the tripod screw's axis, mm. The two plates of
    /// the bench differ in this figure alone.
    /// </summary>
    public required float ReachMm { get; init; }

    /// <summary>The tripod screw's axis to the arm's end, mm.</summary>
    public required float ArmEndMarginMm { get; init; }

    // ── The rib, measured on the real camera ──

    /// <summary>Which way the rib runs. Follows the flat it bears on. Measured.</summary>
    public required ScanBenchRibAxis RibAxis { get; init; }

    /// <summary>
    /// The tripod screw's axis to the rib's bearing face, mm, signed. Measured
    /// on the camera: the distance from its socket's axis to the flat of its
    /// lens mount. For a rib along the extrusion, positive is toward the arm's
    /// end. For a rib across it, positive is toward +Y. The rib's body lies on
    /// the side of that face away from the screw.
    /// </summary>
    public required float RibFaceOffsetMm { get; init; }

    /// <summary>Width of the rib, behind its bearing face, mm.</summary>
    public required float RibWidthMm { get; init; }

    /// <summary>How far the rib rises above the plate's camera face, mm.</summary>
    public required float RibHeightMm { get; init; }
}

/// <summary>
/// A printed plate that holds a camera by its tripod socket on a 2020 extrusion.
///
/// <para>
/// Section 5.5 of the design document: "A printed plate on one face of the
/// column, held by two M5 screws into T-nuts in that face's slot, so it slides
/// for height", the camera "held by one 1/4 inch, 20 threads to the inch screw
/// through the plate into the camera's tripod socket", and "a rib that a flat
/// of the camera's lens mount rests against" because one screw alone lets the
/// camera turn. The close-up camera "uses the same plate ... with a reach". One
/// model, run twice with a different <see cref="ScanBenchCameraPlateParams.ReachMm"/>.
/// </para>
///
/// <para>
/// <b>How the document was read.</b> It was written before anything was drawn,
/// and it does not say which way the arm points. Here the plate is one flat
/// slab. One strip of it lies on the extrusion's face and carries the two frame
/// screws. The rest, the arm, reaches sideways past the extrusion's edge and
/// carries the tripod screw, whose head is then on the plate's back, beside the
/// extrusion, where a driver reaches it. The camera sits on the other face. A
/// camera hung straight over the extrusion would trap that screw's head between
/// the plate and the extrusion. The document's "arm of about 35 to 45 mm" and
/// its "50 mm inboard of the post's inner face" are not the same length as
/// <see cref="ScanBenchCameraPlateParams.ReachMm"/>; the reach is set by the
/// caller from the camera in hand.
/// </para>
///
/// <para>
/// <b>Print orientation:</b> the back face on the bed (the face that lies on
/// the extrusion), the rib on top. No overhang, so no support. Bed fit is not
/// checked here: the plate is tens of millimetres each way against the
/// 350 x 350 mm bed of the Creality K2 Plus (OBCSlicer,
/// <c>docs/specs/FIELD-SPEC.md</c>).
/// </para>
///
/// <b>What this model does not check.</b>
/// <list type="bullet">
/// <item>That the rib's figures were measured, or that the socket's axis is at
/// a right angle to the lens's. The document asks for both to be taken from the
/// camera before the plate is drawn.</item>
/// <item>That the camera's body clears the two frame screws' heads, which stand
/// on the same face. The camera's outline is not an input.</item>
/// <item>That either screw is long enough. A frame screw passes through the
/// plate into a T-nut, and the tripod screw through the plate into the socket;
/// the document leaves the plate's thickness and both lengths unsettled.</item>
/// <item>Strength and droop of the arm. No load and no material are inputs.</item>
/// </list>
///
/// <para>
/// Origin: X runs across the extrusion, 0 at its edge under the plate and the
/// profile's width at the edge the arm leaves by. Y runs along the extrusion,
/// 0 at the tripod screw. Z = 0 is the plate's back face.
/// </para>
/// </summary>
public static class ScanBenchCameraPlateModel
{
    public const string StrModelId = "scan-bench-camera-plate/0.1";

    /// <summary>Diameter of each frame screw's hole, mm.</summary>
    public static float FFrameHoleDiameterMm(ScanBenchCameraPlateParams p) =>
        p.FrameScrewDiameterMm + 2 * p.HoleClearanceMm;

    /// <summary>Diameter of the tripod screw's hole, mm.</summary>
    public static float FTripodHoleDiameterMm(ScanBenchCameraPlateParams p) =>
        p.TripodScrewDiameterMm + 2 * p.HoleClearanceMm;

    /// <summary>X of the tripod screw's axis, mm.</summary>
    public static float FTripodXMm(ScanBenchCameraPlateParams p) => p.ProfileWidthMm + p.ReachMm;

    /// <summary>Overall X, mm: the strip on the extrusion plus the arm.</summary>
    public static float FOuterXMm(ScanBenchCameraPlateParams p) =>
        p.ProfileWidthMm + p.ReachMm + p.ArmEndMarginMm;

    /// <summary>Overall Y, mm.</summary>
    public static float FOuterYMm(ScanBenchCameraPlateParams p) => p.PlateLengthMm;

    /// <summary>Overall Z, mm: the plate and the rib on it.</summary>
    public static float FOuterZMm(ScanBenchCameraPlateParams p) => p.PlateThicknessMm + p.RibHeightMm;

    /// <summary>The thinnest piece of material left between a hole and an edge, mm.</summary>
    public static float FThinnestLandMm(ScanBenchCameraPlateParams p)
    {
        float fFrameR = FFrameHoleDiameterMm(p) / 2f;
        float fArmEnd = p.ArmEndMarginMm - FTripodHoleDiameterMm(p) / 2f;
        float fFrameSide = p.ProfileWidthMm / 2f - fFrameR;
        float fFrameEnd = (p.PlateLengthMm - p.FrameScrewSpacingMm) / 2f - fFrameR;
        float fTripodSide = (p.PlateLengthMm - FTripodHoleDiameterMm(p)) / 2f;
        return Math.Min(Math.Min(fArmEnd, fFrameSide), Math.Min(fFrameEnd, fTripodSide));
    }

    /// <summary>
    /// Largest voxel size at which this model is meaningful, mm: the holes'
    /// clearance, or half the thinnest wall or land, or an eighth of the
    /// smaller hole, whichever is smallest. The first two are the rule of
    /// <c>webcam-stand/0.1</c>; the third keeps the open-hole gate's probe
    /// resolved (<see cref="ScanBenchSolids.FMinVoxelsAcrossAHole"/>).
    /// </summary>
    public static float FResolutionFloorMm(ScanBenchCameraPlateParams p)
    {
        float fThinnest = Math.Min(
            Math.Min(p.PlateThicknessMm, p.RibWidthMm), FThinnestLandMm(p));
        float fSmallestHole = Math.Min(FFrameHoleDiameterMm(p), FTripodHoleDiameterMm(p));
        return Math.Min(
            p.HoleClearanceMm,
            Math.Min(fThinnest / 2f, fSmallestHole / ScanBenchSolids.FMinVoxelsAcrossAHole));
    }

    /// <summary>The rib's footprint on the plate's camera face: its low and high corners in X, Y.</summary>
    public static (Vector2 vecMin, Vector2 vecMax) ORibFootprintMm(ScanBenchCameraPlateParams p)
    {
        // The bearing face is RibFaceOffsetMm from the screw's axis, and the
        // body is on the far side of it.
        float fFace = p.RibFaceOffsetMm;
        float fBack = fFace + Math.Sign(fFace) * p.RibWidthMm;
        float fLow = Math.Min(fFace, fBack);
        float fHigh = Math.Max(fFace, fBack);

        return p.RibAxis == ScanBenchRibAxis.AlongExtrusion
            ? (new Vector2(FTripodXMm(p) + fLow, -p.PlateLengthMm / 2f),
               new Vector2(FTripodXMm(p) + fHigh, p.PlateLengthMm / 2f))
            : (new Vector2(p.ProfileWidthMm, fLow),
               new Vector2(FOuterXMm(p), fHigh));
    }

    public static Voxels VoxBuild(Library oLib, ScanBenchCameraPlateParams p, float fVoxelSizeMm)
    {
        ValidateParams(p);

        float fFloor = FResolutionFloorMm(p);
        if (fVoxelSizeMm > fFloor)
        {
            throw new ResolutionFloorException(
                $"{StrModelId}: voxel size {fVoxelSizeMm} mm exceeds the resolution floor "
                + $"{fFloor:F4} mm for holes with {p.HoleClearanceMm} mm clearance in a plate "
                + $"{p.PlateThicknessMm} mm thick with a {p.RibWidthMm} mm rib; refusing (ADR-0003).");
        }

        float fOuterX = FOuterXMm(p);
        float fHalfY = p.PlateLengthMm / 2f;
        float fTop = FOuterZMm(p);
        float fOver = ScanBenchSolids.FOverMm(fVoxelSizeMm);

        // Bounding solid, then cut. Subtraction only, as every model here does.
        Voxels voxPlate = ScanBenchSolids.VoxBox(
            oLib, new Vector3(0, -fHalfY, 0), new Vector3(fOuterX, fHalfY, fTop));

        // Above the plate's camera face, everything but the rib comes off: a
        // slab on each side of the rib's footprint that has any width.
        (Vector2 vecRibMin, Vector2 vecRibMax) = ORibFootprintMm(p);
        float fZ0 = p.PlateThicknessMm;
        float fZ1 = fTop + fOver;
        if (vecRibMin.X > 0)
        {
            voxPlate -= ScanBenchSolids.VoxBox(
                oLib, new Vector3(-fOver, -fHalfY - fOver, fZ0), new Vector3(vecRibMin.X, fHalfY + fOver, fZ1));
        }
        if (vecRibMax.X < fOuterX)
        {
            voxPlate -= ScanBenchSolids.VoxBox(
                oLib, new Vector3(vecRibMax.X, -fHalfY - fOver, fZ0), new Vector3(fOuterX + fOver, fHalfY + fOver, fZ1));
        }
        if (vecRibMin.Y > -fHalfY)
        {
            voxPlate -= ScanBenchSolids.VoxBox(
                oLib, new Vector3(-fOver, -fHalfY - fOver, fZ0), new Vector3(fOuterX + fOver, vecRibMin.Y, fZ1));
        }
        if (vecRibMax.Y < fHalfY)
        {
            voxPlate -= ScanBenchSolids.VoxBox(
                oLib, new Vector3(-fOver, vecRibMax.Y, fZ0), new Vector3(fOuterX + fOver, fHalfY + fOver, fZ1));
        }

        foreach ((Vector2 vecAt, float fDiameter, string _) in AHoles(p))
        {
            voxPlate -= ScanBenchSolids.VoxBore(
                oLib, new Vector3(vecAt, 0), new Vector3(vecAt, fTop), fDiameter / 2f, fOver);
        }

        return voxPlate;
    }

    /// <summary>The three holes: where each is, how wide, and what it is for.</summary>
    private static (Vector2 vecAt, float fDiameter, string strWhat)[] AHoles(ScanBenchCameraPlateParams p)
    {
        float fSlotX = p.ProfileWidthMm / 2f;
        float fHalfSpacing = p.FrameScrewSpacingMm / 2f;
        return
        [
            (new Vector2(fSlotX, -fHalfSpacing), FFrameHoleDiameterMm(p), "a frame screw hole"),
            (new Vector2(fSlotX, fHalfSpacing), FFrameHoleDiameterMm(p), "a frame screw hole"),
            (new Vector2(FTripodXMm(p), 0), FTripodHoleDiameterMm(p), "the tripod screw hole"),
        ];
    }

    private static void ValidateParams(ScanBenchCameraPlateParams p)
    {
        // `!(x > 0)` and not `x <= 0`, so that NaN is refused too.
        if (!(p.ProfileWidthMm > 0) || !(p.PlateLengthMm > 0) || !(p.PlateThicknessMm > 0)
            || !(p.FrameScrewDiameterMm > 0) || !(p.FrameScrewSpacingMm > 0)
            || !(p.TripodScrewDiameterMm > 0) || !(p.TripodHeadDiameterMm > 0)
            || !(p.ReachMm > 0) || !(p.ArmEndMarginMm > 0))
        {
            throw new ArgumentException(
                $"{StrModelId}: profile width, plate length and thickness, both screw diameters, "
                + "the tripod screw's head, the frame screws' spacing, the reach and the arm's "
                + "end margin must be > 0.");
        }
        if (!(p.HoleClearanceMm > 0))
        {
            throw new ArgumentException(
                $"{StrModelId}: HoleClearanceMm must be > 0. A hole exactly the screw's size is "
                + "a press fit, which this model does not claim to make.");
        }
        if (!(p.RibWidthMm > 0) || !(p.RibHeightMm > 0) || !float.IsFinite(p.RibFaceOffsetMm))
        {
            throw new ArgumentException(
                $"{StrModelId}: the rib's width and height must be > 0 and its offset a number. "
                + "They are measurements of the camera; none has a default.");
        }
        if (!Enum.IsDefined(p.RibAxis))
            throw new ArgumentException($"{StrModelId}: RibAxis {(int)p.RibAxis} is not a direction.");

        if (p.TripodHeadDiameterMm < p.TripodScrewDiameterMm)
        {
            throw new ArgumentException(
                $"{StrModelId}: the tripod screw's head, {p.TripodHeadDiameterMm} mm, is "
                + $"narrower than its thread, {p.TripodScrewDiameterMm} mm.");
        }

        // The head sits on the plate's back, in the plane of the extrusion's
        // face. If the reach is shorter than the head's radius the head lands
        // on the extrusion and the plate cannot lie flat.
        if (p.ReachMm < p.TripodHeadDiameterMm / 2f)
        {
            throw new ArgumentException(
                $"{StrModelId}: ReachMm {p.ReachMm} mm is less than half the tripod screw's "
                + $"head, {p.TripodHeadDiameterMm / 2f} mm. The head would land on the extrusion.");
        }

        if (p.FrameScrewSpacingMm <= FFrameHoleDiameterMm(p))
        {
            throw new ArgumentException(
                $"{StrModelId}: the frame screws are {p.FrameScrewSpacingMm} mm apart and their "
                + $"holes are {FFrameHoleDiameterMm(p)} mm wide. The two holes would run together.");
        }
        if (!(FThinnestLandMm(p) > 0))
        {
            throw new ArgumentException(
                $"{StrModelId}: a hole breaks out of the plate's edge. The frame holes "
                + $"({FFrameHoleDiameterMm(p)} mm) need the profile's {p.ProfileWidthMm} mm face "
                + $"and the plate's {p.PlateLengthMm} mm length round them, and the tripod hole "
                + $"({FTripodHoleDiameterMm(p)} mm) needs the arm's {p.ArmEndMarginMm} mm end margin.");
        }

        // The rib must not cover the hole it stands beside...
        if (Math.Abs(p.RibFaceOffsetMm) < FTripodHoleDiameterMm(p) / 2f)
        {
            throw new ArgumentException(
                $"{StrModelId}: the rib's face is {Math.Abs(p.RibFaceOffsetMm)} mm from the "
                + $"tripod screw's axis, inside its {FTripodHoleDiameterMm(p)} mm hole.");
        }

        // ...and must stand on the arm, clear of the strip with the frame
        // screws on it, and within the plate.
        (Vector2 vecRibMin, Vector2 vecRibMax) = ORibFootprintMm(p);
        if (vecRibMin.X < p.ProfileWidthMm || vecRibMax.X > FOuterXMm(p)
            || vecRibMin.Y < -p.PlateLengthMm / 2f || vecRibMax.Y > p.PlateLengthMm / 2f)
        {
            throw new ArgumentException(
                $"{StrModelId}: the rib, from ({vecRibMin.X}, {vecRibMin.Y}) to "
                + $"({vecRibMax.X}, {vecRibMax.Y}) mm, does not lie on the arm, which runs from "
                + $"X = {p.ProfileWidthMm} to {FOuterXMm(p)} mm and Y = {-p.PlateLengthMm / 2f} "
                + $"to {p.PlateLengthMm / 2f} mm.");
        }
    }

    /// <summary>Validation gate: the envelope, and all three holes open from face to face.</summary>
    public static void Validate(
        Library oLib, Voxels voxResult, ScanBenchCameraPlateParams p, float fVoxelSizeMm)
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
    }
}
