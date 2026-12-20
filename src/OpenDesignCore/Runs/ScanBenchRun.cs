using System.Globalization;
using OpenDesignCore.Models;
using OpenDesignCore.Provenance;
using PicoGK;

namespace OpenDesignCore.Runs;

public sealed record ScanBenchRunResult
{
    public required long RunId { get; init; }
    public required string ArtifactSha256 { get; init; }
    public required string ProvenanceSha256 { get; init; }
    public required string ArtifactPath { get; init; }
    public required ArtifactGeometry Geometry { get; init; }
}

/// <summary>
/// Produces the scan bench's four printed parts: the camera plate, the Pi's
/// plate, the foot and the washer.
///
/// <para>
/// None of the four models has a default set, so a sidecar's numbers alone say
/// nothing about where they came from. The two plates are drawn round a part in
/// hand, a camera and a board, so their runs also record which part was
/// measured and refuse a blank answer. The foot and the washer are drawn round
/// nominal sizes of bought stock and carry no such field.
/// </para>
/// </summary>
public static class ScanBenchRun
{
    /// <param name="strMeasuredFrom">
    /// Which camera and which screw the figures were measured on, and how.
    /// Recorded as given; refused when blank.
    /// </param>
    public static ScanBenchRunResult ExecuteCameraPlate(
        ScanBenchCameraPlateParams oParams,
        string strMeasuredFrom,
        float fVoxelSizeMm,
        string strArtifactsDir,
        string strLedgerPath,
        string strCommit)
    {
        RequireMeasuredFrom(
            ScanBenchCameraPlateModel.StrModelId, strMeasuredFrom,
            "which camera the rib's figures were measured on and how; the model keeps no default camera");

        Dictionary<string, object?> oInputs = new()
        {
            ["profile_width_mm"] = StrMm(oParams.ProfileWidthMm),
            ["plate_length_mm"] = StrMm(oParams.PlateLengthMm),
            ["plate_thickness_mm"] = StrMm(oParams.PlateThicknessMm),
            ["frame_screw_diameter_mm"] = StrMm(oParams.FrameScrewDiameterMm),
            ["frame_screw_spacing_mm"] = StrMm(oParams.FrameScrewSpacingMm),
            ["tripod_screw_diameter_mm"] = StrMm(oParams.TripodScrewDiameterMm),
            ["tripod_head_diameter_mm"] = StrMm(oParams.TripodHeadDiameterMm),
            ["hole_clearance_mm"] = StrMm(oParams.HoleClearanceMm),
            ["reach_mm"] = StrMm(oParams.ReachMm),
            ["arm_end_margin_mm"] = StrMm(oParams.ArmEndMarginMm),
            ["rib_axis"] = StrRibAxis(oParams.RibAxis),
            ["rib_face_offset_mm"] = StrMm(oParams.RibFaceOffsetMm),
            ["rib_width_mm"] = StrMm(oParams.RibWidthMm),
            ["rib_height_mm"] = StrMm(oParams.RibHeightMm),
            ["measured_from"] = strMeasuredFrom.Trim(),
        };
        Dictionary<string, object?> oDerived = new()
        {
            ["frame_hole_diameter_mm"] = StrMm(ScanBenchCameraPlateModel.FFrameHoleDiameterMm(oParams)),
            ["tripod_hole_diameter_mm"] = StrMm(ScanBenchCameraPlateModel.FTripodHoleDiameterMm(oParams)),
            ["outer_x_mm"] = StrMm(ScanBenchCameraPlateModel.FOuterXMm(oParams)),
            ["outer_y_mm"] = StrMm(ScanBenchCameraPlateModel.FOuterYMm(oParams)),
            ["outer_z_mm"] = StrMm(ScanBenchCameraPlateModel.FOuterZMm(oParams)),
            ["resolution_floor_mm"] = StrF4(ScanBenchCameraPlateModel.FResolutionFloorMm(oParams)),
        };
        List<object?> aCaveats =
        [
            "The rib's figures, the tripod screw's head and measured_from are recorded AS "
                + "GIVEN. Nothing here checks that they were measured, or measured on that camera.",
            "The arm reaches sideways in the plate's own plane, and reach_mm is the "
                + "extrusion's edge to the tripod screw's axis. The scan bench document was "
                + "written before the plate was drawn and does not say which way the arm points; "
                + "its 'arm of about 35 to 45 mm' is not this figure.",
            "That the camera's body clears the two frame screws' heads is NOT checked. The "
                + "camera's outline is not an input.",
            "That the frame screws and the tripod screw are long enough for plate_thickness_mm "
                + "is NOT checked. The document leaves the thickness and both lengths unsettled.",
            "Every hole is its screw plus hole_clearance_mm each side. That gap is a property "
                + "of the printer, material and orientation, and this run does not know where "
                + "its value came from.",
            "Printed with the back face on the bed and the rib on top: no overhang. Strength "
                + "and droop of the arm are NOT checked; no load and no material are inputs.",
        ];

        return ORun(
            ScanBenchCameraPlateModel.StrModelId, fVoxelSizeMm, strArtifactsDir, strLedgerPath, strCommit,
            oLib =>
            {
                Voxels vox = ScanBenchCameraPlateModel.VoxBuild(oLib, oParams, fVoxelSizeMm);
                ScanBenchCameraPlateModel.Validate(oLib, vox, oParams, fVoxelSizeMm);
                return vox;
            },
            oInputs, oDerived, aCaveats);
    }

