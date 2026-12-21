using System.ComponentModel;
using System.Text.Json;
using ModelContextProtocol.Server;
using OpenDesignCore.Data;
using OpenDesignCore.Import;
using OpenDesignCore.Models;
using OpenDesignCore.Provenance;
using OpenDesignCore.Runs;
using OpenDesignCore.Verification;

namespace OpenDesignCore.Mcp;

/// <summary>
/// The OpenDesignCore MCP surface (ADR-0009).
///
/// Reads and deterministic model runs execute — their only effects are
/// content-addressed artifacts and append-only ledger rows, reproducible from
/// the recorded inputs. Anything reaching outside those stores stops at a
/// proposal: `handoff` stages and proposes, and this server exposes no way to
/// approve anything. Approval belongs to the human, in the fabricator's own
/// interface.
/// </summary>
[McpServerToolType]
public sealed class OdcTools
{
    private OdcTools() { } // tools are static; the type exists for discovery

    private static readonly JsonSerializerOptions s_oJson = new() { WriteIndented = false };

    internal static string StrRoot => Environment.GetEnvironmentVariable("ODC_ROOT") ?? Environment.CurrentDirectory;
    internal static string StrDataDir => Path.Combine(StrRoot, "data");
    internal static string StrPartsDir => PartsRegistry.StrResolveDir(StrRoot);
    internal static string StrArtifactsDir => Path.Combine(StrRoot, "artifacts");
    internal static string StrLedgerPath => Path.Combine(StrRoot, "ledger.db");

    internal static string StrJson(object oValue) => JsonSerializer.Serialize(oValue, s_oJson);

    [McpServerTool(Name = "list_models")]
    [Description("List the geometry models this engine has, with their parameters and resolution-floor rule. `run_tool` names the tool that runs each one, or is null for models this server cannot run — those are CLI-only and are listed anyway so their absence is visible rather than silent. `parameters` are the names a run records in its provenance, not argument names: a tool's arguments are the names in that tool's own input schema, and a call that uses any other name is refused.")]
    public static string ListModels() => StrJson(new[]
    {
        new
        {
            id = EnclosureShellModel.StrModelId,
            summary = "Open-top tray around a part envelope from the cited parts registry.",
            parameters = new[] { "part_id", "voxel_mm", "clearance_mm", "wall_mm" },
            resolution_floor = "wall_mm / 2",
            run_tool = (string?)"run_enclosure",
        },
        new
        {
            id = CradleModel.StrModelId,
            summary = "Foam-insert-style cradle carved to fit an imported scan.",
            parameters = new[] { "stl_path", "units", "voxel_mm", "clearance_mm", "wall_mm", "split_fraction" },
            resolution_floor = "min(wall_mm / 2, clearance_mm)",
            run_tool = (string?)"run_cradle",
        },
        new
        {
            id = WebcamStandModel.StrModelId,
            summary = "Stand a webcam's own monitor clip closes on: a base, a mast, and a notch in the "
                + "mast's top whose floor is the rail the clip grips and whose sides are two cheeks. "
                + "The four clip_* figures are measured on the real webcam and none has a default; "
                + "grip_clearance_mm is the gap each side between clip and cheek. It has two "
                + "sources and a run takes exactly one: a typed number, or a measurement read "
                + "from a machine record's fit block, named by the eight fit_* parameters.",
            parameters = new[]
            {
                "clip_width_mm", "clip_min_grip_mm", "clip_max_grip_mm", "clip_front_lip_depth_mm",
                "measured_from", "rail_thickness_mm", "rail_height_mm",
                "cheek_width_mm", "cheek_height_mm", "base_thickness_mm", "base_width_mm",
                "base_front_mm", "base_back_mm", "voxel_mm", "grip_clearance_mm",
                "fit_machines_path", "fit_machine_id", "fit_material", "fit_nozzle_diameter_mm",
                "fit_layer_height_mm", "fit_orientation", "fit_grade", "fit_as_of",
            },
            resolution_floor = "min(grip_clearance_mm, min(cheek_width_mm, rail_thickness_mm, base_thickness_mm) / 2)",
            run_tool = (string?)"run_webcam_stand",
        },
        new
        {
            id = ScanBenchCameraPlateModel.StrModelId,
            summary = "Scan bench camera plate: a flat plate held on one face of a 2020 extrusion by "
                + "two screws into T-nuts, with an arm that reaches sideways past the extrusion and "
                + "carries one tripod screw into the camera's socket, and a rib a flat of the camera's "
                + "lens mount rests against. Run twice for the bench, with a different reach_mm. The "
                + "rib_* figures and tripod_head_diameter_mm are measured on the parts in hand and "
                + "none has a default; hole_clearance_mm is per side, from a fit record.",
            parameters = new[]
            {
                "profile_width_mm", "plate_length_mm", "plate_thickness_mm", "frame_screw_diameter_mm",
                "frame_screw_spacing_mm", "tripod_screw_diameter_mm", "tripod_head_diameter_mm",
                "hole_clearance_mm", "reach_mm", "arm_end_margin_mm", "rib_axis", "rib_face_offset_mm",
                "rib_width_mm", "rib_height_mm", "measured_from", "voxel_mm",
            },
            resolution_floor = "min(hole_clearance_mm, min(plate_thickness_mm, rib_width_mm, thinnest land round a hole) / 2, smallest hole diameter / 8)",
            run_tool = (string?)"run_scan_bench_camera_plate",
        },
        new
        {
            id = ScanBenchPiPlateModel.StrModelId,
            summary = "Scan bench plate for a Raspberry Pi: a body that sits in the shroud panel's window "
                + "on the outer face of a 2020 post, held by two screws into T-nuts, with a flange that "
                + "laps the panel from outside, four holes for the board's standoffs and one cable slot "
                + "beside the post. The board_* figures are measured on the board in hand and none has "
                + "a default; hole_clearance_mm is per side, from a fit record.",
            parameters = new[]
            {
                "profile_width_mm", "frame_screw_diameter_mm", "frame_screw_spacing_mm", "body_width_mm",
                "body_length_mm", "body_depth_mm", "flange_width_mm", "flange_thickness_mm",
                "board_hole_pitch_x_mm", "board_hole_pitch_y_mm", "board_offset_x_mm", "board_offset_y_mm",
                "standoff_screw_diameter_mm", "hole_clearance_mm", "cable_slot_centre_x_mm",
                "cable_slot_centre_y_mm", "cable_slot_width_mm", "cable_slot_length_mm", "measured_from",
                "voxel_mm",
            },
            resolution_floor = "min(hole_clearance_mm, min(flange_thickness_mm, flange_width_mm, body_depth_mm, thinnest land round an opening) / 2, narrowest opening / 8)",
            run_tool = (string?)"run_scan_bench_pi_plate",
        },
        new
        {
            id = ScanBenchFootModel.StrModelId,
            summary = "Scan bench foot: a shoe for the bottom of a 2020 upright, two walls on its two "
                + "outer faces and a sole under its end, held by one screw through a vertical slot in "
                + "each wall so the foot can be lowered to stop the frame rocking. Printed four times. "
                + "No figure has a default.",
            parameters = new[]
            {
                "profile_width_mm", "wall_thickness_mm", "wall_height_mm", "sole_thickness_mm",
                "frame_screw_diameter_mm", "hole_clearance_mm", "slot_low_mm", "slot_travel_mm", "voxel_mm",
            },
            resolution_floor = "min(hole_clearance_mm, min(wall_thickness_mm, sole_thickness_mm, thinnest land round a slot) / 2, slot width / 8)",
            run_tool = (string?)"run_scan_bench_foot",
        },
        new
        {
            id = ScanBenchWasherModel.StrModelId,
            summary = "Scan bench washer: a flat disc with one screw hole, which spreads a screw's head "
                + "over a foam board shroud panel. No figure has a default.",
            parameters = new[]
            {
                "outer_diameter_mm", "thickness_mm", "screw_diameter_mm", "hole_clearance_mm", "voxel_mm",
            },
            resolution_floor = "min(hole_clearance_mm, min(thickness_mm, ring width) / 2, hole diameter / 8)",
            run_tool = (string?)"run_scan_bench_washer",
        },
        new
        {
            id = PrinterFitGaugeModel.StrModelId,
            summary = "Printer fit gauge: one plate, printed in a stated orientation, from which a "
                + "user reads one entry of a machine record's fit block. Each column stands for one "
                + "clearance per side and carries a hole for a real pin, a notch for a real plate "
                + "edge and, flat only, a peg for a real hole; a column's tally dots give its "
                + "number. A square window and a square tongue of one drawn width give the inner "
                + "and outer offsets under a caliper. The probe sizes are measured on the parts in "
                + "hand and none has a default. The run draws the gauge; it records no reading.",
            parameters = new[]
            {
                "orientation", "probe_pin_diameter_mm", "probe_plate_thickness_mm",
                "probe_hole_diameter_mm", "peg_height_mm", "measured_from", "clearance_start_mm",
                "clearance_step_mm", "rung_count", "plate_thickness_mm", "wall_mm", "notch_depth_mm",
                "tally_dot_mm", "reference_width_mm", "foot_depth_mm", "foot_height_mm", "voxel_mm",
            },
            resolution_floor = "min(2 * clearance_step_mm, smallest feature / 8)",
            run_tool = (string?)"run_printer_fit_gauge",
        },
        new
        {
            id = ModulePlateModel.StrModelId,
            summary = "Module plate: a flat plate with one post under each mounting hole a "
                + "board's registry record lists (attributes.pcb_outline), and a bore through "
                + "each post and the plate; the screw goes in from above and a nut under the "
                + "plate holds it. The board's outline and holes come from the registry; every "
                + "other figure is the caller's and none has a default. The plate is the "
                + "outline's bounding box plus a margin; component heights and the nut are not "
                + "checked.",
            parameters = new[]
            {
                "part_id", "plate_thickness_mm", "margin_mm", "post_height_mm", "post_diameter_mm",
                "screw_diameter_mm", "hole_clearance_mm", "voxel_mm",
            },
            resolution_floor = "min(hole_clearance_mm, min(plate_thickness_mm, post_height_mm, "
                + "post wall) / 2, bore diameter / 8)",
            run_tool = (string?)"run_module_plate",
        },
        // The two below have no run tool on this surface. They were missing from
        // this list entirely — calibration-block since it shipped — which is the
        // worse failure of the two available: a model absent from the catalogue
        // cannot be asked about, while one present and marked unrunnable can.
        // Same reasoning as `not_offered` in list_parts.
        new
        {
            id = CalibrationBlockModel.StrModelId,
            summary = "The block whose measurement closes the shrinkage-compensation loop. "
                + "Deliberately unequal on every axis so a transposed reading is visible.",
            parameters = new[] { "x_mm", "y_mm", "z_mm", "step_z_mm", "tall_depth_y_mm", "instrument_accuracy_mm", "voxel_mm" },
            resolution_floor = "step_z_mm / 20",
            run_tool = (string?)null,
        },
        new
        {
            id = LensFitGaugeModel.StrModelId,
            summary = "A ladder of bores for finding what nominal diameter this printer "
                + "turns into a hole a given cylinder actually fits. Measured, not computed.",
            parameters = new[] { "bore_start_mm", "bore_step_mm", "bore_count", "bore_spacing_mm", "plate_thickness_mm", "edge_margin_mm", "tally_dot_mm", "voxel_mm" },
            resolution_floor = "bore_step_mm / 4",
            run_tool = (string?)null,
        },
        new
        {
            id = CameraMountModel.StrModelId,
            summary = "Bench fixture locating a camera board on its lens barrel: the barrel "
                + "passes through a bore and its lip seats in a pocket. Board figures are "
                + "measurements of one physical board, not a datasheet. Checked against the "
                + "board's OpenPartsCore features before export (ADR-0024). v0.3 hangs the "
                + "board USB edge up so the ports face open air; v0.2 hung it USB edge down "
                + "onto a base that blocked the USB-C port.",
            parameters = new[] { "barrel_diameter_mm", "bore_diameter_mm", "barrel_free_length_mm", "lip_diameter_mm", "axis_to_usb_edge_mm", "board_length_mm", "floor_drop_mm", "bore_land_mm", "plate_thickness_mm", "lip_pocket_mm", "base_thickness_mm", "base_front_mm", "base_back_mm", "width_mm", "plate_headroom_mm", "lens_tip_from_pcb_mm", "lens_axis_from_low_x_edge_mm", "lens_on_low_z_face", "tolerance_mm", "voxel_mm" },
            resolution_floor = "min(bore_diameter_mm / 100, bore_land_mm / 10)",
            run_tool = (string?)null,
        },
        new
        {
            id = SensorNodeEnclosureModel.StrModelId,
            summary = "Two-part screwed enclosure (base and lid) for the OpenCircuitCore sensor-node, "
                + "cut around the board's OpenPartsCore features: M3 bosses with trapped nuts, header "
                + "windows over J1/J2, a baffled and vented BME280 chamber, and thin plastic with no "
                + "fasteners over the antenna zone. Checked against the features before export (ADR-0024). "
                + "CLI only: run-sensor-node-enclosure.",
            parameters = new[] { "voxel_mm", "tolerance_mm", "accept_unverified_access" },
            resolution_floor = "min(thin wall, vent, baffle, edge clearance, seam gap, nut pocket clearance / 2) / 2",
            run_tool = (string?)null,
        },
    });

