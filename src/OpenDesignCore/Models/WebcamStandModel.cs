using System.Numerics;
using PicoGK;

namespace OpenDesignCore.Models;

/// <summary>
/// A webcam's monitor clip and the stand it closes on, mm (ADR-0004).
///
/// <para>
/// <b>There is no default set.</b> <see cref="CameraMountParams.ODefault"/>
/// holds one board's measurements because that fixture was built for one
/// board. Webcams differ, so every figure here is required and the four clip
/// figures are measurements of the webcam that will sit on the print. A set of
/// numbers typed here would be a webcam nobody measured.
/// </para>
/// </summary>
public sealed record WebcamStandParams
{
    // ── The webcam's clip, measured on the real webcam ──

    /// <summary>Width of the clip where it sits on a screen's top edge, mm. Measured.</summary>
    public required float ClipWidthMm { get; init; }

    /// <summary>Thinnest edge the clip closes on and still holds, mm. Measured.</summary>
    public required float ClipMinGripMm { get; init; }

    /// <summary>Thickest edge the clip opens to, mm. Measured.</summary>
    public required float ClipMaxGripMm { get; init; }

    /// <summary>
    /// How far the clip's front lip reaches down the front face of the edge it
    /// sits on, mm. Measured. The rail's front face is flat for at least this
    /// far below the rail's top, so the lip meets nothing but the rail.
    /// </summary>
    public required float ClipFrontLipDepthMm { get; init; }

    // ── The fit ──

    /// <summary>
    /// Gap between the clip and each cheek, mm per side. An input of its own:
    /// what gap a printer leaves is a property of that printer, material and
    /// orientation, and comes from a fit record, not from this model.
    /// </summary>
    public required float GripClearanceMm { get; init; }

    // ── The stand's own figures ──

    /// <summary>
    /// Thickness of the rail the clip closes on, mm: the mast's thickness. Must
    /// lie inside the clip's measured grip range.
    /// </summary>
    public required float RailThicknessMm { get; init; }

    /// <summary>The surface the stand rests on to the rail's top, mm. Where the clip sits.</summary>
    public required float RailHeightMm { get; init; }

    /// <summary>Width of each cheek beside the clip, mm.</summary>
    public required float CheekWidthMm { get; init; }

    /// <summary>How far each cheek rises above the rail's top, mm.</summary>
    public required float CheekHeightMm { get; init; }

    /// <summary>Base plate thickness, mm.</summary>
    public required float BaseThicknessMm { get; init; }

    /// <summary>Base plate width, mm. At least the mast's width.</summary>
    public required float BaseWidthMm { get; init; }

    /// <summary>Rail front face to the base's front edge, mm. The lens side.</summary>
    public required float BaseFrontMm { get; init; }

    /// <summary>Rail back face to the base's back edge, mm.</summary>
    public required float BaseBackMm { get; init; }
}

/// <summary>
/// A printed stand that a webcam's own monitor clip closes on.
///
/// <para>
/// A base plate, a vertical mast, and a notch in the mast's top. The floor of
/// the notch is the rail: a mock screen edge of a chosen thickness, which the
/// clip grips as it would a monitor. The material left either side of the
/// notch is two cheeks that keep the clip from sliding along the rail.
/// </para>
///
/// <para>
/// <b>What holds the webcam is its own clip.</b> The stand grips nothing by a
/// printed slip fit, so the webcam keeps its tilt and no measurement of its
/// body is taken. The one fit this part has is the notch: the clip's width
/// plus <see cref="WebcamStandParams.GripClearanceMm"/> each side.
/// </para>
///
/// <para>
/// <b>Why the clip and not the body.</b> <c>camera-mount/0.1</c> gripped a
/// board by its measured outline and would not accept it, because the surface
/// inside that outline carried connectors nobody had captured
/// (<see cref="CameraMountModel"/>'s remarks). A webcam's body has a cable, a
/// hinge and a clip on it, and a few lengths do not describe that surface. A
/// clip is made to close on a plain edge, and a plain edge is what this is.
/// Chosen by the user on 2026-12-13, over gripping the body or a tripod thread.
/// </para>
///
/// <b>What this model does not check.</b>
/// <list type="bullet">
/// <item>That the stand stays upright. The webcam's mass and how far it hangs
/// forward are not inputs.</item>
/// <item>The clip's rear foot. The mast's back face is flat down to the base,
/// so the foot has the whole mast to rest on, and no reach was measured to
/// check against.</item>
/// <item>That the four clip figures were measured. They are recorded as given.</item>
/// </list>
///
/// <para>
/// Origin: base bottom at Z = 0, centred in X, with Y = 0 at the rail's front
/// face and the lens looking toward -Y, as <c>camera-mount/0.3</c> has it.
/// </para>
/// </summary>
public static class WebcamStandModel
{
    public const string StrModelId = "webcam-stand/0.1";