    /// <param name="strMeasuredFrom">
    /// Which board the hole pattern was measured on, and how. Recorded as
    /// given; refused when blank.
    /// </param>
    public static ScanBenchRunResult ExecutePiPlate(
        ScanBenchPiPlateParams oParams,
        string strMeasuredFrom,
        float fVoxelSizeMm,
        string strArtifactsDir,
        string strLedgerPath,
        string strCommit)
    {
        RequireMeasuredFrom(
            ScanBenchPiPlateModel.StrModelId, strMeasuredFrom,
            "which board the hole pattern was measured on and how; the model keeps no default board");

        Dictionary<string, object?> oInputs = new()
        {
            ["profile_width_mm"] = StrMm(oParams.ProfileWidthMm),
            ["frame_screw_diameter_mm"] = StrMm(oParams.FrameScrewDiameterMm),
            ["frame_screw_spacing_mm"] = StrMm(oParams.FrameScrewSpacingMm),
            ["body_width_mm"] = StrMm(oParams.BodyWidthMm),
            ["body_length_mm"] = StrMm(oParams.BodyLengthMm),
            ["body_depth_mm"] = StrMm(oParams.BodyDepthMm),
            ["flange_width_mm"] = StrMm(oParams.FlangeWidthMm),
            ["flange_thickness_mm"] = StrMm(oParams.FlangeThicknessMm),
            ["board_hole_pitch_x_mm"] = StrMm(oParams.BoardHolePitchXMm),
            ["board_hole_pitch_y_mm"] = StrMm(oParams.BoardHolePitchYMm),
            ["board_offset_x_mm"] = StrMm(oParams.BoardOffsetXMm),
            ["board_offset_y_mm"] = StrMm(oParams.BoardOffsetYMm),
            ["standoff_screw_diameter_mm"] = StrMm(oParams.StandoffScrewDiameterMm),
            ["hole_clearance_mm"] = StrMm(oParams.HoleClearanceMm),
            ["cable_slot_centre_x_mm"] = StrMm(oParams.CableSlotCentreXMm),
            ["cable_slot_centre_y_mm"] = StrMm(oParams.CableSlotCentreYMm),
            ["cable_slot_width_mm"] = StrMm(oParams.CableSlotWidthMm),
            ["cable_slot_length_mm"] = StrMm(oParams.CableSlotLengthMm),
            ["measured_from"] = strMeasuredFrom.Trim(),
        };
        Dictionary<string, object?> oDerived = new()
        {
            ["frame_hole_diameter_mm"] = StrMm(ScanBenchPiPlateModel.FFrameHoleDiameterMm(oParams)),
            ["standoff_hole_diameter_mm"] = StrMm(ScanBenchPiPlateModel.FStandoffHoleDiameterMm(oParams)),
            ["outer_x_mm"] = StrMm(ScanBenchPiPlateModel.FOuterXMm(oParams)),
            ["outer_y_mm"] = StrMm(ScanBenchPiPlateModel.FOuterYMm(oParams)),
            ["outer_z_mm"] = StrMm(ScanBenchPiPlateModel.FOuterZMm(oParams)),
            ["resolution_floor_mm"] = StrF4(ScanBenchPiPlateModel.FResolutionFloorMm(oParams)),
        };
        List<object?> aCaveats =
        [
            "The board's figures and measured_from are recorded AS GIVEN. Nothing here "
                + "checks that they were measured, or measured on that board.",
            "The four standoff holes are a rectangle of the two pitches. That the board's "
                + "holes are such a rectangle, and that the board, its connectors and its "
                + "cooler fit the body, is NOT checked; the board's outline is not an input.",
            "The frame screws pass through the flange and the whole body, "
                + "flange_thickness_mm plus body_depth_mm. Whether a screw of any given length "
                + "reaches its T-nut is NOT checked, and no counterbore is modelled.",
            "The cable slot is one rectangle through the plate, beside the post. That it "
                + "suits the cables, and that it lets no light into the shroud, is NOT checked.",
            "That the flange covers the window's edge is NOT checked. The window's size is "
                + "not an input.",
            "Every hole is its screw plus hole_clearance_mm each side. That gap is a property "
                + "of the printer, material and orientation, and this run does not know where "
                + "its value came from.",
            "Printed with the outer face on the bed, the flange down and the body on top: no overhang.",
        ];

        return ORun(
            ScanBenchPiPlateModel.StrModelId, fVoxelSizeMm, strArtifactsDir, strLedgerPath, strCommit,
            oLib =>
            {
                Voxels vox = ScanBenchPiPlateModel.VoxBuild(oLib, oParams, fVoxelSizeMm);
                ScanBenchPiPlateModel.Validate(oLib, vox, oParams, fVoxelSizeMm);
                return vox;
            },
            oInputs, oDerived, aCaveats);
    }