    [McpServerTool(Name = "list_parts")]
    [Description("List parts from the OpenPartsCore registry. `offered` entries carry a cited envelope in mm and can be passed to run_enclosure. `not_offered` is the ids of entries that exist in the registry but have no cited dimensions, so absence is visible rather than silent; pass includeReasons=true to get each one's reason.")]
    public static string ListParts(
        [Description("Include the reason each not-offered entry is not offered (default false: ids only).")] bool includeReasons = false,
        [Description("Include the full envelope citation for offered parts (default false: a 200-character excerpt).")] bool fullCitations = false)
    {
        // Sized for an 8k-token model context (2026-09-06). The first shape of this
        // answer carried every not-offered entry with its reason and every citation in
        // full: ~4.9k tokens for a 104-entry registry. Fine for a harness with three tool
        // schemas; inside the live agent, with twenty-seven schemas and a world-state
        // block, it pushed the conversation past the context and the model stopped
        // after this call instead of going on to run_enclosure. Absence stays visible
        // — the count and the ids are always here — but the prose is opt-in.
        DataSet oData = DataStore.LoadAll(StrDataDir, StrPartsDir);
        return StrJson(new
        {
            registry = new { repo = "OpenPartsCore", dir = oData.PartsRegistryDir, commit = oData.PartsRegistryCommit },
            offered = oData.Parts.Select(o => new
            {
                id = o.Id,
                name = o.Name,
                envelope_mm = new { x = o.EnvelopeMm.X, y = o.EnvelopeMm.Y, z = o.EnvelopeMm.Z },
                tolerance_mm = o.ToleranceMm,
                envelope_citation = fullCitations || o.Source.Citation.Length <= 200
                    ? o.Source.Citation
                    : o.Source.Citation[..200] + "… (fullCitations=true for the rest)",
            }),
            not_offered_count = oData.UnofferedParts.Count,
            not_offered = includeReasons
                ? oData.UnofferedParts.Select(o => (object)new { id = o.Id, reason = o.Reason })
                : oData.UnofferedParts.Select(o => (object)o.Id),
            not_offered_reason = includeReasons ? null : "no envelope_mm in the registry (absent means unknown); includeReasons=true for each entry",
        });
    }

