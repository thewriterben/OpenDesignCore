using System.Globalization;
using OpenDesignCore.Models;
using OpenDesignCore.Provenance;
using OpenDesignCore.Verification;
using PicoGK;

namespace OpenDesignCore.Runs;

public sealed record WebcamStandRunResult
{
    public required long RunId { get; init; }
    public required string ArtifactSha256 { get; init; }
    public required string ProvenanceSha256 { get; init; }
    public required string ArtifactPath { get; init; }
    public required ArtifactGeometry Geometry { get; init; }
}

/// <summary>
/// Produces a stand for one webcam, from that webcam's measured clip.
///
/// <para>
/// The sidecar carries what the model cannot know: which webcam the four clip
/// figures were taken from. The model has no default set, so the numbers alone
/// say nothing about where they came from, and a stand that does not fit is
/// only diagnosable if the print can be traced to the measurement behind it.
/// </para>
/// </summary>
public static class WebcamStandRun
{
    /// <param name="strMeasuredFrom">
    /// Which webcam the clip figures were measured on, and how. Recorded as
    /// given; refused when blank, because a blank one is a stand for no
    /// particular webcam.
    /// </param>
    /// <param name="oGripClearanceFit">
    /// The machine record measurement the grip clearance was read from, or
    /// null when the clearance is a typed number. When given, the clearance in
    /// <paramref name="oParams"/> must be that measurement's value: the run
    /// records the measurement as the clearance's source, and a sidecar that
    /// named a measurement the geometry did not use would be worse than one
    /// that named none (ADR-0027).
    /// </param>
    public static WebcamStandRunResult Execute(
        WebcamStandParams oParams,
        string strMeasuredFrom,
        float fVoxelSizeMm,
        string strArtifactsDir,
        string strLedgerPath,
        string strCommit,
        MachineFitClearance? oGripClearanceFit = null)
    {
        if (string.IsNullOrWhiteSpace(strMeasuredFrom))
        {
            throw new ArgumentException(
                $"{WebcamStandModel.StrModelId}: measured-from is blank. Say which webcam the "
                + "clip figures were measured on and how; the model keeps no default webcam.");
        }

        if (oGripClearanceFit is not null)
        {
            if (!(oGripClearanceFit.ValueMm > 0))
            {
                throw new ArgumentException(
                    $"{WebcamStandModel.StrModelId}: the machine record's "
                    + $"'{oGripClearanceFit.Grade}' clearance is {oGripClearanceFit.ValueMmAsWritten} "
                    + "mm per side, which is no gap or an interference. The notch takes a clip "
                    + "that is lifted in and out, so its clearance must be above zero. Name a "
                    + "grade whose measured clearance is.");
            }
            if (oParams.GripClearanceMm != FGripClearanceMm(oGripClearanceFit))
            {
                throw new ArgumentException(
                    $"{WebcamStandModel.StrModelId}: the grip clearance to build with is "
                    + $"{oParams.GripClearanceMm} mm and the machine record measurement named as "
                    + $"its source says {oGripClearanceFit.ValueMmAsWritten} mm. A run records "
                    + "one source for the clearance and builds with that source's number.");
            }
        }

        byte[] abStl;
        ArtifactGeometry oGeometry;
        using (OdcLibrary oLib = new(fVoxelSizeMm))
        {
            Voxels voxStand = WebcamStandModel.VoxBuild(oLib, oParams, fVoxelSizeMm);
            WebcamStandModel.Validate(voxStand, oParams, fVoxelSizeMm);

            Mesh mshStand = voxStand.mshAsMesh();
            if (mshStand.nTriangleCount() == 0)
                throw new GeometryValidationException("Meshing produced zero triangles.");

            oGeometry = ArtifactGeometry.OMeasure(mshStand, voxStand);

            string strTmp = Path.Combine(Path.GetTempPath(), $"odc-{Guid.NewGuid():N}.stl");
            try
            {
                mshStand.SaveToStlFile(strTmp, Mesh.EStlUnit.MM);
                abStl = File.ReadAllBytes(strTmp);
            }
            finally
            {
                if (File.Exists(strTmp))
                    File.Delete(strTmp);
            }
        }

        string strArtifactHash = ArtifactStore.StrStore(strArtifactsDir, abStl, ".stl");

        Dictionary<string, object?> oInputs = new()
        {
            ["clip_width_mm"] = StrF2(oParams.ClipWidthMm),
            ["clip_min_grip_mm"] = StrF2(oParams.ClipMinGripMm),
            ["clip_max_grip_mm"] = StrF2(oParams.ClipMaxGripMm),
            ["clip_front_lip_depth_mm"] = StrF2(oParams.ClipFrontLipDepthMm),
            ["measured_from"] = strMeasuredFrom.Trim(),
            ["grip_clearance_mm"] = StrF2(oParams.GripClearanceMm),
            ["rail_thickness_mm"] = StrF2(oParams.RailThicknessMm),
            ["rail_height_mm"] = StrF2(oParams.RailHeightMm),
            ["cheek_width_mm"] = StrF2(oParams.CheekWidthMm),
            ["cheek_height_mm"] = StrF2(oParams.CheekHeightMm),
            ["base_thickness_mm"] = StrF2(oParams.BaseThicknessMm),
            ["base_width_mm"] = StrF2(oParams.BaseWidthMm),
            ["base_front_mm"] = StrF2(oParams.BaseFrontMm),
            ["base_back_mm"] = StrF2(oParams.BaseBackMm),
        };
        // Present only on a run whose clearance was read from a machine record.
        // A run given a typed number writes the sidecar it always wrote, byte
        // for byte, so the block's absence says "typed" (ADR-0027).
        if (oGripClearanceFit is not null)
            oInputs["grip_clearance_fit"] = oGripClearanceFit.ORecorded();

        Dictionary<string, object?> oSidecar = new()
        {
            ["schema"] = "odc/provenance/0.2",
            ["model"] = WebcamStandModel.StrModelId,
            ["voxel_size_mm"] = StrF4(fVoxelSizeMm),
            ["inputs"] = oInputs,
            // What the inputs come to. The notch is the fit-critical feature:
            // it is the figure to hold a caliper against on the print.
            ["derived"] = new Dictionary<string, object?>
            {
                ["notch_width_mm"] = StrF2(WebcamStandModel.FNotchWidthMm(oParams)),
                ["mast_width_mm"] = StrF2(WebcamStandModel.FMastWidthMm(oParams)),
                ["outer_x_mm"] = StrF2(WebcamStandModel.FOuterXMm(oParams)),
                ["outer_y_mm"] = StrF2(WebcamStandModel.FOuterYMm(oParams)),
                ["outer_z_mm"] = StrF2(WebcamStandModel.FOuterZMm(oParams)),
                ["resolution_floor_mm"] = StrF4(WebcamStandModel.FResolutionFloorMm(oParams)),
            },
            ["versions"] = new Dictionary<string, object?>
            {
                ["tool"] = EnclosureRun.StrToolVersion,
                ["picogk"] = EnclosureRun.StrPicoGKVersion,
                ["shapekernel"] = EnclosureRun.StrShapeKernelTag,
            },
            ["commit"] = strCommit,
            ["artifact"] = oGeometry.OArtifactBlock(strArtifactHash),
            ["caveats"] = new List<object?>
            {
                "The clip figures and measured_from are recorded AS GIVEN. Nothing here "
                    + "checks that they were measured, or measured on that webcam.",
                oGripClearanceFit is null
                    ? "What holds the webcam is its own clip closing on the rail. The only printed "
                        + "fit is the notch between the cheeks: clip width plus grip_clearance_mm "
                        + "each side. That gap is a property of the printer, material and "
                        + "orientation, and this run does not know where its value came from."
                    : "What holds the webcam is its own clip closing on the rail. The only printed "
                        + "fit is the notch between the cheeks: clip width plus grip_clearance_mm "
                        + "each side. That gap was READ from the machine record measurement in "
                        + "grip_clearance_fit, for the machine, material, nozzle, layer height and "
                        + "orientation the caller named, and judged against the day the caller "
                        + "gave as as_of. Nothing here checks that this stand is printed on that "
                        + "machine, in that material, at that layer height or lying that way, or "
                        + "that as_of is the day the run was made. Nor that the measurement suits "
                        + "this joint: the record keeps one clearance per grade and does not say "
                        + "which ladder of the gauge or which size of feature it was read on, "
                        + "and a notch around a webcam's clip is not a gauge's part. how_measured "
                        + "is the only account of that; read it.",
                "Whether the stand stays upright is NOT checked. The webcam's mass and how "
                    + "far it hangs in front of the rail are not inputs; base_front_mm and "
                    + "base_back_mm are the caller's judgement.",
                "The clip's rear foot is not modelled. The mast's back face is flat down to "
                    + "the base, so the foot rests on the mast wherever it reaches.",
            },
        };

        byte[] abSidecar = CanonicalJson.Serialize(oSidecar);
        string strProvenanceHash = ArtifactStore.StrStore(strArtifactsDir, abSidecar, ".provenance.json");

        using Ledger oLedger = new(strLedgerPath);
        long nRunId = oLedger.NAppend(new RunRecord
        {
            CreatedUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture),
            Model = WebcamStandModel.StrModelId,
            VoxelSizeMm = StrF4(fVoxelSizeMm),
            InputsJson = System.Text.Encoding.ASCII.GetString(
                CanonicalJson.Serialize(oSidecar["inputs"])),
            VersionsJson = System.Text.Encoding.ASCII.GetString(
                CanonicalJson.Serialize(oSidecar["versions"])),
            ArtifactSha256 = strArtifactHash,
            ProvenanceSha256 = strProvenanceHash,
            Passed = true,
        });

        return new WebcamStandRunResult
        {
            RunId = nRunId,
            ArtifactSha256 = strArtifactHash,
            ProvenanceSha256 = strProvenanceHash,
            ArtifactPath = ArtifactStore.StrPathFor(strArtifactsDir, strArtifactHash, ".stl"),
            Geometry = oGeometry,
        };
    }

    /// <summary>
    /// The clearance a run builds with when it is read from a machine record:
    /// the measurement's value as the model's own single-precision figure.
    /// One place, so the number a caller builds with and the number
    /// <see cref="Execute"/> checks it against cannot be rounded differently.
    /// </summary>
    public static float FGripClearanceMm(MachineFitClearance oFit) => (float)oFit.ValueMm;

    private static string StrF2(double f) => f.ToString("F2", CultureInfo.InvariantCulture);
    private static string StrF4(double f) => f.ToString("F4", CultureInfo.InvariantCulture);
}