    public static ScanBenchRunResult ExecuteFoot(
        ScanBenchFootParams oParams,
        float fVoxelSizeMm,
        string strArtifactsDir,
        string strLedgerPath,
        string strCommit)
    {
        Dictionary<string, object?> oInputs = new()
        {
            ["profile_width_mm"] = StrMm(oParams.ProfileWidthMm),
            ["wall_thickness_mm"] = StrMm(oParams.WallThicknessMm),
            ["wall_height_mm"] = StrMm(oParams.WallHeightMm),
            ["sole_thickness_mm"] = StrMm(oParams.SoleThicknessMm),
            ["frame_screw_diameter_mm"] = StrMm(oParams.FrameScrewDiameterMm),
            ["hole_clearance_mm"] = StrMm(oParams.HoleClearanceMm),
            ["slot_low_mm"] = StrMm(oParams.SlotLowMm),
            ["slot_travel_mm"] = StrMm(oParams.SlotTravelMm),
        };
        Dictionary<string, object?> oDerived = new()
        {
            ["slot_width_mm"] = StrMm(ScanBenchFootModel.FSlotWidthMm(oParams)),
            ["outer_x_mm"] = StrMm(ScanBenchFootModel.FOuterXMm(oParams)),
            ["outer_y_mm"] = StrMm(ScanBenchFootModel.FOuterYMm(oParams)),
            ["outer_z_mm"] = StrMm(ScanBenchFootModel.FOuterZMm(oParams)),
            ["resolution_floor_mm"] = StrF4(ScanBenchFootModel.FResolutionFloorMm(oParams)),
        };
        List<object?> aCaveats =
        [
            "Every figure is recorded AS GIVEN. The scan bench document gives none of the "
                + "foot's sizes; this run does not know where its values came from.",
            "The soft pad under the sole is not chosen, so the sole's underside is plain "
                + "and carries no recess for one.",
            "Whether a screw of any given length reaches its T-nut through wall_thickness_mm "
                + "is NOT checked.",
            "That the two outer slots of an upright are free at its foot is NOT checked. A "
                + "corner bracket on the same face would be in the way.",
            "Each slot is its screw plus hole_clearance_mm each side. That gap is a property "
                + "of the printer, material and orientation.",
            "Printed with the sole on the bed and the walls standing. The only overhang is "
                + "the arch at the top of each slot; whether the printer bridges it cleanly is "
                + "NOT checked. Strength is NOT checked; no load and no material are inputs.",
        ];

        return ORun(
            ScanBenchFootModel.StrModelId, fVoxelSizeMm, strArtifactsDir, strLedgerPath, strCommit,
            oLib =>
            {
                Voxels vox = ScanBenchFootModel.VoxBuild(oLib, oParams, fVoxelSizeMm);
                ScanBenchFootModel.Validate(oLib, vox, oParams, fVoxelSizeMm);
                return vox;
            },
            oInputs, oDerived, aCaveats);
    }