    [McpServerTool(Name = "list_runs")]
    [Description("List recorded model runs from the provenance ledger, newest last. The reply holds at most `limit` runs, the newest ones, and does not say how many the ledger holds.")]
    public static string ListRuns([Description("Maximum rows to return, from 1 to 200 (default 20). A value outside that range is refused.")] int limit = 20)
    {
        // Before the ledger is opened: a refused call touches nothing.
        McpGuard.CheckRowLimit(limit);
        using Ledger oLedger = new(StrLedgerPath);
        return StrJson(oLedger.ARuns().TakeLast(limit).Select(o => new
        {
            id = o.Id,
            created_utc = o.CreatedUtc,
            model = o.Model,
            voxel_size_mm = o.VoxelSizeMm,
            artifact_sha256 = o.ArtifactSha256,
            provenance_sha256 = o.ProvenanceSha256,
            passed = o.Passed,
        }));
    }

    [McpServerTool(Name = "get_provenance")]
    [Description("Return the full provenance sidecar for a recorded run: inputs, voxel size, pinned versions, commit, artifact hash.")]
    public static string GetProvenance([Description("Ledger run id.")] long runId)
    {
        using Ledger oLedger = new(StrLedgerPath);
        RunRecord oRun = oLedger.ORunById(runId)
            ?? throw new McpGuardException($"Run {runId} not found.");
        string strPath = ArtifactStore.StrPathFor(StrArtifactsDir, oRun.ProvenanceSha256, ".provenance.json");
        if (!File.Exists(strPath))
            throw new McpGuardException($"Provenance sidecar missing from the artifact store for run {runId}.");
        return File.ReadAllText(strPath);
    }

    [McpServerTool(Name = "run_enclosure")]
    [Description("Run the enclosure model around a part from the OpenPartsCore registry. Deterministic: writes a content-addressed STL, a provenance sidecar (recording the registry commit and the entry file's hash), and a ledger row. Voxel size is required and never defaulted.")]
    public static string RunEnclosure(
        [Description("OpenPartsCore id of an offered part, e.g. 'electronic/esp32-s3-wroom-1' or 'boards/dfrobot-firebeetle2-esp32s3'. See list_parts.")] string partId,
        [Description("Voxel size in mm. Required; no default.")] double voxelMm,
        [Description("Clearance per side in mm (default 0.30).")] double clearanceMm = 0.30,
        [Description("Wall and floor thickness in mm (default 2.40).")] double wallMm = 2.40)
    {
        McpGuard.CheckVoxelSize((float)voxelMm);

        DataSet oData = DataStore.LoadAll(StrDataDir, StrPartsDir);
        PartEntry? oPart = oData.Parts.FirstOrDefault(o => o.Id == partId);
        if (oPart is null)
        {
            UnofferedPart? oUnoffered = oData.UnofferedParts.FirstOrDefault(o => o.Id == partId);
            throw new McpGuardException(oUnoffered is not null
                ? $"Part '{partId}' is in the registry but not offered: {oUnoffered.Reason}. Call list_parts."
                : $"Part '{partId}' not found. Call list_parts.");
        }
        McpGuard.CheckVolume(
            oPart.EnvelopeMm.X + 2 * clearanceMm + 2 * wallMm,
            oPart.EnvelopeMm.Y + 2 * clearanceMm + 2 * wallMm,
            oPart.EnvelopeMm.Z + clearanceMm + wallMm,
            (float)voxelMm);

        EnclosureRunResult oResult = EnclosureRun.Execute(
            StrDataDir, StrPartsDir, partId, (float)voxelMm, (float)clearanceMm, (float)wallMm,
            StrArtifactsDir, StrLedgerPath, strCommit: BuildCommit.StrCurrent);

        return StrJson(new
        {
            run_id = oResult.RunId,
            artifact_sha256 = oResult.ArtifactSha256,
            provenance_sha256 = oResult.ProvenanceSha256,
            artifact_path = oResult.ArtifactPath,
        });
    }

    [McpServerTool(Name = "run_cradle")]
    [Description("Import a scanned mesh and carve a cradle that fits it. Units must be declared explicitly (mm|cm|m|in|ft) — they are never inferred from the file. The mesh's origin must also be declared: photogrammetry is scale-free by construction, so it additionally requires the scale reference that gave it an absolute size.")]
    public static string RunCradle(
        [Description("Path to the scan STL, relative to the working root.")] string stlPath,
        [Description("Units the scan is in: mm, cm, m, in, or ft. AUTO is refused.")] string units,
        [Description("Voxel size in mm. Required; no default.")] double voxelMm,
        [Description("Clearance around the scan per side in mm. Required; no default: the fit and the cradle's resolution floor both follow from it.")] double clearanceMm,
        [Description("How the mesh came to exist: 'cad-export' (units authoritative), 'metrology-scan' (instrument established scale), or 'photogrammetry' (scale-free — requires scaleReference). Required; no default.")] string scanOrigin = "",
        [Description("What established absolute scale, as '<length-mm>:<what was measured, and how>', e.g. '10.0:gauge block across the turntable, digital caliper'. Required for photogrammetry; refused for cad-export.")] string scaleReference = "",
        [Description("What that reference spans in the mesh file's own coordinates, before units. Required for photogrammetry — it and the reference's length DERIVE the scale, so no scale is taken separately. Refused for other origins.")] double? scaleReferenceSpan = null,
        [Description("Wall thickness in mm (default 2.40).")] double wallMm = 2.40,
        [Description("Fraction of the scan height the cradle rises to, 0..1 (default 0.45).")] double splitFraction = 0.45)
    {
        McpGuard.CheckVoxelSize((float)voxelMm);
        if (!Enum.TryParse(units, ignoreCase: true, out PicoGK.Mesh.EStlUnit eUnits)
            || eUnits == PicoGK.Mesh.EStlUnit.AUTO)
        {
            throw new McpGuardException(
                "Units must be one of mm, cm, m, in, ft. AUTO is refused: an STL carries no " +
                "reliable unit information and a silently mis-scaled scan is a real bug.");
        }

        // Declared, never defaulted — and refused here rather than deeper, so
        // the caller reads the reason (ADR-0019, and the refusal-readability
        // lesson from 2026-09-07).
        if (!ScanProvenance.BTryParseOrigin(
                string.IsNullOrWhiteSpace(scanOrigin) ? null : scanOrigin,
                out EScanOrigin eOrigin))
        {
            throw new McpGuardException(
                $"scanOrigin must be one of {ScanProvenance.StrAccepted}. It takes no default: " +
                "declared units say how to read the file's numbers, not whether those numbers " +
                "were ever tied to a physical size.");
        }

        ScaleReference? oScaleRef;
        try
        {
            oScaleRef = string.IsNullOrWhiteSpace(scaleReference)
                ? null
                : ScaleReference.OParse(scaleReference, scaleReferenceSpan);
            ScanProvenance.Validate(eOrigin, oScaleRef);
        }
        catch (ImportValidationException e)
        {
            throw new McpGuardException(e.Message);
        }

        // The span is carried by the reference, so with no reference it went
        // nowhere: until 2026-12-21 the cradle was the same with it as without
        // it (measured over stdio at e052b57). Asked after the check above,
        // which has its own answer for photogrammetry with no reference. The
        // command line refuses the same line (ADR-0030).
        if (oScaleRef is null && scaleReferenceSpan is not null)
            throw new McpGuardException(
                "scaleReferenceSpan is given without scaleReference, so it would not be used: it is what the "
                + "reference spans in the mesh file's own coordinates. Nothing was run.");

        string strStl = McpGuard.StrResolveInsideRoot(StrRoot, stlPath);
        CradleRunResult oResult = CradleRun.Execute(
            strStl, eUnits, 1.0f, eOrigin, oScaleRef, (float)voxelMm, (float)clearanceMm,
            (float)wallMm, (float)splitFraction, StrArtifactsDir, StrLedgerPath, strCommit: BuildCommit.StrCurrent,
            oCheckScan: oScan => CheckCradleVolume(oScan, (float)voxelMm, (float)clearanceMm, (float)wallMm));

        return StrJson(new
        {
            run_id = oResult.RunId,
            scan_sha256 = oResult.ScanSha256,
            artifact_sha256 = oResult.ArtifactSha256,
            provenance_sha256 = oResult.ProvenanceSha256,
            artifact_path = oResult.ArtifactPath,
        });
    }