    /// <summary>
    /// Largest voxel size at which this model is meaningful, mm: the grip
    /// clearance, or half the thinnest wall if that is smaller. The same rule
    /// as <c>scan-cradle/0.1</c>, chosen by Benji on 2026-12-13 from the
    /// measurements below.
    ///
    /// <para>
    /// The clearance is in the rule because the notch is the part's one
    /// printed fit, and the bounding-box gate in <see cref="Validate"/> cannot
    /// guard it. Measured 2026-12-13 on the test values (clip 30.00, clearance
    /// 0.50, notch 31.00 nominal) with this check lifted: the notch came out
    /// 31.07 mm wide at a 0.5 mm voxel, 32.14 at 1.5 mm and 35.00 at 3.0 mm,
    /// and the gate passed all three. It first refused at 4.0 mm. At every
    /// voxel size this rule allows (0.1 to 0.5 mm, and 0.1 to 0.2 mm for a
    /// 0.20 clearance) the notch was within 0.11 mm of nominal.
    /// </para>
    /// </summary>
    public static float FResolutionFloorMm(WebcamStandParams p) =>
        Math.Min(
            p.GripClearanceMm,
            Math.Min(p.CheekWidthMm, Math.Min(p.RailThicknessMm, p.BaseThicknessMm)) / 2f);

    /// <summary>Width of the notch the clip sits in, mm: the clip plus its clearance each side.</summary>
    public static float FNotchWidthMm(WebcamStandParams p) =>
        p.ClipWidthMm + 2 * p.GripClearanceMm;

    /// <summary>Width of the mast, mm: the notch plus a cheek each side.</summary>
    public static float FMastWidthMm(WebcamStandParams p) =>
        FNotchWidthMm(p) + 2 * p.CheekWidthMm;

    /// <summary>Overall X, mm.</summary>
    public static float FOuterXMm(WebcamStandParams p) => p.BaseWidthMm;

    /// <summary>Overall Y, mm.</summary>
    public static float FOuterYMm(WebcamStandParams p) =>
        p.BaseFrontMm + p.RailThicknessMm + p.BaseBackMm;

    /// <summary>Overall Z, mm.</summary>
    public static float FOuterZMm(WebcamStandParams p) =>
        p.RailHeightMm + p.CheekHeightMm;

    public static Voxels VoxBuild(Library oLib, WebcamStandParams p, float fVoxelSizeMm)
    {
        ValidateParams(p);

        float fFloor = FResolutionFloorMm(p);
        if (fVoxelSizeMm > fFloor)
        {
            throw new ResolutionFloorException(
                $"{StrModelId}: voxel size {fVoxelSizeMm} mm exceeds the resolution floor "
                + $"{fFloor:F4} mm for a {p.GripClearanceMm} mm clearance each side of a "
                + $"{p.ClipWidthMm} mm clip. A coarser voxel cannot place the cheeks' faces "
                + "to within the gap they are there to leave; refusing (ADR-0003).");
        }

        float fOuterX = FOuterXMm(p);
        float fOuterY = FOuterYMm(p);
        float fOuterZ = FOuterZMm(p);
        float fMastX = FMastWidthMm(p);
        float fOver = 2 * fVoxelSizeMm + 1.0f;

        // Y = 0 is the rail's front face; the base runs from -BaseFront to
        // +RailThickness+BaseBack.
        float fYFront = -p.BaseFrontMm;
        float fYBack = p.RailThicknessMm + p.BaseBackMm;
        float fAboveBaseZ = fOuterZ - p.BaseThicknessMm + fOver;

        // Bounding solid, then cut. Subtraction only, as every model here does.
        Voxels voxStand = new(Utils.mshCreateCube(
            oLib,
            new Vector3(fOuterX, fOuterY, fOuterZ),
            new Vector3(0, (fYFront + fYBack) / 2f, fOuterZ / 2)));

        // Above the base, in front of the rail: open, so the lens looks out
        // and the clip's front lip meets nothing.
        float fFrontY = p.BaseFrontMm + fOver;
        voxStand -= VoxCut(oLib,
            fOuterX + 2 * fOver, fFrontY, fAboveBaseZ,
            0, -fFrontY / 2f, p.BaseThicknessMm);

        // Above the base, behind the rail: open.
        float fBackY = p.BaseBackMm + fOver;
        voxStand -= VoxCut(oLib,
            fOuterX + 2 * fOver, fBackY, fAboveBaseZ,
            0, p.RailThicknessMm + fBackY / 2f, p.BaseThicknessMm);

        // Above the base, either side of the mast, where the base is wider
        // than the mast. The front and back cuts have already removed what
        // these overshoot into.
        float fSideX = (fOuterX - fMastX) / 2f;
        if (fSideX > 0)
        {
            float fCutX = fSideX + fOver;
            float fCutCx = fMastX / 2f + fCutX / 2f;
            float fCutY = p.RailThicknessMm + 2 * fOver;
            voxStand -= VoxCut(oLib,
                fCutX, fCutY, fAboveBaseZ, fCutCx, p.RailThicknessMm / 2f, p.BaseThicknessMm);
            voxStand -= VoxCut(oLib,
                fCutX, fCutY, fAboveBaseZ, -fCutCx, p.RailThicknessMm / 2f, p.BaseThicknessMm);
        }

        // The notch: through the mast front to back, from the rail's top up.
        // Its floor is the rail the clip closes on, and what it leaves either
        // side is the two cheeks.
        voxStand -= VoxCut(oLib,
            FNotchWidthMm(p), p.RailThicknessMm + 2 * fOver, p.CheekHeightMm + fOver,
            0, p.RailThicknessMm / 2f, p.RailHeightMm);

        return voxStand;
    }