    public static ScanBenchRunResult ExecuteWasher(
        ScanBenchWasherParams oParams,
        float fVoxelSizeMm,
        string strArtifactsDir,
        string strLedgerPath,
        string strCommit)
    {
        Dictionary<string, object?> oInputs = new()
        {
            ["outer_diameter_mm"] = StrMm(oParams.OuterDiameterMm),
            ["thickness_mm"] = StrMm(oParams.ThicknessMm),
            ["screw_diameter_mm"] = StrMm(oParams.ScrewDiameterMm),
            ["hole_clearance_mm"] = StrMm(oParams.HoleClearanceMm),
        };
        Dictionary<string, object?> oDerived = new()
        {
            ["hole_diameter_mm"] = StrMm(ScanBenchWasherModel.FHoleDiameterMm(oParams)),
            ["outer_x_mm"] = StrMm(ScanBenchWasherModel.FOuterXMm(oParams)),
            ["outer_y_mm"] = StrMm(ScanBenchWasherModel.FOuterYMm(oParams)),
            ["outer_z_mm"] = StrMm(ScanBenchWasherModel.FOuterZMm(oParams)),
            ["resolution_floor_mm"] = StrF4(ScanBenchWasherModel.FResolutionFloorMm(oParams)),
        };
        List<object?> aCaveats =
        [
            "Every figure is recorded AS GIVEN. The scan bench document says the washer is "
                + "'about 20 mm across'; the exact figures are the caller's.",
            "That the washer spreads the screw's load enough for the panel is NOT checked. "
                + "The board's crush strength is not an input.",
            "The hole is the screw plus hole_clearance_mm each side. That gap is a property "
                + "of the printer, material and orientation.",
            "Printed flat: no overhang.",
        ];

        return ORun(
            ScanBenchWasherModel.StrModelId, fVoxelSizeMm, strArtifactsDir, strLedgerPath, strCommit,
            oLib =>
            {
                Voxels vox = ScanBenchWasherModel.VoxBuild(oLib, oParams, fVoxelSizeMm);
                ScanBenchWasherModel.Validate(oLib, vox, oParams, fVoxelSizeMm);
                return vox;
            },
            oInputs, oDerived, aCaveats);
    }

    /// <summary>The word a sidecar and the MCP tool use for a rib direction.</summary>
    public static string StrRibAxis(ScanBenchRibAxis eAxis) => eAxis switch
    {
        ScanBenchRibAxis.AlongExtrusion => "along_extrusion",
        ScanBenchRibAxis.AcrossExtrusion => "across_extrusion",
        _ => throw new ArgumentException(
            $"{ScanBenchCameraPlateModel.StrModelId}: RibAxis {(int)eAxis} is not a direction."),
    };

    /// <summary>The reverse of <see cref="StrRibAxis"/>. Anything else is refused, not guessed.</summary>
    public static ScanBenchRibAxis ERibAxis(string? strAxis) => strAxis?.Trim() switch
    {
        "along_extrusion" => ScanBenchRibAxis.AlongExtrusion,
        "across_extrusion" => ScanBenchRibAxis.AcrossExtrusion,
        _ => throw new ArgumentException(
            $"{ScanBenchCameraPlateModel.StrModelId}: rib axis '{strAxis}' is neither "
            + "'along_extrusion' nor 'across_extrusion'. It has no default: it follows the flat "
            + "of the camera's lens mount."),
    };

