using System.Numerics;
using OpenDesignCore.Data;
using PicoGK;

namespace OpenDesignCore.Models;

/// <summary>
/// The figures for a plate a sensor or display module is screwed to, mm
/// (ADR-0004), with the module's outline and holes from the parts registry
/// (ADR-0028).
///
/// <para>
/// <b>There is no default set.</b> The board comes from the registry. Every
/// other figure is the caller's: a plate's thickness and a post's height are
/// choices, and a bore's clearance is a property of the printer.
/// </para>
/// </summary>
public sealed record ModulePlateParams
{
    /// <summary>
    /// The board, as <see cref="PartsRegistry.OLoadPcbOutline"/> read it. Its
    /// holes place the posts.
    /// </summary>
    public required PcbOutline Board { get; init; }

    /// <summary>Thickness of the plate, mm.</summary>
    public required float PlateThicknessMm { get; init; }

    /// <summary>Plate beyond the board's outline on each side, mm. Zero gives a plate the board's own size.</summary>
    public required float MarginMm { get; init; }

    /// <summary>Height of each post above the plate's top face, mm: the gap under the board.</summary>
    public required float PostHeightMm { get; init; }

    /// <summary>Outside diameter of each post, mm.</summary>
    public required float PostDiameterMm { get; init; }

    /// <summary>Nominal diameter of the screws, mm. M2.5 is 2.5.</summary>
    public required float ScrewDiameterMm { get; init; }

    /// <summary>
    /// Gap between the screw and the bore's wall, mm per side. From a fit
    /// record for the printer and material, not from this model.
    /// </summary>
    public required float HoleClearanceMm { get; init; }
}

/// <summary>
/// A flat plate with one post under each mounting hole the registry lists for
/// a module, and a bore through each post and the plate. The screw goes in from
/// above, through the board and the post, and a nut under the plate holds it.
///
/// <para>
/// <b>Print orientation:</b> plate on the bed, posts up. No overhang, so no
/// support. Bed fit is not checked here: the four modules the registry gives an
/// outline for are under 40 mm across.
/// </para>
///
/// <b>What this model does not check.</b>
/// <list type="bullet">
/// <item>The board's shape. The plate is the outline's bounding box plus the
/// margin; a board's arcs and tabs are not modelled.</item>
/// <item>That the parts under the board clear the plate. The registry states no
/// component height (each record's <c>TODO(source): height</c>), so the post
/// height is the caller's.</item>
/// <item>The nut. There is no pocket for it, and nothing checks that two nuts
/// side by side under the plate have room.</item>
/// <item>That the screw passes the board's finished hole. The screw is checked
/// against the drill the board file states; plating narrows a plated hole by an
/// amount the record does not give.</item>
/// <item>That the screw is long enough for plate, post, board and nut.</item>
/// </list>
///
/// <para>Origin: the plate's minimum corner, its lower face at Z = 0. The
/// board's own origin sits at (margin, margin), its axes along the plate's.</para>
/// </summary>
public static class ModulePlateModel
{
    public const string StrModelId = "module-plate/0.1";

    /// <summary>Diameter of each bore, mm: the screw plus its clearance each side.</summary>
    public static float FBoreDiameterMm(ModulePlateParams p) =>
        p.ScrewDiameterMm + 2 * p.HoleClearanceMm;

    /// <summary>Wall of each post round its bore, mm.</summary>
    public static float FPostWallMm(ModulePlateParams p) =>
        (p.PostDiameterMm - FBoreDiameterMm(p)) / 2f;

    public static float FOuterXMm(ModulePlateParams p) => (float)p.Board.XMm + 2 * p.MarginMm;
    public static float FOuterYMm(ModulePlateParams p) => (float)p.Board.YMm + 2 * p.MarginMm;
    public static float FOuterZMm(ModulePlateParams p) => p.PlateThicknessMm + p.PostHeightMm;