    /// <summary>
    /// The voxel budget for <c>run_cradle</c>, counted over the box that holds
    /// everything the cradle build makes (<see cref="CradleModel.VecBuildExtentMm"/>).
    /// Until 2026-12-21 this tool checked the voxel size and never the count,
    /// so a scan of about 63 mm at the finest voxel size the server accepts
    /// was already past the budget and ran. The size is the imported one, so
    /// the scan is in the store by the time this refuses; the refusal says so.
    /// </summary>
    private static void CheckCradleVolume(ScanImportResult oScan, float fVoxelMm, float fClearanceMm, float fWallMm)
    {
        System.Numerics.Vector3 vecBox = CradleModel.VecBuildExtentMm(oScan.SizeMm, fClearanceMm, fWallMm);
        try
        {
            McpGuard.CheckVolume(vecBox.X, vecBox.Y, vecBox.Z, fVoxelMm);
        }
        catch (McpGuardException e)
        {
            System.Globalization.CultureInfo oInv = System.Globalization.CultureInfo.InvariantCulture;
            throw new McpGuardException(
                e.Message
                + string.Create(oInv, $" The scan measures {oScan.SizeMm.X:F1} x {oScan.SizeMm.Y:F1} x {oScan.SizeMm.Z:F1} mm,")
                + string.Create(oInv, $" and the cradle build spans {vecBox.X:F1} x {vecBox.Y:F1} x {vecBox.Z:F1} mm with its clearance and wall.")
                + $" The scan file was stored in the artifact store (scan_sha256 {oScan.ScanSha256}), as every imported scan is;"
                + " nothing was built and no run was recorded.", e);
        }
    }

    [McpServerTool(Name = "run_webcam_stand")]
    [Description("Run the webcam stand model: a printed stand that a webcam's own monitor clip closes on. No figure has a default, because webcams and printers differ: the four clip figures are measured on the real webcam, and the clearance has exactly one source per run. Either give gripClearanceMm, a typed number, or give all eight fit* parameters, and the clearance is read from the fit block of the user's machine record: one measurement, for that machine, material, nozzle, layer height, orientation and grade. Giving both, neither, or some of the eight is refused. A measurement that is missing, is for another key or orientation, or is past its valid_until on fitAsOf is refused, never replaced by a nearby one; then ask the user for a typed number or for the gauge to be printed and read. Do not estimate a measurement to make a call succeed. Deterministic: writes a content-addressed STL, a provenance sidecar and a ledger row.")]
    public static string RunWebcamStand(
        [Description("Width of the webcam's clip where it sits on a screen's top edge, mm. Measured on the webcam.")] double clipWidthMm,
        [Description("Thinnest edge the clip closes on and still holds, mm. Measured on the webcam.")] double clipMinGripMm,
        [Description("Thickest edge the clip opens to, mm. Measured on the webcam.")] double clipMaxGripMm,
        [Description("How far the clip's front lip reaches down the front of the edge it sits on, mm. Measured on the webcam.")] double clipFrontLipDepthMm,
        [Description("Which webcam the four clip figures were measured on, and how, e.g. the make and model, the tool, the date. Recorded in provenance as given. Required; blank is refused.")] string measuredFrom,
        [Description("Thickness of the rail the clip closes on, mm. Must lie between clipMinGripMm and clipMaxGripMm.")] double railThicknessMm,
        [Description("Height of the rail's top above the surface the stand rests on, mm.")] double railHeightMm,
        [Description("Width of each cheek beside the clip, mm.")] double cheekWidthMm,
        [Description("How far each cheek rises above the rail's top, mm.")] double cheekHeightMm,
        [Description("Base plate thickness, mm.")] double baseThicknessMm,
        [Description("Base plate width, mm. At least clipWidthMm + 2 gripClearanceMm + 2 cheekWidthMm.")] double baseWidthMm,
        [Description("Rail front face to the base's front edge, mm. The lens side.")] double baseFrontMm,
        [Description("Rail back face to the base's back edge, mm.")] double baseBackMm,
        [Description("Voxel size in mm. Required; no default. Refused when coarser than the model's resolution floor (see list_models).")] double voxelMm,
        [Description("Gap between the clip and each cheek, mm per side, as a typed number. Give this OR the eight fit* parameters, never both. Leaving it out does not mean a default: with no fit* parameters either, the call is refused.")] double? gripClearanceMm = null,
        [Description("Path to the user's OpenBuildCore machines.json, relative to the working root. One of the eight fit* parameters: give all eight to read the clearance from the machine record, or none.")] string? fitMachinesPath = null,
        [Description("machine_id of the printer in that file, exactly as the record spells it.")] string? fitMachineId = null,
        [Description("Material the stand will be printed in, as the fit entry spells it, e.g. pla.")] string? fitMaterial = null,
        [Description("Nozzle diameter the stand will be printed with, mm. Part of the fit entry's key.")] double? fitNozzleDiameterMm = null,
        [Description("Layer height the stand will be printed at, mm. Part of the fit entry's key.")] double? fitLayerHeightMm = null,
        [Description("Plane the notch's cross-section is printed in: xy, xz or yz. Standing as modelled, base on the bed, the notch is in xz; laid on its back it is in xy. A fit measured in one plane is not used for another.")] string? fitOrientation = null,
        [Description("Grade of fit wanted between clip and notch: press, snug, sliding or loose (examples/printer-fit-gauge/README.md says what each means). The notch needs a clearance above zero.")] string? fitGrade = null,
        [Description("The day this run is made on, written yyyy-MM-dd. The measurement is refused when this is after its valid_until. Required with the fit* parameters; the server does not read the clock.")] string? fitAsOf = null)
    {
        McpGuard.CheckVoxelSize((float)voxelMm);

        MachineFitClearance? oFit = OGripClearanceFit(
            gripClearanceMm, fitMachinesPath, fitMachineId, fitMaterial, fitNozzleDiameterMm,
            fitLayerHeightMm, fitOrientation, fitGrade, fitAsOf);

        WebcamStandParams oParams = new()
        {
            ClipWidthMm = (float)clipWidthMm,
            ClipMinGripMm = (float)clipMinGripMm,
            ClipMaxGripMm = (float)clipMaxGripMm,
            ClipFrontLipDepthMm = (float)clipFrontLipDepthMm,
            GripClearanceMm = oFit is null
                ? (float)gripClearanceMm!.Value
                : WebcamStandRun.FGripClearanceMm(oFit),
            RailThicknessMm = (float)railThicknessMm,
            RailHeightMm = (float)railHeightMm,
            CheekWidthMm = (float)cheekWidthMm,
            CheekHeightMm = (float)cheekHeightMm,
            BaseThicknessMm = (float)baseThicknessMm,
            BaseWidthMm = (float)baseWidthMm,
            BaseFrontMm = (float)baseFrontMm,
            BaseBackMm = (float)baseBackMm,
        };
        McpGuard.CheckVolume(
            WebcamStandModel.FOuterXMm(oParams),
            WebcamStandModel.FOuterYMm(oParams),
            WebcamStandModel.FOuterZMm(oParams),
            (float)voxelMm);

        // The model's own refusals are the useful part of a failed call: which
        // figure is wrong and why. Only McpGuardException's message reaches the
        // caller, so they are carried across in one.
        WebcamStandRunResult oResult;
        try
        {
            oResult = WebcamStandRun.Execute(
                oParams, measuredFrom, (float)voxelMm, StrArtifactsDir, StrLedgerPath,
                strCommit: BuildCommit.StrCurrent, oGripClearanceFit: oFit);
        }
        catch (Exception e) when (e is ArgumentException or ResolutionFloorException
            or GeometryValidationException)
        {
            throw new McpGuardException(e.Message);
        }

        if (oFit is null)
        {
            return StrJson(new
            {
                run_id = oResult.RunId,
                artifact_sha256 = oResult.ArtifactSha256,
                provenance_sha256 = oResult.ProvenanceSha256,
                artifact_path = oResult.ArtifactPath,
            });
        }

        // A linked run answers with the measurement it built with, so the
        // caller can tell the user the number and, above all, how_measured:
        // the record does not say which ladder a clearance was read on, and
        // that sentence is the only place a person can see it.
        return StrJson(new
        {
            run_id = oResult.RunId,
            artifact_sha256 = oResult.ArtifactSha256,
            provenance_sha256 = oResult.ProvenanceSha256,
            artifact_path = oResult.ArtifactPath,
            grip_clearance_fit = oFit.ORecorded(),
        });
    }