    private static void RequireMeasuredFrom(string strModelId, string strMeasuredFrom, string strSay)
    {
        if (string.IsNullOrWhiteSpace(strMeasuredFrom))
            throw new ArgumentException($"{strModelId}: measured-from is blank. Say {strSay}.");
    }

    /// <summary>
    /// What all four runs share, and <see cref="ModulePlateRun"/> with them:
    /// build and validate, mesh, store the STL and its sidecar, append to the
    /// ledger.
    /// </summary>
    internal static ScanBenchRunResult ORun(
        string strModelId,
        float fVoxelSizeMm,
        string strArtifactsDir,
        string strLedgerPath,
        string strCommit,
        Func<Library, Voxels> fnBuildAndValidate,
        Dictionary<string, object?> oInputs,
        Dictionary<string, object?> oDerived,
        List<object?> aCaveats)
    {
        byte[] abStl;
        ArtifactGeometry oGeometry;
        using (OdcLibrary oLib = new(fVoxelSizeMm))
        {
            Voxels voxPart = fnBuildAndValidate(oLib);

            Mesh mshPart = voxPart.mshAsMesh();
            if (mshPart.nTriangleCount() == 0)
                throw new GeometryValidationException("Meshing produced zero triangles.");

            oGeometry = ArtifactGeometry.OMeasure(mshPart, voxPart);

            string strTmp = Path.Combine(Path.GetTempPath(), $"odc-{Guid.NewGuid():N}.stl");
            try
            {
                mshPart.SaveToStlFile(strTmp, Mesh.EStlUnit.MM);
                abStl = File.ReadAllBytes(strTmp);
            }
            finally
            {
                if (File.Exists(strTmp))
                    File.Delete(strTmp);
            }
        }

        string strArtifactHash = ArtifactStore.StrStore(strArtifactsDir, abStl, ".stl");

        Dictionary<string, object?> oSidecar = new()
        {
            ["schema"] = "odc/provenance/0.2",
            ["model"] = strModelId,
            ["voxel_size_mm"] = StrF4(fVoxelSizeMm),
            ["inputs"] = oInputs,
            ["derived"] = oDerived,
            ["versions"] = new Dictionary<string, object?>
            {
                ["tool"] = EnclosureRun.StrToolVersion,
                ["picogk"] = EnclosureRun.StrPicoGKVersion,
                ["shapekernel"] = EnclosureRun.StrShapeKernelTag,
            },
            ["commit"] = strCommit,
            ["artifact"] = oGeometry.OArtifactBlock(strArtifactHash),
            ["caveats"] = aCaveats,
        };
        byte[] abSidecar = CanonicalJson.Serialize(oSidecar);
        string strProvenanceHash = ArtifactStore.StrStore(strArtifactsDir, abSidecar, ".provenance.json");

        using Ledger oLedger = new(strLedgerPath);
        long nRunId = oLedger.NAppend(new RunRecord
        {
            CreatedUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture),
            Model = strModelId,
            VoxelSizeMm = StrF4(fVoxelSizeMm),
            InputsJson = System.Text.Encoding.ASCII.GetString(CanonicalJson.Serialize(oSidecar["inputs"])),
            VersionsJson = System.Text.Encoding.ASCII.GetString(CanonicalJson.Serialize(oSidecar["versions"])),
            ArtifactSha256 = strArtifactHash,
            ProvenanceSha256 = strProvenanceHash,
            Passed = true,
        });

        return new ScanBenchRunResult
        {
            RunId = nRunId,
            ArtifactSha256 = strArtifactHash,
            ProvenanceSha256 = strProvenanceHash,
            ArtifactPath = ArtifactStore.StrPathFor(strArtifactsDir, strArtifactHash, ".stl"),
            Geometry = oGeometry,
        };
    }

    // Three decimals, not the two the other runs record. A clearance of
    // 0.125 mm is a plausible input here, and two decimals would record it as
    // 0.13: a sidecar that does not reproduce its own part.
    internal static string StrMm(float f) => f.ToString("F3", CultureInfo.InvariantCulture);
    internal static string StrF4(float f) => f.ToString("F4", CultureInfo.InvariantCulture);
}