    /// <summary>
    /// Centre of each post on the plate, mm, in the registry's order. The one
    /// place the registry's doubles become the kernel's floats.
    /// </summary>
    public static IReadOnlyList<Vector2> APostCentres(ModulePlateParams p) =>
        [.. p.Board.Holes.Select(h => new Vector2((float)h.XMm + p.MarginMm, (float)h.YMm + p.MarginMm))];

    /// <summary>
    /// Largest voxel size at which this model is meaningful, mm: the bore's
    /// clearance, or half the thinnest of plate, post height and post wall, or
    /// an eighth of the bore, whichever is smallest. The rule of
    /// <see cref="ScanBenchWasherModel"/>, with the post's two figures added.
    /// </summary>
    public static float FResolutionFloorMm(ModulePlateParams p) =>
        Math.Min(
            p.HoleClearanceMm,
            Math.Min(
                Math.Min(Math.Min(p.PlateThicknessMm, p.PostHeightMm), FPostWallMm(p)) / 2f,
                FBoreDiameterMm(p) / ScanBenchSolids.FMinVoxelsAcrossAHole));

    public static Voxels VoxBuild(Library oLib, ModulePlateParams p, float fVoxelSizeMm)
    {
        ValidateParams(p);

        float fFloor = FResolutionFloorMm(p);
        if (fVoxelSizeMm > fFloor)
        {
            throw new ResolutionFloorException(
                $"{StrModelId}: voxel size {fVoxelSizeMm} mm exceeds the resolution floor "
                + $"{fFloor:F4} mm for {FBoreDiameterMm(p)} mm bores with {p.HoleClearanceMm} mm "
                + $"clearance in posts {p.PostDiameterMm} mm across and {p.PostHeightMm} mm high "
                + $"on a plate {p.PlateThicknessMm} mm thick; refusing (ADR-0003).");
        }

        float fOver = ScanBenchSolids.FOverMm(fVoxelSizeMm);
        float fTop = FOuterZMm(p);
        IReadOnlyList<Vector2> aCentres = APostCentres(p);

        Voxels vox = ScanBenchSolids.VoxBox(
            oLib, Vector3.Zero, new Vector3(FOuterXMm(p), FOuterYMm(p), p.PlateThicknessMm));
        foreach (Vector2 c in aCentres)
            vox += ScanBenchSolids.VoxDiscZAt(oLib, c.X, c.Y, p.PostDiameterMm / 2f, 0, fTop);
        // Bores after every post, so a post that overlaps a neighbour cannot fill its bore.
        foreach (Vector2 c in aCentres)
        {
            vox -= ScanBenchSolids.VoxBore(
                oLib, new Vector3(c, 0), new Vector3(c, fTop), FBoreDiameterMm(p) / 2f, fOver);
        }
        return vox;
    }