    /// <summary>
    /// The one source of the stand's clearance (ADR-0027): null when it is the
    /// typed number, the measurement when it is read from a machine record.
    /// Both, neither, and a fit named in part are refused here, before any
    /// file is opened, so the refusal names the parameters and not a record.
    /// </summary>
    private static MachineFitClearance? OGripClearanceFit(
        double? gripClearanceMm, string? fitMachinesPath, string? fitMachineId,
        string? fitMaterial, double? fitNozzleDiameterMm, double? fitLayerHeightMm,
        string? fitOrientation, string? fitGrade, string? fitAsOf)
    {
        (string StrName, bool BGiven)[] aFit =
        [
            (nameof(fitMachinesPath), fitMachinesPath is not null),
            (nameof(fitMachineId), fitMachineId is not null),
            (nameof(fitMaterial), fitMaterial is not null),
            (nameof(fitNozzleDiameterMm), fitNozzleDiameterMm is not null),
            (nameof(fitLayerHeightMm), fitLayerHeightMm is not null),
            (nameof(fitOrientation), fitOrientation is not null),
            (nameof(fitGrade), fitGrade is not null),
            (nameof(fitAsOf), fitAsOf is not null),
        ];
        string[] aGiven = [.. aFit.Where(o => o.BGiven).Select(o => o.StrName)];
        string[] aMissing = [.. aFit.Where(o => !o.BGiven).Select(o => o.StrName)];

        if (gripClearanceMm is not null && aGiven.Length > 0)
        {
            throw new McpGuardException(
                $"{WebcamStandModel.StrModelId}: the grip clearance was given twice: as the typed "
                + $"number gripClearanceMm and by {string.Join(", ", aGiven)}. A run takes its "
                + "clearance from exactly one source, so that its provenance can say which. Give "
                + "gripClearanceMm alone, or the eight fit* parameters alone.");
        }
        if (gripClearanceMm is null && aGiven.Length == 0)
        {
            throw new McpGuardException(
                $"{WebcamStandModel.StrModelId}: the grip clearance has no source. Give "
                + "gripClearanceMm, a typed number, or all eight fit* parameters to read it from "
                + "the machine record. There is no default clearance.");
        }
        if (gripClearanceMm is not null)
            return null;

        if (aMissing.Length > 0)
        {
            throw new McpGuardException(
                $"{WebcamStandModel.StrModelId}: the fit entry is named in part. Missing: "
                + $"{string.Join(", ", aMissing)}. A measurement is found by all of machine, "
                + "material, nozzle, layer height, orientation and grade, and judged against "
                + "the day given; none of them is filled in for the caller.");
        }

        if (!DateOnly.TryParseExact(
            fitAsOf, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.None, out DateOnly oAsOf))
        {
            throw new McpGuardException(
                $"{WebcamStandModel.StrModelId}: fitAsOf '{fitAsOf}' is not a day written "
                + "yyyy-MM-dd.");
        }

        string strMachines = McpGuard.StrResolveInsideRoot(StrRoot, fitMachinesPath!);
        try
        {
            return MachineFitClearance.ORead(strMachines, new MachineFitRequest
            {
                MachineId = fitMachineId!,
                Material = fitMaterial!,
                NozzleDiameterMm = fitNozzleDiameterMm!.Value,
                LayerHeightMm = fitLayerHeightMm!.Value,
                Orientation = fitOrientation!,
                Grade = fitGrade!,
                AsOf = oAsOf,
            });
        }
        catch (MachineFitException e)
        {
            // Only McpGuardException's message reaches the caller, and which
            // way the record failed is the whole of what the caller needs.
            throw new McpGuardException(e.Message);
        }
    }

