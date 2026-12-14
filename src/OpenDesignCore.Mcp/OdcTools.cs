using System.ComponentModel;
using System.Text.Json;
using ModelContextProtocol.Server;
using OpenDesignCore.Data;
using OpenDesignCore.Import;
using OpenDesignCore.Models;
using OpenDesignCore.Provenance;
using OpenDesignCore.Runs;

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
    [Description("List the geometry models this engine has, with their parameters and resolution-floor rule. `run_tool` names the tool that runs each one, or is null for models this server cannot run — those are CLI-only and are listed anyway so their absence is visible rather than silent.")]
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
                + "grip_clearance_mm is the gap each side between clip and cheek, from a fit record.",
            parameters = new[]
            {
                "clip_width_mm", "clip_min_grip_mm", "clip_max_grip_mm", "clip_front_lip_depth_mm",
                "measured_from", "grip_clearance_mm", "rail_thickness_mm", "rail_height_mm",
                "cheek_width_mm", "cheek_height_mm", "base_thickness_mm", "base_width_mm",
                "base_front_mm", "base_back_mm", "voxel_mm",
            },
            resolution_floor = "min(grip_clearance_mm, min(cheek_width_mm, rail_thickness_mm, base_thickness_mm) / 2)",
            run_tool = (string?)"run_webcam_stand",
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
    [Description("List recorded model runs from the provenance ledger, newest last.")]
    public static string ListRuns([Description("Maximum rows to return (default 20).")] int limit = 20)
    {
        using Ledger oLedger = new(StrLedgerPath);
        return StrJson(oLedger.ARuns().TakeLast(Math.Clamp(limit, 1, 200)).Select(o => new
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
            StrArtifactsDir, StrLedgerPath, strCommit: "mcp");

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
        [Description("How the mesh came to exist: 'cad-export' (units authoritative), 'metrology-scan' (instrument established scale), or 'photogrammetry' (scale-free — requires scaleReference). Required; no default.")] string scanOrigin = "",
        [Description("What established absolute scale, as '<length-mm>:<what was measured, and how>', e.g. '10.0:gauge block across the turntable, digital caliper'. Required for photogrammetry; refused for cad-export.")] string scaleReference = "",
        [Description("What that reference spans in the mesh file's own coordinates, before units. Required for photogrammetry — it and the reference's length DERIVE the scale, so no scale is taken separately. Refused for other origins.")] double scaleReferenceSpan = 0,
        [Description("Clearance around the scan per side in mm (default 0.40).")] double clearanceMm = 0.40,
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
                : ScaleReference.OParse(
                    scaleReference,
                    scaleReferenceSpan > 0 ? scaleReferenceSpan : null);
            ScanProvenance.Validate(eOrigin, oScaleRef);
        }
        catch (ImportValidationException e)
        {
            throw new McpGuardException(e.Message);
        }

        string strStl = McpGuard.StrResolveInsideRoot(StrRoot, stlPath);
        CradleRunResult oResult = CradleRun.Execute(
            strStl, eUnits, 1.0f, eOrigin, oScaleRef, (float)voxelMm, (float)clearanceMm,
            (float)wallMm, (float)splitFraction, StrArtifactsDir, StrLedgerPath, strCommit: "mcp");

        return StrJson(new
        {
            run_id = oResult.RunId,
            scan_sha256 = oResult.ScanSha256,
            artifact_sha256 = oResult.ArtifactSha256,
            provenance_sha256 = oResult.ProvenanceSha256,
            artifact_path = oResult.ArtifactPath,
        });
    }

    [McpServerTool(Name = "run_webcam_stand")]
    [Description("Run the webcam stand model: a printed stand that a webcam's own monitor clip closes on. Every figure is required and none has a default, because webcams differ: the four clip figures are measured on the real webcam, and the clearance comes from a fit record for the printer. Do not estimate a measurement to make a call succeed. Deterministic: writes a content-addressed STL, a provenance sidecar and a ledger row.")]
    public static string RunWebcamStand(
        [Description("Width of the webcam's clip where it sits on a screen's top edge, mm. Measured on the webcam.")] double clipWidthMm,
        [Description("Thinnest edge the clip closes on and still holds, mm. Measured on the webcam.")] double clipMinGripMm,
        [Description("Thickest edge the clip opens to, mm. Measured on the webcam.")] double clipMaxGripMm,
        [Description("How far the clip's front lip reaches down the front of the edge it sits on, mm. Measured on the webcam.")] double clipFrontLipDepthMm,
        [Description("Which webcam the four clip figures were measured on, and how, e.g. the make and model, the tool, the date. Recorded in provenance as given. Required; blank is refused.")] string measuredFrom,
        [Description("Gap between the clip and each cheek, mm per side. From a fit record for this printer and material. Required; no default.")] double gripClearanceMm,
        [Description("Thickness of the rail the clip closes on, mm. Must lie between clipMinGripMm and clipMaxGripMm.")] double railThicknessMm,
        [Description("Height of the rail's top above the surface the stand rests on, mm.")] double railHeightMm,
        [Description("Width of each cheek beside the clip, mm.")] double cheekWidthMm,
        [Description("How far each cheek rises above the rail's top, mm.")] double cheekHeightMm,
        [Description("Base plate thickness, mm.")] double baseThicknessMm,
        [Description("Base plate width, mm. At least clipWidthMm + 2 gripClearanceMm + 2 cheekWidthMm.")] double baseWidthMm,
        [Description("Rail front face to the base's front edge, mm. The lens side.")] double baseFrontMm,
        [Description("Rail back face to the base's back edge, mm.")] double baseBackMm,
        [Description("Voxel size in mm. Required; no default. Refused when coarser than the model's resolution floor (see list_models).")] double voxelMm)
    {
        McpGuard.CheckVoxelSize((float)voxelMm);

        WebcamStandParams oParams = new()
        {
            ClipWidthMm = (float)clipWidthMm,
            ClipMinGripMm = (float)clipMinGripMm,
            ClipMaxGripMm = (float)clipMaxGripMm,
            ClipFrontLipDepthMm = (float)clipFrontLipDepthMm,
            GripClearanceMm = (float)gripClearanceMm,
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
                strCommit: "mcp");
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
        catch (HandoffException e)
        {
            // The SDK passes a caller only an McpException's message. A refused
            // filename, an unknown run or the studio's refusal is something the
            // caller can correct, so it gets the reason.
            throw new McpGuardException(e.Message);
        }

        return StrJson(new
        {
            handoff_id = oResult.HandoffId,
            status = oResult.Status,
            staged_path = oResult.StagedStlPath,
            proposal_id = oResult.ProposalId,
            will_run = oResult.WillRun,
            // Where it went, so a caller that tried to name an address (the SDK
            // drops that argument unseen) can see it was not used.
            studio_url = strStudioUrl,
            note = oResult.ProposalId.Length > 0
                ? "Proposed only. A human must approve it in the AdvancedStudio dashboard."
                : "Staged only. Slice it, then call again with gcode_filename to propose the print.",
        });
    }
}
