using System.Globalization;
using OpenDesignCore.Models;
using OpenDesignCore.Provenance;
using PicoGK;

namespace OpenDesignCore.Runs;

public sealed record PrinterFitGaugeRunResult
{
    public required long RunId { get; init; }
    public required string ArtifactSha256 { get; init; }
    public required string ProvenanceSha256 { get; init; }
    public required string ArtifactPath { get; init; }
    public required ArtifactGeometry Geometry { get; init; }
}

/// <summary>
/// Produces one printer fit gauge, for one orientation and one set of real
/// parts.
///
/// <para>
/// A reading off the print is a column number, and a column number means
/// nothing without the run that drew it. So the sidecar lists every column:
/// how many dots it carries, the clearance it stands for, and the drawn size
/// of its hole, notch and peg. The arithmetic of ADR-0026 can be redone from
/// the sidecar alone, with no call back into the model.
/// </para>
/// </summary>
public static class PrinterFitGaugeRun
{
    /// <param name="strMeasuredFrom">
    /// Which real parts the probe sizes were measured on, and how. Recorded
    /// as given; refused when blank, because a clearance read against a part
    /// nobody named cannot be used for that part again.
    /// </param>
    public static PrinterFitGaugeRunResult Execute(
        PrinterFitGaugeParams oParams,
        string strMeasuredFrom,
        float fVoxelSizeMm,
        string strArtifactsDir,
        string strLedgerPath,
        string strCommit)
    {
        if (string.IsNullOrWhiteSpace(strMeasuredFrom))
        {
            throw new ArgumentException(
                $"{PrinterFitGaugeModel.StrModelId}: measured-from is blank. Say which real parts "
                + "the probe sizes were measured on and how; the model keeps no default parts.");
        }

        byte[] abStl;
        ArtifactGeometry oGeometry;
        using (OdcLibrary oLib = new(fVoxelSizeMm))
        {
            Voxels voxGauge = PrinterFitGaugeModel.VoxBuild(oLib, oParams, fVoxelSizeMm);
            PrinterFitGaugeModel.Validate(oLib, voxGauge, oParams, fVoxelSizeMm);

            Mesh mshGauge = voxGauge.mshAsMesh();
            if (mshGauge.nTriangleCount() == 0)
                throw new GeometryValidationException("Meshing produced zero triangles.");

            oGeometry = ArtifactGeometry.OMeasure(mshGauge, voxGauge);

            string strTmp = Path.Combine(Path.GetTempPath(), $"odc-{Guid.NewGuid():N}.stl");
            try
            {
                mshGauge.SaveToStlFile(strTmp, Mesh.EStlUnit.MM);
                abStl = File.ReadAllBytes(strTmp);
            }
            finally
            {
                if (File.Exists(strTmp))
                    File.Delete(strTmp);
            }
        }

        string strArtifactHash = ArtifactStore.StrStore(strArtifactsDir, abStl, ".stl");

        bool bPegs = PrinterFitGaugeModel.BHasPegs(oParams);
        List<object?> aColumns = [];
        for (int n = 0; n < oParams.RungCount; n++)
        {
            aColumns.Add(new Dictionary<string, object?>
            {
                ["column"] = n,
                ["tally_dots"] = n + 1,
                ["clearance_mm"] = StrF3(PrinterFitGaugeModel.FClearanceMm(oParams, n)),
                ["hole_diameter_mm"] = StrF3(PrinterFitGaugeModel.FHoleDiameterMm(oParams, n)),
                ["notch_width_mm"] = StrF3(PrinterFitGaugeModel.FNotchWidthMm(oParams, n)),
                ["peg_diameter_mm"] = bPegs ? StrF3(PrinterFitGaugeModel.FPegDiameterMm(oParams, n)) : null,
            });
        }

        Dictionary<string, object?> oSidecar = new()
        {
            ["schema"] = "odc/provenance/0.2",
            ["model"] = PrinterFitGaugeModel.StrModelId,
            ["voxel_size_mm"] = StrF4(fVoxelSizeMm),
            ["inputs"] = new Dictionary<string, object?>
            {
                ["orientation"] = oParams.Orientation,
                ["probe_pin_diameter_mm"] = StrF3(oParams.ProbePinDiameterMm),
                ["probe_plate_thickness_mm"] = StrF3(oParams.ProbePlateThicknessMm),
                ["probe_hole_diameter_mm"] = StrF3OrNull(oParams.ProbeHoleDiameterMm),
                ["measured_from"] = strMeasuredFrom.Trim(),
                ["clearance_start_mm"] = StrF3(oParams.ClearanceStartMm),
                ["clearance_step_mm"] = StrF3(oParams.ClearanceStepMm),
                ["rung_count"] = oParams.RungCount,
                ["plate_thickness_mm"] = StrF3(oParams.PlateThicknessMm),
                ["wall_mm"] = StrF3(oParams.WallMm),
                ["notch_depth_mm"] = StrF3(oParams.NotchDepthMm),
                ["tally_dot_mm"] = StrF3(oParams.TallyDotMm),
                ["reference_width_mm"] = StrF3(oParams.ReferenceWidthMm),
                ["peg_height_mm"] = StrF3OrNull(oParams.PegHeightMm),
                ["foot_depth_mm"] = StrF3OrNull(oParams.FootDepthMm),
                ["foot_height_mm"] = StrF3OrNull(oParams.FootHeightMm),
            },
            // What the inputs come to. `columns` is the table a reading is
            // looked up in; `reference_width_mm` above is what the caliper's
            // two readings are compared with.
            ["derived"] = new Dictionary<string, object?>
            {
                ["columns"] = aColumns,
                ["column_pitch_mm"] = StrF3(PrinterFitGaugeModel.FColumnPitchMm(oParams)),
                ["outer_x_mm"] = StrF3(PrinterFitGaugeModel.FOuterXMm(oParams)),
                ["outer_y_mm"] = StrF3(PrinterFitGaugeModel.FOuterYMm(oParams)),
                ["outer_z_mm"] = StrF3(PrinterFitGaugeModel.FOuterZMm(oParams)),
                ["resolution_floor_mm"] = StrF4(PrinterFitGaugeModel.FResolutionFloorMm(oParams)),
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
                "The probe sizes and measured_from are recorded AS GIVEN. Nothing here checks "
                    + "that they were measured, or measured on those parts.",
                "This is the drawn gauge. It records no reading and is not a fit entry: the "
                    + "clearances and offsets exist only after it is printed in the stated "
                    + "orientation and read as examples/printer-fit-gauge/README.md says.",
                "A reading holds for one material, nozzle, layer height and orientation, and "
                    + "for parts of the probe sizes above. The run knows none of the first three.",
                "An offset read from the reference window or tongue is an offset only if the "
                    + "machine's axis calibration has been verified; the gauge cannot tell a "
                    + "scale error from one.",
                "Whether an upright gauge stays standing on its foot while it prints is NOT "
                    + "checked.",
            },
        };

        byte[] abSidecar = CanonicalJson.Serialize(oSidecar);
        string strProvenanceHash = ArtifactStore.StrStore(strArtifactsDir, abSidecar, ".provenance.json");

        using Ledger oLedger = new(strLedgerPath);
        long nRunId = oLedger.NAppend(new RunRecord
        {
            CreatedUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture),
            Model = PrinterFitGaugeModel.StrModelId,
            VoxelSizeMm = StrF4(fVoxelSizeMm),
            InputsJson = System.Text.Encoding.ASCII.GetString(
                CanonicalJson.Serialize(oSidecar["inputs"])),
            VersionsJson = System.Text.Encoding.ASCII.GetString(
                CanonicalJson.Serialize(oSidecar["versions"])),
            ArtifactSha256 = strArtifactHash,
            ProvenanceSha256 = strProvenanceHash,
            Passed = true,
        });

        return new PrinterFitGaugeRunResult
        {
            RunId = nRunId,
            ArtifactSha256 = strArtifactHash,
            ProvenanceSha256 = strProvenanceHash,
            ArtifactPath = ArtifactStore.StrPathFor(strArtifactsDir, strArtifactHash, ".stl"),
            Geometry = oGeometry,
        };
    }

    // Three places, not the two the other runs use: a clearance step of
    // 0.025 mm has to survive being written down.
    private static string StrF3(double f) => f.ToString("F3", CultureInfo.InvariantCulture);
    private static string? StrF3OrNull(float? f) => f is null ? null : StrF3(f.Value);
    private static string StrF4(double f) => f.ToString("F4", CultureInfo.InvariantCulture);
}