    [McpServerTool(Name = "run_scan_bench_camera_plate")]
    [Description("Run the scan bench camera plate model: a printed plate that holds a camera by its tripod socket on a 2020 extrusion, with a rib that stops the camera turning. Every figure is required and none has a default: the rib's figures and the tripod screw's head are measured on the parts in hand, and the clearance comes from a fit record for the printer. Do not estimate a measurement to make a call succeed. Deterministic: writes a content-addressed STL, a provenance sidecar and a ledger row.")]
    public static string RunScanBenchCameraPlate(
        [Description("Width of the extrusion's face the plate lies on, mm. 2020 profile is 20.")] double profileWidthMm,
        [Description("Length of the plate along the extrusion, mm.")] double plateLengthMm,
        [Description("Thickness of the plate, mm.")] double plateThicknessMm,
        [Description("Nominal diameter of the two screws into the T-nuts, mm. M5 is 5.")] double frameScrewDiameterMm,
        [Description("Distance between the two frame screws' axes, along the extrusion, mm.")] double frameScrewSpacingMm,
        [Description("Nominal diameter of the screw into the camera's tripod socket, mm. A 1/4 inch screw is 6.35.")] double tripodScrewDiameterMm,
        [Description("Diameter of the tripod screw's head, mm. Measured on the screw in hand.")] double tripodHeadDiameterMm,
        [Description("Gap between each screw and its hole's wall, mm per side. From a fit record for this printer and material. Required; no default.")] double holeClearanceMm,
        [Description("The extrusion's edge to the tripod screw's axis, mm, in the plate's own plane. At least half the tripod screw's head.")] double reachMm,
        [Description("The tripod screw's axis to the arm's end, mm.")] double armEndMarginMm,
        [Description("Which way the rib runs: 'along_extrusion' or 'across_extrusion'. It follows the flat of the camera's lens mount. Required; anything else is refused.")] string ribAxis,
        [Description("The tripod screw's axis to the rib's bearing face, mm, signed. Measured on the camera: its socket's axis to the flat of its lens mount. Along the extrusion, positive is toward the arm's end; across it, positive is toward +Y.")] double ribFaceOffsetMm,
        [Description("Width of the rib, behind its bearing face, mm.")] double ribWidthMm,
        [Description("How far the rib rises above the plate's camera face, mm.")] double ribHeightMm,
        [Description("Which camera and which screw the figures were measured on, and how, e.g. the make and model, the tool, the date. Recorded in provenance as given. Required; blank is refused.")] string measuredFrom,
        [Description("Voxel size in mm. Required; no default. Refused when coarser than the model's resolution floor (see list_models).")] double voxelMm)
    {
        McpGuard.CheckVoxelSize((float)voxelMm);

        return StrScanBenchRun(() =>
        {
            ScanBenchCameraPlateParams oParams = new()
            {
                ProfileWidthMm = (float)profileWidthMm,
                PlateLengthMm = (float)plateLengthMm,
                PlateThicknessMm = (float)plateThicknessMm,
                FrameScrewDiameterMm = (float)frameScrewDiameterMm,
                FrameScrewSpacingMm = (float)frameScrewSpacingMm,
                TripodScrewDiameterMm = (float)tripodScrewDiameterMm,
                TripodHeadDiameterMm = (float)tripodHeadDiameterMm,
                HoleClearanceMm = (float)holeClearanceMm,
                ReachMm = (float)reachMm,
                ArmEndMarginMm = (float)armEndMarginMm,
                RibAxis = ScanBenchRun.ERibAxis(ribAxis),
                RibFaceOffsetMm = (float)ribFaceOffsetMm,
                RibWidthMm = (float)ribWidthMm,
                RibHeightMm = (float)ribHeightMm,
            };
            McpGuard.CheckVolume(
                ScanBenchCameraPlateModel.FOuterXMm(oParams),
                ScanBenchCameraPlateModel.FOuterYMm(oParams),
                ScanBenchCameraPlateModel.FOuterZMm(oParams),
                (float)voxelMm);
            return ScanBenchRun.ExecuteCameraPlate(
                oParams, measuredFrom, (float)voxelMm, StrArtifactsDir, StrLedgerPath, strCommit: BuildCommit.StrCurrent);
        });
    }

    [McpServerTool(Name = "run_scan_bench_pi_plate")]
    [Description("Run the scan bench Pi plate model: a printed plate that carries a Raspberry Pi on the outer face of a 2020 post, with a flange that closes the shroud's window round it. Every figure is required and none has a default: the board's hole pattern is measured on the board in hand, and the clearance comes from a fit record for the printer. Do not estimate a measurement to make a call succeed. Deterministic: writes a content-addressed STL, a provenance sidecar and a ledger row.")]
    public static string RunScanBenchPiPlate(
        [Description("Width of the post's face the plate lies on, mm. 2020 profile is 20.")] double profileWidthMm,
        [Description("Nominal diameter of the two screws into the T-nuts, mm. M5 is 5.")] double frameScrewDiameterMm,
        [Description("Distance between the two frame screws' axes, along the post, mm.")] double frameScrewSpacingMm,
        [Description("Width of the body, across the post, mm.")] double bodyWidthMm,
        [Description("Length of the body, along the post, mm.")] double bodyLengthMm,
        [Description("Depth of the body, from the flange to the post's face, mm. At least the shroud panel's thickness; not checked.")] double bodyDepthMm,
        [Description("How far the flange stands out round the body, mm.")] double flangeWidthMm,
        [Description("Thickness of the flange, mm.")] double flangeThicknessMm,
        [Description("Distance between the board's mounting holes across the post, mm. Measured on the board.")] double boardHolePitchXMm,
        [Description("Distance between the board's mounting holes along the post, mm. Measured on the board.")] double boardHolePitchYMm,
        [Description("Centre of the hole pattern from the post's centre line, mm, signed.")] double boardOffsetXMm,
        [Description("Centre of the hole pattern from the body's middle, along the post, mm, signed.")] double boardOffsetYMm,
        [Description("Nominal diameter of the screws that hold the four standoffs, mm.")] double standoffScrewDiameterMm,
        [Description("Gap between each screw and its hole's wall, mm per side. From a fit record for this printer and material. Required; no default.")] double holeClearanceMm,
        [Description("Centre of the cable slot from the post's centre line, mm, signed. The slot must lie beside the post, not under it.")] double cableSlotCentreXMm,
        [Description("Centre of the cable slot from the body's middle, along the post, mm, signed.")] double cableSlotCentreYMm,
        [Description("Width of the cable slot, across the post, mm.")] double cableSlotWidthMm,
        [Description("Length of the cable slot, along the post, mm.")] double cableSlotLengthMm,
        [Description("Which board the hole pattern was measured on, and how, e.g. the make and model, the tool, the date. Recorded in provenance as given. Required; blank is refused.")] string measuredFrom,
        [Description("Voxel size in mm. Required; no default. Refused when coarser than the model's resolution floor (see list_models).")] double voxelMm)
    {
        McpGuard.CheckVoxelSize((float)voxelMm);

        return StrScanBenchRun(() =>
        {
            ScanBenchPiPlateParams oParams = new()
            {
                ProfileWidthMm = (float)profileWidthMm,
                FrameScrewDiameterMm = (float)frameScrewDiameterMm,
                FrameScrewSpacingMm = (float)frameScrewSpacingMm,
                BodyWidthMm = (float)bodyWidthMm,
                BodyLengthMm = (float)bodyLengthMm,
                BodyDepthMm = (float)bodyDepthMm,
                FlangeWidthMm = (float)flangeWidthMm,
                FlangeThicknessMm = (float)flangeThicknessMm,
                BoardHolePitchXMm = (float)boardHolePitchXMm,
                BoardHolePitchYMm = (float)boardHolePitchYMm,
                BoardOffsetXMm = (float)boardOffsetXMm,
                BoardOffsetYMm = (float)boardOffsetYMm,
                StandoffScrewDiameterMm = (float)standoffScrewDiameterMm,
                HoleClearanceMm = (float)holeClearanceMm,
                CableSlotCentreXMm = (float)cableSlotCentreXMm,
                CableSlotCentreYMm = (float)cableSlotCentreYMm,
                CableSlotWidthMm = (float)cableSlotWidthMm,
                CableSlotLengthMm = (float)cableSlotLengthMm,
            };
            McpGuard.CheckVolume(
                ScanBenchPiPlateModel.FOuterXMm(oParams),
                ScanBenchPiPlateModel.FOuterYMm(oParams),
                ScanBenchPiPlateModel.FOuterZMm(oParams),
                (float)voxelMm);
            return ScanBenchRun.ExecutePiPlate(
                oParams, measuredFrom, (float)voxelMm, StrArtifactsDir, StrLedgerPath, strCommit: BuildCommit.StrCurrent);
        });
    }

