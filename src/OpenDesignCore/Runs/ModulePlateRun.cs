using System.Globalization;
using OpenDesignCore.Data;
using OpenDesignCore.Models;
using PicoGK;

namespace OpenDesignCore.Runs;

/// <summary>
/// Produces a module plate (ADR-0028): <see cref="ModulePlateModel"/> drawn
/// round one board's <c>attributes.pcb_outline</c> from the parts registry.
///
/// <para>
/// The board's figures are recorded as the registry gave them, with the file's
/// SHA-256 and the registry's commit, so the sidecar says which bytes the posts
/// were placed from. The caller's figures are recorded as given; nothing here
/// knows where they came from, and the caveats say so.
/// </para>
/// </summary>
public static class ModulePlateRun
{
    public static ScanBenchRunResult Execute(
        ModulePlateParams oParams,
        float fVoxelSizeMm,
        string strArtifactsDir,
        string strLedgerPath,
        string strCommit)
    {
        ArgumentNullException.ThrowIfNull(oParams.Board);
        PcbOutline oBoard = oParams.Board;

        Dictionary<string, object?> oInputs = new()
        {
            ["part_id"] = oBoard.PartId,
            ["plate_thickness_mm"] = ScanBenchRun.StrMm(oParams.PlateThicknessMm),
            ["margin_mm"] = ScanBenchRun.StrMm(oParams.MarginMm),
            ["post_height_mm"] = ScanBenchRun.StrMm(oParams.PostHeightMm),
            ["post_diameter_mm"] = ScanBenchRun.StrMm(oParams.PostDiameterMm),
            ["screw_diameter_mm"] = ScanBenchRun.StrMm(oParams.ScrewDiameterMm),
            ["hole_clearance_mm"] = ScanBenchRun.StrMm(oParams.HoleClearanceMm),
            ["pcb_outline"] = new Dictionary<string, object?>
            {
                ["frame"] = PartsRegistry.StrPcbOutlineFrame,
                ["x_mm"] = StrRead(oBoard.XMm),
                ["y_mm"] = StrRead(oBoard.YMm),
                ["holes"] = oBoard.Holes.Select(h => (object?)new Dictionary<string, object?>
                {
                    ["x_mm"] = StrRead(h.XMm),
                    ["y_mm"] = StrRead(h.YMm),
                    ["drill_mm"] = StrRead(h.DrillMm),
                    ["plated"] = h.Plated,
                }).ToList(),
                ["source"] = new Dictionary<string, object?>
                {
                    ["citation"] = oBoard.Citation,
                    ["url"] = oBoard.Url,
                    ["retrieved"] = oBoard.Retrieved,
                    ["note"] = oBoard.Note,
                },
                ["registry_file_sha256"] = oBoard.FileSha256,
                ["registry_commit"] = oBoard.RegistryCommit,
            },
        };
        Dictionary<string, object?> oDerived = new()
        {
            ["bore_diameter_mm"] = ScanBenchRun.StrMm(ModulePlateModel.FBoreDiameterMm(oParams)),
            ["post_wall_mm"] = ScanBenchRun.StrMm(ModulePlateModel.FPostWallMm(oParams)),
            ["post_centres_mm"] = ModulePlateModel.APostCentres(oParams)
                .Select(c => (object?)$"{ScanBenchRun.StrMm(c.X)},{ScanBenchRun.StrMm(c.Y)}").ToList(),
            ["outer_x_mm"] = ScanBenchRun.StrMm(ModulePlateModel.FOuterXMm(oParams)),
            ["outer_y_mm"] = ScanBenchRun.StrMm(ModulePlateModel.FOuterYMm(oParams)),
            ["outer_z_mm"] = ScanBenchRun.StrMm(ModulePlateModel.FOuterZMm(oParams)),
            ["resolution_floor_mm"] = ScanBenchRun.StrF4(ModulePlateModel.FResolutionFloorMm(oParams)),
        };
        List<object?> aCaveats =
        [
            "The plate is the board's outline as a bounding box plus margin_mm. A board's arcs, "
                + "notches and tabs are not in the record, so they are not in the plate.",
            "Posts stand where pcb_outline.holes puts them, in the record's frame: origin at the "
                + "outline's minimum corner, seen from the top, x and y along the board file's axes. "
                + "Only records cited to an Eagle .brd file are read, because Eagle draws y upward; "
                + "that is this engine's reading of the format, not a figure the record states. "
                + "Check the first print against the board in hand.",
            "plate_thickness_mm, margin_mm, post_height_mm and post_diameter_mm are the caller's "
                + "figures and are recorded as given. Nothing here sources them.",
            "That the parts under the board clear the plate is NOT checked. The record states no "
                + "component height (TODO(source) in the record), so post_height_mm is a guess "
                + "until someone measures the board.",
            "Each bore is the screw plus hole_clearance_mm each side. That gap is a property of "
                + "the printer, material and orientation, and this run does not know where its "
                + "value came from.",
            "The screw is checked against the drill the board file states, not the finished hole. "
                + "Plating narrows a plated hole by an amount the record does not give.",
            "The nut under the plate is NOT modelled: no pocket, and no check that two nuts side by "
                + "side have room, or that the screw is long enough for plate, post, board and nut.",
            "Printed with the plate on the bed and the posts up: no overhang. Strength is NOT "
                + "checked; no load and no material are inputs.",
        ];

        return ScanBenchRun.ORun(
            ModulePlateModel.StrModelId, fVoxelSizeMm, strArtifactsDir, strLedgerPath, strCommit,
            oLib =>
            {
                Voxels vox = ModulePlateModel.VoxBuild(oLib, oParams, fVoxelSizeMm);
                ModulePlateModel.Validate(oLib, vox, oParams, fVoxelSizeMm);
                return vox;
            },
            oInputs, oDerived, aCaveats);
    }

    // A registry figure is recorded as the shortest text that reads back to the
    // same double, not rounded to three places: it was read, not typed, and the
    // sidecar should say exactly what the posts were placed from.
    private static string StrRead(double f) => f.ToString("R", CultureInfo.InvariantCulture);
}