    private static Voxels VoxCut(
        Library oLib,
        float fSizeX, float fSizeY, float fSizeZ,
        float fCx, float fCy, float fZBottom)
        => new(Utils.mshCreateCube(
            oLib,
            new Vector3(fSizeX, fSizeY, fSizeZ),
            new Vector3(fCx, fCy, fZBottom + fSizeZ / 2f)));

    private static void ValidateParams(WebcamStandParams p)
    {
        // `!(x > 0)` and not `x <= 0`, so that NaN is refused too.
        if (!(p.ClipWidthMm > 0) || !(p.ClipMinGripMm > 0) || !(p.ClipMaxGripMm > 0)
            || !(p.ClipFrontLipDepthMm > 0))
        {
            throw new ArgumentException(
                $"{StrModelId}: the clip's width, grip range and front lip depth must be > 0. "
                + "They are measurements of the webcam; none has a default.");
        }
        if (!(p.GripClearanceMm > 0))
        {
            throw new ArgumentException(
                $"{StrModelId}: gripClearanceMm must be > 0. A notch exactly as wide as the "
                + "clip is a press fit, which this model does not claim to make.");
        }
        if (!(p.RailThicknessMm > 0) || !(p.RailHeightMm > 0) || !(p.CheekWidthMm > 0)
            || !(p.CheekHeightMm > 0) || !(p.BaseThicknessMm > 0) || !(p.BaseWidthMm > 0))
        {
            throw new ArgumentException(
                $"{StrModelId}: rail thickness and height, cheek width and height, and base "
                + "thickness and width must be > 0.");
        }
        if (!(p.BaseFrontMm >= 0) || !(p.BaseBackMm >= 0))
            throw new ArgumentException($"{StrModelId}: baseFrontMm and baseBackMm must be >= 0.");

        if (p.ClipMinGripMm > p.ClipMaxGripMm)
        {
            throw new ArgumentException(
                $"{StrModelId}: the clip's thinnest grip {p.ClipMinGripMm} mm is greater than "
                + $"its thickest {p.ClipMaxGripMm} mm.");
        }

        // The rail is what the clip closes on, so it has to be an edge the
        // clip can hold.
        if (p.RailThicknessMm < p.ClipMinGripMm || p.RailThicknessMm > p.ClipMaxGripMm)
        {
            throw new ArgumentException(
                $"{StrModelId}: railThicknessMm {p.RailThicknessMm} mm is outside the clip's "
                + $"measured grip range, {p.ClipMinGripMm} to {p.ClipMaxGripMm} mm. The clip "
                + "would not hold on it, or would not open over it.");
        }

        // The front lip hangs down the rail's front face; it must not reach the base.
        if (p.RailHeightMm - p.BaseThicknessMm <= p.ClipFrontLipDepthMm)
        {
            throw new ArgumentException(
                $"{StrModelId}: the rail's top is {p.RailHeightMm - p.BaseThicknessMm} mm above "
                + $"the base, which does not clear the clip's {p.ClipFrontLipDepthMm} mm front "
                + "lip. The lip would land on the base before the clip seated on the rail.");
        }

        if (p.BaseWidthMm < FMastWidthMm(p))
        {
            throw new ArgumentException(
                $"{StrModelId}: baseWidthMm {p.BaseWidthMm} mm is narrower than the mast, "
                + $"{FMastWidthMm(p)} mm (clip + 2 clearances + 2 cheeks).");
        }
    }

    /// <summary>
    /// Validation gate: emptiness and dimensional sanity against the analytic
    /// envelope, within a 2-voxel band, matching every other model here.
    /// </summary>
    public static void Validate(Voxels voxResult, WebcamStandParams p, float fVoxelSizeMm)
    {
        if (voxResult.bIsEmpty())
            throw new GeometryValidationException($"{StrModelId}: result voxel field is empty.");

        float fOuterX = FOuterXMm(p);
        float fOuterY = FOuterYMm(p);
        float fOuterZ = FOuterZMm(p);

        BBox3 oBox = voxResult.oCalculateBoundingBox();
        Vector3 vecSize = oBox.vecSize();
        float fTol = 2 * fVoxelSizeMm;

        if (Math.Abs(vecSize.X - fOuterX) > fTol
            || Math.Abs(vecSize.Y - fOuterY) > fTol
            || Math.Abs(vecSize.Z - fOuterZ) > fTol)
        {
            throw new GeometryValidationException(
                $"{StrModelId}: bounding box {vecSize.X:F2} x {vecSize.Y:F2} x {vecSize.Z:F2} mm "
                + $"deviates from expected {fOuterX:F2} x {fOuterY:F2} x {fOuterZ:F2} mm "
                + $"by more than {fTol:F2} mm (2 voxels).");
        }
    }
}