    [McpServerTool(Name = "run_scan_bench_foot")]
    [Description("Run the scan bench foot model: a printed shoe for the bottom of a 2020 upright, with a sole under its end and a slotted hole in each of two walls. Every figure is required and none has a default. Do not estimate a figure to make a call succeed. Deterministic: writes a content-addressed STL, a provenance sidecar and a ledger row.")]
    public static string RunScanBenchFoot(
        [Description("Width of the square extrusion the foot wraps, mm. 2020 profile is 20.")] double profileWidthMm,
        [Description("Thickness of each of the two walls, mm.")] double wallThicknessMm,
        [Description("How far the walls rise above the sole's top, mm.")] double wallHeightMm,
        [Description("Thickness of the sole under the upright's end, mm.")] double soleThicknessMm,
        [Description("Nominal diameter of the screws into the T-nuts, mm. M5 is 5.")] double frameScrewDiameterMm,
        [Description("Gap between each screw and its hole's wall, mm per side. From a fit record for this printer and material. Required; no default.")] double holeClearanceMm,
        [Description("Height of the lower end of each slot above the sole's top, mm: the screw's axis at the bottom of its slot.")] double slotLowMm,
        [Description("How far the screw's axis can move up its slot, mm. Must be > 0.")] double slotTravelMm,
        [Description("Voxel size in mm. Required; no default. Refused when coarser than the model's resolution floor (see list_models).")] double voxelMm)
    {
        McpGuard.CheckVoxelSize((float)voxelMm);

        return StrScanBenchRun(() =>
        {
            ScanBenchFootParams oParams = new()
            {
                ProfileWidthMm = (float)profileWidthMm,
                WallThicknessMm = (float)wallThicknessMm,
                WallHeightMm = (float)wallHeightMm,
                SoleThicknessMm = (float)soleThicknessMm,
                FrameScrewDiameterMm = (float)frameScrewDiameterMm,
                HoleClearanceMm = (float)holeClearanceMm,
                SlotLowMm = (float)slotLowMm,
                SlotTravelMm = (float)slotTravelMm,
            };
            McpGuard.CheckVolume(
                ScanBenchFootModel.FOuterXMm(oParams),
                ScanBenchFootModel.FOuterYMm(oParams),
                ScanBenchFootModel.FOuterZMm(oParams),
                (float)voxelMm);
            return ScanBenchRun.ExecuteFoot(
                oParams, (float)voxelMm, StrArtifactsDir, StrLedgerPath, strCommit: BuildCommit.StrCurrent);
        });
    }

    [McpServerTool(Name = "run_scan_bench_washer")]
    [Description("Run the scan bench washer model: a flat printed disc with one screw hole, which spreads a screw's head over a foam board panel. Every figure is required and none has a default. Deterministic: writes a content-addressed STL, a provenance sidecar and a ledger row.")]
    public static string RunScanBenchWasher(
        [Description("Outside diameter, mm.")] double outerDiameterMm,
        [Description("Thickness, mm.")] double thicknessMm,
        [Description("Nominal diameter of the screw through it, mm. M5 is 5.")] double screwDiameterMm,
        [Description("Gap between each screw and its hole's wall, mm per side. From a fit record for this printer and material. Required; no default.")] double holeClearanceMm,
        [Description("Voxel size in mm. Required; no default. Refused when coarser than the model's resolution floor (see list_models).")] double voxelMm)
    {
        McpGuard.CheckVoxelSize((float)voxelMm);

        return StrScanBenchRun(() =>
        {
            ScanBenchWasherParams oParams = new()
            {
                OuterDiameterMm = (float)outerDiameterMm,
                ThicknessMm = (float)thicknessMm,
                ScrewDiameterMm = (float)screwDiameterMm,
                HoleClearanceMm = (float)holeClearanceMm,
            };
            McpGuard.CheckVolume(
                ScanBenchWasherModel.FOuterXMm(oParams),
                ScanBenchWasherModel.FOuterYMm(oParams),
                ScanBenchWasherModel.FOuterZMm(oParams),
                (float)voxelMm);
            return ScanBenchRun.ExecuteWasher(
                oParams, (float)voxelMm, StrArtifactsDir, StrLedgerPath, strCommit: BuildCommit.StrCurrent);
        });
    }

    [McpServerTool(Name = "run_module_plate")]
    [Description("Run the module plate model (ADR-0028): a flat plate with one post under each mounting hole a board's parts registry record lists, and a bore through each post and the plate for a screw put in from above and held by a nut under the plate. The board's outline and holes are read from the server's own parts registry, never from a path the caller names; a board whose record has no attributes.pcb_outline is refused. Every other figure is required and none has a default. Deterministic: writes a content-addressed STL, a provenance sidecar recording the board's figures, the registry file's SHA-256 and the registry's commit, and a ledger row.")]
    public static string RunModulePlate(
        [Description("Registry id of the board, namespace/name, e.g. electronic/<name>. Its record must carry attributes.pcb_outline cited to an Eagle .brd file.")] string partId,
        [Description("Thickness of the plate, mm.")] double plateThicknessMm,
        [Description("Plate beyond the board's outline on each side, mm. 0 gives a plate the board's size.")] double marginMm,
        [Description("Height of each post above the plate, mm: the gap under the board. The registry states no component height, so this is the caller's figure.")] double postHeightMm,
        [Description("Outside diameter of each post, mm. Must be wider than the bore and than every hole's drill.")] double postDiameterMm,
        [Description("Nominal diameter of the screws, mm. M2.5 is 2.5. Refused when wider than a hole's drill.")] double screwDiameterMm,
        [Description("Gap between each screw and its bore's wall, mm per side. From a fit record for this printer and material. Required; no default.")] double holeClearanceMm,
        [Description("Voxel size in mm. Required; no default. Refused when coarser than the model's resolution floor (see list_models).")] double voxelMm)
    {
        McpGuard.CheckVoxelSize((float)voxelMm);

        // The registry is the server's, not the caller's: the sibling registry
        // lies outside the root, so a path guard would refuse the one registry
        // that has outlines, and a caller-named path is a wider surface (ADR-0028).
        List<string> aErrors = [];
        PcbOutline oBoard = PartsRegistry.OLoadPcbOutline(StrPartsDir, partId, aErrors)
            ?? throw new McpGuardException(string.Join(" ", aErrors));

        return StrScanBenchRun(() =>
        {
            ModulePlateParams oParams = new()
            {
                Board = oBoard,
                PlateThicknessMm = (float)plateThicknessMm,
                MarginMm = (float)marginMm,
                PostHeightMm = (float)postHeightMm,
                PostDiameterMm = (float)postDiameterMm,
                ScrewDiameterMm = (float)screwDiameterMm,
                HoleClearanceMm = (float)holeClearanceMm,
            };
            McpGuard.CheckVolume(
                ModulePlateModel.FOuterXMm(oParams),
                ModulePlateModel.FOuterYMm(oParams),
                ModulePlateModel.FOuterZMm(oParams),
                (float)voxelMm);
            return ModulePlateRun.Execute(
                oParams, (float)voxelMm, StrArtifactsDir, StrLedgerPath, strCommit: BuildCommit.StrCurrent);
        });
    }

    /// <summary>
    /// What the four scan bench tools and the module plate share, all five
    /// returning a <see cref="ScanBenchRunResult"/>. A model's own refusal says which
    /// figure is wrong and why, and only McpGuardException's message reaches
    /// the caller, so the refusal is carried across in one.
    /// </summary>
    private static string StrScanBenchRun(Func<ScanBenchRunResult> fnRun)
    {
        ScanBenchRunResult oResult;
        try
        {
            oResult = fnRun();
        }
        catch (Exception e) when (e is ArgumentException or ResolutionFloorException
            or GeometryValidationException)
        {
            throw new McpGuardException(e.Message);
        }

        return StrJson(new
        {
            run_id = oResult.RunId,
            artifact_sha256 = oResult.ArtifactSha256,
            provenance_sha256 = oResult.ProvenanceSha256,
            artifact_path = oResult.ArtifactPath,
        });
    }