    private static void ValidateParams(ModulePlateParams p)
    {
        ArgumentNullException.ThrowIfNull(p.Board);
        if (p.Board.Holes.Count == 0)
            throw new ArgumentException($"{StrModelId}: {p.Board.PartId} lists no holes; a plate with no posts holds nothing.");

        // `!(x > 0)` and not `x <= 0`, so that NaN is refused too.
        if (!(p.PlateThicknessMm > 0) || !(p.PostHeightMm > 0) || !(p.PostDiameterMm > 0)
            || !(p.ScrewDiameterMm > 0))
        {
            throw new ArgumentException(
                $"{StrModelId}: plate thickness, post height, post diameter and screw diameter must be > 0.");
        }
        if (!(p.MarginMm >= 0))
            throw new ArgumentException($"{StrModelId}: the margin (--margin-mm; marginMm over MCP) must be 0 or more.");
        if (!(p.HoleClearanceMm > 0))
        {
            throw new ArgumentException(
                $"{StrModelId}: the hole clearance (--hole-clearance-mm; holeClearanceMm over MCP) must be > 0. A bore exactly the screw's size is "
                + "a press fit, which this model does not claim to make.");
        }
        // The checks above refuse NaN and every infinity but +Infinity, which is
        // above 0; the command line's float parser accepts "Infinity".
        if (!float.IsFinite(p.PlateThicknessMm) || !float.IsFinite(p.MarginMm) || !float.IsFinite(p.PostHeightMm)
            || !float.IsFinite(p.PostDiameterMm) || !float.IsFinite(p.ScrewDiameterMm) || !float.IsFinite(p.HoleClearanceMm))
        {
            throw new ArgumentException($"{StrModelId}: every figure must be a finite number of millimetres.");
        }
        if (!(FPostWallMm(p) > 0))
        {
            throw new ArgumentException(
                $"{StrModelId}: the bore, {FBoreDiameterMm(p)} mm, is not narrower than the "
                + $"post, {p.PostDiameterMm} mm. Nothing would be left round it.");
        }

        foreach (PcbHole h in p.Board.Holes)
        {
            if (p.ScrewDiameterMm > h.DrillMm)
            {
                throw new ArgumentException(
                    $"{StrModelId}: a {p.ScrewDiameterMm} mm screw is wider than the {h.DrillMm} mm drill "
                    + $"of {p.Board.PartId}'s hole at ({h.XMm}, {h.YMm}); it would not pass the board.");
            }
            if (!(p.PostDiameterMm > h.DrillMm))
            {
                throw new ArgumentException(
                    $"{StrModelId}: a post {p.PostDiameterMm} mm across is no wider than the {h.DrillMm} mm "
                    + $"drill of {p.Board.PartId}'s hole at ({h.XMm}, {h.YMm}); the board would slide over it.");
            }
        }

        float fR = p.PostDiameterMm / 2f;
        foreach (Vector2 c in APostCentres(p))
        {
            if (c.X - fR < 0 || c.Y - fR < 0 || c.X + fR > FOuterXMm(p) || c.Y + fR > FOuterYMm(p))
            {
                throw new ArgumentException(
                    $"{StrModelId}: the post at ({c.X}, {c.Y}) on the plate, {p.PostDiameterMm} mm across, "
                    + "reaches past the plate's edge. Widen the margin or narrow the post.");
            }
        }
    }

    /// <summary>
    /// Validation gate: the envelope; each bore open from the plate's lower
    /// face to the post's top; and each post standing where its hole is, which
    /// the envelope cannot see.
    /// </summary>
    public static void Validate(
        Library oLib, Voxels voxResult, ModulePlateParams p, float fVoxelSizeMm)
    {
        ScanBenchSolids.RequireEnvelope(
            StrModelId, voxResult, FOuterXMm(p), FOuterYMm(p), FOuterZMm(p), fVoxelSizeMm);

        float fBoreR = FBoreDiameterMm(p) / 2f;
        float fWall = FPostWallMm(p);
        float fTop = FOuterZMm(p);
        // Above the plate, so only a post can fill it.
        float fZ0 = p.PlateThicknessMm + p.PostHeightMm * 0.25f;
        float fZ1 = p.PlateThicknessMm + p.PostHeightMm * 0.75f;
        foreach (Vector2 c in APostCentres(p))
        {
            string strAt = $"({c.X:F2}, {c.Y:F2})";
            ScanBenchSolids.RequireOpenBore(
                StrModelId, oLib, voxResult, new Vector3(c, 0), new Vector3(c, fTop),
                fBoreR, fVoxelSizeMm, $"the bore at {strAt}");
            // A probe in the middle half of the post's wall, on its +X side.
            ScanBenchSolids.RequireMaterialIn(
                StrModelId, oLib, voxResult,
                new Vector3(c.X + fBoreR + fWall * 0.25f, c.Y - fWall / 4f, fZ0),
                new Vector3(c.X + fBoreR + fWall * 0.75f, c.Y + fWall / 4f, fZ1),
                $"the post at {strAt}");
        }
    }
}