    [McpServerTool(Name = "run_printer_fit_gauge")]
    [Description("Run the printer fit gauge model: one plate, printed in a stated orientation, from which a user reads one entry of a machine record's fit block (an outer offset, an inner offset, and a clearance for a press, snug, sliding and loose fit). Column n stands for the clearance per side clearanceStartMm + n * clearanceStepMm and carries n + 1 tally dots, a hole for a real pin, a notch for a real plate edge and, in xy only, a peg for a real hole. Every figure is required and none has a default: the probe sizes are measured on the parts in hand. Do not estimate a measurement to make a call succeed. The run draws the gauge and records no reading; a fit entry exists only after the print is read. Deterministic: writes a content-addressed STL, a provenance sidecar that lists every column's clearance and drawn sizes, and a ledger row.")]
    public static string RunPrinterFitGauge(
        [Description("The plane the fitted cross-sections are printed in: xy (the plate lies flat), xz or yz (it stands on its bottom edge, along X or along Y). This is the orientation key of the fit entry.")] string orientation,
        [Description("Diameter of the real cylinder tried in the holes, mm. Measured on the part.")] double probePinDiameterMm,
        [Description("Thickness of the real plate edge tried in the notches, mm. Measured on the part.")] double probePlateThicknessMm,
        [Description("Diameter of the real hole tried on the pegs, mm, measured on the part; null for a gauge with no pegs. Refused in xz and yz.")] double? probeHoleDiameterMm,
        [Description("How far each peg stands above the plate, mm; null exactly when probeHoleDiameterMm is null.")] double? pegHeightMm,
        [Description("Which real parts the probe sizes were measured on, and how, e.g. the part, the tool, the date. Recorded in provenance as given. Required; blank is refused.")] string measuredFrom,
        [Description("Clearance per side of column 0, mm. May be negative: an interference.")] double clearanceStartMm,
        [Description("Clearance per side added from one column to the next, mm.")] double clearanceStepMm,
        [Description("Number of columns, 2 to 9.")] int rungCount,
        [Description("Thickness of the gauge's plate, mm: the depth of every hole and notch.")] double plateThicknessMm,
        [Description("Solid left between neighbouring features and between a feature and an edge, mm.")] double wallMm,
        [Description("How far each notch runs in from the plate's top edge, mm.")] double notchDepthMm,
        [Description("Diameter of one tally dot, mm.")] double tallyDotMm,
        [Description("Drawn width of the square reference window and the square reference tongue, mm.")] double referenceWidthMm,
        [Description("Depth of the foot an upright gauge stands on, mm, more than plateThicknessMm; null in xy, required in xz and yz.")] double? footDepthMm,
        [Description("Height of that foot up the plate, mm; null exactly when footDepthMm is null.")] double? footHeightMm,
        [Description("Voxel size in mm. Required; no default. Refused when coarser than the model's resolution floor (see list_models).")] double voxelMm)
    {
        McpGuard.CheckVoxelSize((float)voxelMm);

        PrinterFitGaugeParams oParams = new()
        {
            Orientation = orientation,
            ProbePinDiameterMm = (float)probePinDiameterMm,
            ProbePlateThicknessMm = (float)probePlateThicknessMm,
            ProbeHoleDiameterMm = (float?)probeHoleDiameterMm,
            PegHeightMm = (float?)pegHeightMm,
            ClearanceStartMm = (float)clearanceStartMm,
            ClearanceStepMm = (float)clearanceStepMm,
            RungCount = rungCount,
            PlateThicknessMm = (float)plateThicknessMm,
            WallMm = (float)wallMm,
            NotchDepthMm = (float)notchDepthMm,
            TallyDotMm = (float)tallyDotMm,
            ReferenceWidthMm = (float)referenceWidthMm,
            FootDepthMm = (float?)footDepthMm,
            FootHeightMm = (float?)footHeightMm,
        };

        // The model's own refusals are the useful part of a failed call: which
        // figure is wrong and why. Only McpGuardException's message reaches the
        // caller, so they are carried across in one. The parameters are checked
        // before the volume guard because this model's outer dimensions are not
        // defined for a set it refuses (an upright gauge with no foot).
        PrinterFitGaugeRunResult oResult;
        try
        {
            PrinterFitGaugeModel.ValidateParams(oParams);
            McpGuard.CheckVolume(
                PrinterFitGaugeModel.FOuterXMm(oParams),
                PrinterFitGaugeModel.FOuterYMm(oParams),
                PrinterFitGaugeModel.FOuterZMm(oParams),
                (float)voxelMm);

            oResult = PrinterFitGaugeRun.Execute(
                oParams, measuredFrom, (float)voxelMm, StrArtifactsDir, StrLedgerPath,
                strCommit: BuildCommit.StrCurrent);
        }
        catch (Exception e) when (e is ArgumentException or ResolutionFloorException
            or GeometryValidationException)
        {
            throw new McpGuardException(e.Message);
        }

        return StrJson(new
        {
            run_id = oResult.RunId,
            artifact_sha256 = oResult.ArtifactSha256,
            provenance_sha256 = oResult.ProvenanceSha256,
            artifact_path = oResult.ArtifactPath,
        });
    }

    [McpServerTool(Name = "handoff_to_studio")]
    [Description("Stage a run's artifact for fabrication and, if sliced G-code is named, PROPOSE the print to AdvancedStudio. This never starts a print: a human approves in the studio dashboard. This server has no approval tool. The studio's address is set by the operator, not by the caller.")]
    public static string HandoffToStudio(
        [Description("Ledger run id to hand off.")] long runId,
        [Description("Staging directory for the STL, relative to the working root.")] string stageDir,
        [Description("Optional: filename of already-sliced G-code on the printer, a relative path such as 'part.gcode' or 'jobs/part.gcode'. Omit to stage only.")] string? gcodeFilename = null)
    {
        // The address is the operator's (ADR-0025), read before anything is
        // staged so a misconfigured server refuses without side effects.
        string strStudioUrl = StudioConfig.StrFromEnvironment();
        string strStage = McpGuard.StrResolveInsideRoot(StrRoot, stageDir);
        HandoffResult oResult;
        try
        {
            oResult = StudioHandoff.Execute(
                StrArtifactsDir, StrLedgerPath, runId, strStage, strStudioUrl,
                gcodeFilename, bOffline: false);
        }
        catch (StudioUnreachableException e)
        {
            // The handoff states the fact; the advice is this route's. This
            // tool has no offline argument, so it does not pass on the command
            // line's "--offline" (ADR-0033).
            throw new McpGuardException(
                e.Message + " The operator starts studio-core; this tool has no offline mode. " +
                "Call again when the studio answers.", e);
        }
        catch (HandoffException e)
        {
            // The SDK passes a caller only an McpException's message. A refused
            // filename, an unknown run or the studio's refusal is something the
            // caller can correct, so it gets the reason.
            throw new McpGuardException(e.Message, e);
        }

        return StrJson(new
        {
            handoff_id = oResult.HandoffId,
            status = oResult.Status,
            staged_path = oResult.StagedStlPath,
            proposal_id = oResult.ProposalId,
            will_run = oResult.WillRun,
            // Where it went. The tool takes no address: a call that names
            // one is refused before it reaches here (ADR-0029).
            studio_url = strStudioUrl,
            note = oResult.ProposalId.Length > 0
                ? "Proposed only. A human must approve it in the AdvancedStudio dashboard."
                : "Staged only. Slice it, then call again with gcodeFilename to propose the print.",
        });
    }
}
