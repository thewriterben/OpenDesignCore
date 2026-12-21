using System.Reflection;
using OpenDesignCore;
using OpenDesignCore.Data;
using OpenDesignCore.Fit;
using OpenDesignCore.Models;
using OpenDesignCore.Provenance;
using OpenDesignCore.Rendering;
using OpenDesignCore.Runs;
using OpenDesignCore.Verification;

// Commands:
//   (none)                      print tool + pinned-stack versions
//   validate-data [dir] [--parts <dir>]
//                               load and validate the reference data store (default: ./data)
//                               and the OpenPartsCore registry it reads parts from (ADR-0016)
//   run-enclosure [options]     run the thin-thread enclosure model
//     --part <id>               OpenPartsCore id (default: electronic/esp32-s3-wroom-1)
//     --voxel-mm <v>            voxel size in mm, required, no default (ADR-0003)
//     --clearance-mm <v>        cavity clearance per side (default: 0.30)
//     --wall-mm <v>             wall/floor thickness (default: 2.40)
//     --data <dir>              data directory (default: data)
//     --parts <dir>             OpenPartsCore checkout (default: $ODC_OPENPARTSCORE, else ../OpenPartsCore)
//     --artifacts <dir>         artifact store (default: artifacts)
//     --ledger <path>           ledger database (default: ledger.db)
//   Every other command is listed with its options in the usage text at the
//   end of this file. A command's words are read by CommandOptions, which
//   refuses one the command would not have read (ADR-0030). A number option
//   is read by NumberOptions, --voxel-mm by VoxelOption.

// One sentence for the two commands that read a scan (run-cradle, compare).
const string StrSpanWithNoReference =
    "is given without --scale-ref, so it would not be used: it is what the reference spans "
    + "in the mesh file's own coordinates.";

if (args is ["validate-data", ..])
{
    if (!CommandOptions.BTryRead(args, Console.Error, out CommandOptions? oRead))
        return 2;
    string strDataDir = oRead.LeadingFolder ?? "data";
    string strPartsDir = oRead.Values.GetValueOrDefault("parts")
        ?? PartsRegistry.StrResolveDir(Environment.CurrentDirectory);
    try
    {
        DataSet oData = DataStore.LoadAll(strDataDir, strPartsDir);
        Console.WriteLine(
            $"OK: {oData.Parts.Count} part(s) with a cited envelope, {oData.UnofferedParts.Count} without " +
            $"(from {oData.PartsRegistryDir} @ {oData.PartsRegistryCommit}); " +
            $"{oData.Materials.Count} material(s), all cited.");
        return 0;
    }
    catch (DataValidationException e)
    {
        Console.Error.WriteLine(e.Message);
        return 1;
    }
}

if (args is ["run-enclosure", ..])
{
    if (!CommandOptions.BTryRead(args, Console.Error, out CommandOptions? oRead))
        return 2;
    IReadOnlyDictionary<string, string> oOpts = oRead.Values;

    if (!VoxelOption.BTryRead(oOpts, out float fVoxelMm, out string strVoxelError))
    {
        Console.Error.WriteLine(strVoxelError);
        return 2;
    }

    NumberOptions oNumbers = new(oOpts);
    float fClearanceMm = oNumbers.FSingleOr("clearance-mm", 0.30f);
    float fWallMm = oNumbers.FSingleOr("wall-mm", 2.40f);
    if (oNumbers.BRefused(Console.Error))
        return 2;

    try
    {
        EnclosureRunResult oResult = EnclosureRun.Execute(
            strDataDir: oOpts.GetValueOrDefault("data", "data"),
            strPartsRegistryDir: oOpts.GetValueOrDefault("parts", PartsRegistry.StrResolveDir(Environment.CurrentDirectory)),
            strPartId: oOpts.GetValueOrDefault("part", "electronic/esp32-s3-wroom-1"),
            fVoxelSizeMm: fVoxelMm,
            fClearanceMm: fClearanceMm,
            fWallMm: fWallMm,
            strArtifactsDir: oOpts.GetValueOrDefault("artifacts", "artifacts"),
            strLedgerPath: oOpts.GetValueOrDefault("ledger", "ledger.db"),
            strCommit: BuildCommit.StrCurrent);

        Console.WriteLine($"run {oResult.RunId}: PASS");
        Console.WriteLine($"  artifact   sha256:{oResult.ArtifactSha256}");
        Console.WriteLine($"  provenance sha256:{oResult.ProvenanceSha256}");
        Console.WriteLine($"  stl        {oResult.ArtifactPath}");
        return 0;
    }
    catch (Exception e) when (e is ResolutionFloorException or GeometryValidationException or DataValidationException or ArgumentException)
    {
        Console.Error.WriteLine(e.Message);
        return 1;
    }
}

if (args is ["run-cradle", ..])
{
    if (!CommandOptions.BTryRead(args, Console.Error, out CommandOptions? oRead))
        return 2;
    IReadOnlyDictionary<string, string> oOpts = oRead.Values;

    if (!oOpts.TryGetValue("stl", out string? strStl))
    {
        Console.Error.WriteLine("--stl <path> is required (the scanned mesh).");
        return 2;
    }
    if (!oOpts.TryGetValue("units", out string? strUnits)
        || !Enum.TryParse(strUnits, ignoreCase: true, out PicoGK.Mesh.EStlUnit eUnits)
        || eUnits == PicoGK.Mesh.EStlUnit.AUTO)
    {
        Console.Error.WriteLine(
            "--units <mm|cm|m|in|ft> is required: an STL carries no reliable unit " +
            "information and silent inference is forbidden.");
        return 2;
    }
    if (!VoxelOption.BTryRead(oOpts, out float fVoxelMm, out string strVoxelError))
    {
        Console.Error.WriteLine(strVoxelError);
        return 2;
    }
    if (!OpenDesignCore.Import.ScanProvenance.BTryParseOrigin(
            oOpts.GetValueOrDefault("scan-origin"),
            out OpenDesignCore.Import.EScanOrigin eScanOrigin))
    {
        Console.Error.WriteLine(
            $"--scan-origin <{OpenDesignCore.Import.ScanProvenance.StrAccepted}> is required " +
            "and takes no default (ADR-0019): declared units say how to read the file's numbers, " +
            "not whether they were ever tied to a physical size.");
        return 2;
    }

    NumberOptions oNumbers = new(oOpts);
    float fPostScale = oNumbers.FSingleOr("scale", 1.0f);
    // No default (ADR-0031): until 2026-12-21 this command used 0.30 mm and
    // the MCP tool 0.40 mm, so the same scan gave two cradles by route.
    float fClearanceMm = oNumbers.FSingleRequired(
        "clearance-mm",
        "--clearance-mm is required: the gap left around the scan on each side decides the fit "
        + "and the cradle's resolution floor, and it takes no default (ADR-0031).");
    float fWallMm = oNumbers.FSingleOr("wall-mm", 2.40f);
    float fSplitFraction = oNumbers.FSingleOr("split", 0.45f);
    double? fSpan = oNumbers.FDouble("scale-ref-span");
    if (oNumbers.BRefused(Console.Error))
        return 2;

    // `--scale` and a photogrammetry reference are two sources for one
    // quantity (ADR-0020). Presence is what matters, not the value, so
    // this checks the key rather than comparing against the 1.0 default.
    if (eScanOrigin == OpenDesignCore.Import.EScanOrigin.Photogrammetry
        && oOpts.ContainsKey("scale"))
    {
        Console.Error.WriteLine(
            "--scale is refused for photogrammetry: the scale is derived from --scale-ref "
            + "and --scale-ref-span (ADR-0020). Drop --scale, or declare the origin this "
            + "mesh actually has.");
        return 2;
    }

    // A scale reference that is refused is a fault in the command line, so it
    // is read here, before the run, and returns 2 as `compare` does. Until
    // 2026-12-21 it was read inside the run's try block and returned 1, the
    // code for a run that was made and failed. The import makes the same
    // check again (ScanImport), for a caller that does not come through here.
    OpenDesignCore.Import.ScaleReference? oScaleRef;
    try
    {
        oScaleRef = oOpts.TryGetValue("scale-ref", out string? strScaleRef)
            ? OpenDesignCore.Import.ScaleReference.OParse(strScaleRef, fSpan)
            : null;
        OpenDesignCore.Import.ScanProvenance.Validate(eScanOrigin, oScaleRef);
    }
    catch (OpenDesignCore.Import.ImportValidationException e)
    {
        Console.Error.WriteLine(e.Message);
        return 2;
    }

    // The span is carried by the reference, so with no reference it went
    // nowhere: until 2026-12-21 the cradle was the same with it as without it
    // (measured). Asked after the check above, which has its own answer for
    // photogrammetry with no reference.
    if (oScaleRef is null && oRead.BRefusedAsUnused(Console.Error, StrSpanWithNoReference, "scale-ref-span"))
        return 2;

    try
    {
        CradleRunResult oResult = CradleRun.Execute(
            strStlPath: strStl,
            eUnits: eUnits,
            fPostScale: fPostScale,
            eOrigin: eScanOrigin,
            oScaleRef: oScaleRef,
            fVoxelSizeMm: fVoxelMm,
            fClearanceMm: fClearanceMm,
            fWallMm: fWallMm,
            fSplitFraction: fSplitFraction,
            strArtifactsDir: oOpts.GetValueOrDefault("artifacts", "artifacts"),
            strLedgerPath: oOpts.GetValueOrDefault("ledger", "ledger.db"),
            strCommit: BuildCommit.StrCurrent);

        Console.WriteLine($"run {oResult.RunId}: PASS");
        Console.WriteLine($"  scan       sha256:{oResult.ScanSha256}");
        Console.WriteLine($"  artifact   sha256:{oResult.ArtifactSha256}");
        Console.WriteLine($"  provenance sha256:{oResult.ProvenanceSha256}");
        Console.WriteLine($"  stl        {oResult.ArtifactPath}");
        return 0;
    }
    catch (Exception e) when (e is ResolutionFloorException or GeometryValidationException
        or OpenDesignCore.Import.ImportValidationException or ArgumentException)
    {
        Console.Error.WriteLine(e.Message);
        return 1;
    }
}

if (args is ["compare", ..])
{
    if (!CommandOptions.BTryRead(args, Console.Error, out CommandOptions? oRead))
        return 2;
    IReadOnlyDictionary<string, string> oOpts = oRead.Values;

    if (!oOpts.TryGetValue("design", out string? strDesign))
    {
        Console.Error.WriteLine("--design <stl> is required.");
        return 2;
    }
    bool bHasScan = oOpts.TryGetValue("scan", out string? strScanPath);
    bool bHasMeasured = oOpts.TryGetValue("measured", out string? strMeasured);
    if (bHasScan == bHasMeasured)
    {
        Console.Error.WriteLine(
            "Give exactly one of --scan <stl> or --measured <X>x<Y>x<Z>. They are two "
            + "instruments answering the same question, and silently preferring one "
            + "would hide a disagreement between them.");
        return 2;
    }

    // An option that belongs to the other instrument is refused (ADR-0030).
    // Until 2026-12-21 each of these was accepted and the report was the same
    // with it as without it (measured): a caller who declared a scan origin
    // beside caliper readings was told nothing.
    if (bHasMeasured && oRead.BRefusedAsUnused(
            Console.Error,
            "is given with --measured, which does not use it: it describes the mesh given to --scan.",
            "scan-origin", "scale-ref", "scale-ref-span"))
    {
        return 2;
    }
    if (bHasScan && oRead.BRefusedAsUnused(
            Console.Error,
            "is given with --scan, which does not use it: it is the shelf's nominal height, "
            + "for four readings given to --measured.",
            "nominal-step-z-mm"))
    {
        return 2;
    }
    // One accuracy is recorded, and it decides whether a deviation is real.
    // Either name is read on either form, so neither is wrong by itself.
    if (oOpts.ContainsKey("instrument-accuracy-mm") && oRead.BRefusedAsUnused(
            Console.Error,
            "is given with --instrument-accuracy-mm, which would be used in its place: a "
            + "comparison takes one accuracy, so give only the figure for what this one was measured with.",
            "scan-accuracy-mm"))
    {
        return 2;
    }

    if (!oOpts.TryGetValue("units", out string? strUnitsArg)
        || !Enum.TryParse(strUnitsArg, ignoreCase: true, out PicoGK.Mesh.EStlUnit eCmpUnits)
        || eCmpUnits == PicoGK.Mesh.EStlUnit.AUTO)
    {
        Console.Error.WriteLine("--units <mm|cm|m|in|ft> is required for both meshes.");
        return 2;
    }
    if (!VoxelOption.BTryRead(oOpts, out float fCmpVoxel, out string strCmpVoxelError))
    {
        Console.Error.WriteLine(strCmpVoxelError);
        return 2;
    }

    // Optional, and parsed before anything expensive runs: a malformed
    // reference should fail before the meshes are loaded, not after (ADR-0013).
    FilamentRef? oCmpFilament = null;
    if (oOpts.TryGetValue("filament-ref", out string? strFilamentRefArg))
    {
        try
        {
            oCmpFilament = FilamentRef.OParse(strFilamentRefArg);
        }
        catch (FilamentRefException e)
        {
            Console.Error.WriteLine(e.Message);
            return 2;
        }
    }

    // Every number is read before anything expensive runs, whichever
    // instrument's branch would use it.
    //
    // One declared accuracy, whichever instrument produced the numbers.
    // A caliper and a scanner are both instruments with a stated error,
    // and the machinery downstream does not care which one it was.
    NumberOptions oNumbers = new(oOpts);
    float fInstrumentAccuracy = oNumbers.FSingleOr("instrument-accuracy-mm", 0f);
    float fScanAccuracy = oNumbers.FSingleOr("scan-accuracy-mm", 0f);
    float fAccuracy = oOpts.ContainsKey("instrument-accuracy-mm")
        ? fInstrumentAccuracy
        : fScanAccuracy;
    float fZLowNominal = oNumbers.FSingleOr("nominal-step-z-mm", 0f);
    double? fCmpSpan = oNumbers.FDouble("scale-ref-span");
    if (oNumbers.BRefused(Console.Error))
        return 2;

    try
    {
        CompareRunResult oResult;
        if (bHasMeasured)
        {
            float[][] aM = CompareRun.AParseMeasured(strMeasured!);
            // Asked here and not with the other unused options above, because
            // the number of dimensions is known only once they are parsed.
            if (aM.Length == 3 && oRead.BRefusedAsUnused(
                    Console.Error,
                    "is given with three measured dimensions, which do not use it: it is the shelf's "
                    + "nominal height, for --measured <X>x<Y>x<Zlow>x<Zhigh>.",
                    "nominal-step-z-mm"))
            {
                return 2;
            }

            // Four readings: X, Y, then the shelf and the tall face. The
            // nominal shelf height must be declared, because the design STL
            // knows its overall height but not where the step was put.
            if (aM.Length == 4 && fZLowNominal <= 0)
            {
                Console.Error.WriteLine(
                    "Four measurements given, so --nominal-step-z-mm is required: the design "
                    + "STL records its overall height but not where the shelf was placed, and "
                    + "the shelf's nominal height is what separates first-layer offset from "
                    + "shrinkage. It is printed by run-calibration-block.");
                return 2;
            }

            if (!oOpts.TryGetValue("material", out string? strMaterial)
                || string.IsNullOrWhiteSpace(strMaterial))
            {
                Console.Error.WriteLine(
                    "--material is required and takes no default. A shrinkage figure "
                    + "describes one material, and without it a measurement taken on PLA can "
                    + "be proposed to a PETG profile carrying a hash that makes it look "
                    + "sourced. e.g. --material pla");
                return 2;
            }

            static MeasuredReadings OReadings(float[] a) => new() { Values = a };

            oResult = CompareRun.ExecuteMeasured(
                strDesign, eCmpUnits, fCmpVoxel,
                OReadings(aM[0]), OReadings(aM[1]),
                OReadings(aM.Length == 4 ? aM[3] : aM[2]), fAccuracy,
                oOpts.GetValueOrDefault("artifacts", "artifacts"),
                oOpts.GetValueOrDefault("ledger", "ledger.db"),
                BuildCommit.StrCurrent,
                strMaterial: strMaterial,
                oMeasuredZLow: aM.Length == 4 ? OReadings(aM[2]) : null,
                fNominalZLowMm: aM.Length == 4 ? fZLowNominal : 0f,
                oFilamentRef: oCmpFilament);

            if (aM.Length == 3)
            {
                Console.WriteLine(
                    "  note: a single Z reading contains the first-layer squish, which is a "
                    + "constant rather than a percentage. Use a stepped block and four "
                    + "readings to separate them.");
            }
            if (aM.All(a => a.Length == 1))
            {
                Console.WriteLine(
                    "  note: one reading per dimension, so the uncertainty is the declared "
                    + "instrument accuracy alone. Repeated readings (comma-separated, e.g. "
                    + "40.00,40.02,40.01) let the surface's own spread widen it where the "
                    + "surface is the limit — see CALIBRATE-FIRST.md.");
            }
        }
        else
        {
            if (!oOpts.TryGetValue("material", out string? strScanMaterial)
                || string.IsNullOrWhiteSpace(strScanMaterial))
            {
                Console.Error.WriteLine(
                    "--material is required and takes no default. The material is a property "
                    + "of the printed part, not of the instrument, so a scan needs it exactly "
                    + "as much as a caliper does. e.g. --material pla");
                return 2;
            }

            if (!OpenDesignCore.Import.ScanProvenance.BTryParseOrigin(
                    oOpts.GetValueOrDefault("scan-origin"),
                    out OpenDesignCore.Import.EScanOrigin eCmpOrigin))
            {
                Console.Error.WriteLine(
                    $"--scan-origin <{OpenDesignCore.Import.ScanProvenance.StrAccepted}> is "
                    + "required and takes no default (ADR-0019). This is the path where scale "
                    + "does damage: a deviation measured off an unscaled mesh becomes a "
                    + "shrinkage figure, and `compensate` turns that into a slicer setting.");
                return 2;
            }

            OpenDesignCore.Import.ScaleReference? oCmpScaleRef;
            try
            {
                oCmpScaleRef = oOpts.TryGetValue("scale-ref", out string? strCmpScaleRef)
                    ? OpenDesignCore.Import.ScaleReference.OParse(strCmpScaleRef, fCmpSpan)
                    : null;
                OpenDesignCore.Import.ScanProvenance.Validate(eCmpOrigin, oCmpScaleRef);
            }
            catch (OpenDesignCore.Import.ImportValidationException e)
            {
                Console.Error.WriteLine(e.Message);
                return 2;
            }

            // The span is carried by the reference, so with no reference it
            // went nowhere. Asked after the check above, which has its own
            // answer for photogrammetry with no reference.
            if (oCmpScaleRef is null && oRead.BRefusedAsUnused(Console.Error, StrSpanWithNoReference, "scale-ref-span"))
                return 2;

            oResult = CompareRun.Execute(
                strDesign, strScanPath!, eCmpUnits, fCmpVoxel,
                oOpts.GetValueOrDefault("artifacts", "artifacts"),
                oOpts.GetValueOrDefault("ledger", "ledger.db"),
                BuildCommit.StrCurrent,
                strScanMaterial,
                eCmpOrigin,
                oCmpScaleRef,
                fAccuracy,
                oCmpFilament);
        }

        Console.WriteLine($"run {oResult.RunId}: dimensional comparison");
        if (oCmpFilament is { } oDeclaredFilament)
            Console.WriteLine($"  spool      {oDeclaredFilament}");
        foreach (AxisDeviation oAxis in oResult.Report.Axes)
        {
            // The uncertainty is only printed when it says something the
            // declared accuracy does not: a spread wider than the instrument
            // means the surface, not the caliper, limits this axis (ADR-0015).
            string strSpread = oAxis.ObservedSpreadMm > oResult.Report.ScanAccuracyMm
                ? $"  [readings spread {oAxis.ObservedSpreadMm:F3} mm > instrument "
                  + $"{oResult.Report.ScanAccuracyMm:F3} mm — the surface is the limit here]"
                : "";
            Console.WriteLine(
                $"  {oAxis.Axis}  design {oAxis.DesignMm,8:F3}  scan {oAxis.ScanMm,8:F3}  "
                + $"dev {oAxis.DeviationMm,7:F3} mm ({oAxis.DeviationPct,6:F2} %){strSpread}");
        }
        Console.WriteLine($"  max |deviation| {oResult.Report.MaxAbsDeviationMm:F3} mm; "
            + $"mean {oResult.Report.MeanDeviationPct:F2} %, spread {oResult.Report.DeviationPctSpread:F2} %");
        // Whether these numbers justify a compensation is a separate judgement
        // with a declared threshold — `compensate` makes it. This line used to
        // decide it here against a hard-coded 0.5 % spread, which is exactly
        // the constant-instead-of-parameter the tolerance rule forbids.
        Console.WriteLine(oResult.Report.WithinScanAccuracy switch
        {
            true => "  within each axis's measurement uncertainty — no compensation implied",
            false => "  deviation exceeds the measurement uncertainty on at least one axis; "
                + "run `compensate` --comparison <hash> --max-axis-spread-pct <v> to judge "
                + "whether one factor is defensible",
            null => "  no --scan-accuracy-mm declared: cannot say whether this deviation is "
                + "real or instrument error. Declare it, or treat the numbers as indicative only.",
        });
        Console.WriteLine($"  report sha256:{oResult.ReportSha256}");
        return 0;
    }
    catch (Exception e) when (e is OpenDesignCore.Import.ImportValidationException or ArgumentException)
    {
        Console.Error.WriteLine(e.Message);
        return 1;
    }
}

if (args is ["run-calibration-block", ..])
{
    if (!CommandOptions.BTryRead(args, Console.Error, out CommandOptions? oRead))
        return 2;
    IReadOnlyDictionary<string, string> oOpts = oRead.Values;

    NumberOptions oNumbers = new(oOpts);
    float fInstrAcc = oNumbers.FSingleRequired(
        "instrument-accuracy-mm",
        "--instrument-accuracy-mm is required and takes no default: it is recorded in "
        + "provenance and decides, later, whether a measured deviation is real or "
        + "instrument error. A typical digital caliper is 0.02 mm.");

    CalibrationBlockParams oDefault = CalibrationBlockModel.ODefault();
    CalibrationBlockParams oBlock = new()
    {
        XMm = oNumbers.FSingleOr("x-mm", oDefault.XMm),
        YMm = oNumbers.FSingleOr("y-mm", oDefault.YMm),
        ZMm = oNumbers.FSingleOr("z-mm", oDefault.ZMm),
        StepZMm = oNumbers.FSingleOr("step-z-mm", oDefault.StepZMm),
        TallDepthYMm = oNumbers.FSingleOr("tall-depth-y-mm", oDefault.TallDepthYMm),
    };
    if (oNumbers.BRefused(Console.Error))
        return 2;

    // Required like every model run's voxel size (ADR-0003); until 2026-12-20
    // a missing value fell back to the floor. A refusal for a missing value names
    // the floor, which comes from the block's dimensions and NOT from the instrument accuracy:
    // the comparison uses the exported bounding box, so grid quantisation is
    // measured rather than assumed.
    if (!VoxelOption.BTryRead(oOpts, out float fBlockVoxel, out string strBlockVoxelError))
    {
        Console.Error.WriteLine(strBlockVoxelError);
        float fFloorMm = CalibrationBlockModel.FResolutionFloorMm(oBlock);
        if (!oOpts.ContainsKey("voxel-mm") && float.IsFinite(fFloorMm) && fFloorMm > 0f)
        {
            Console.Error.WriteLine(
                $"This block's resolution floor is {fFloorMm:F4} mm: a voxel size above zero "
                + "and at or below it is accepted, a coarser one is refused.");
        }
        return 2;
    }

    try
    {
        CalibrationBlockRunResult oResult = CalibrationBlockRun.Execute(
            oBlock, fBlockVoxel, fInstrAcc,
            oOpts.GetValueOrDefault("artifacts", "artifacts"),
            oOpts.GetValueOrDefault("ledger", "ledger.db"),
            BuildCommit.StrCurrent);

        Console.WriteLine($"run {oResult.RunId}: PASS  {CalibrationBlockModel.StrModelId}");
        Console.WriteLine(
            $"  nominal    {oBlock.XMm:F2} x {oBlock.YMm:F2} mm, shelf at {oBlock.StepZMm:F2} mm, "
            + $"tall face at {oBlock.ZMm:F2} mm (Z span {oBlock.ZSpanMm:F2} mm)");
        Console.WriteLine(
            $"  exported   {oResult.Geometry.BBoxXMm:F3} x {oResult.Geometry.BBoxYMm:F3} x "
            + $"{oResult.Geometry.BBoxZMm:F3} mm (voxel {fBlockVoxel:F4} mm)");
        Console.WriteLine($"  artifact   sha256:{oResult.ArtifactSha256}");
        Console.WriteLine($"  stl        {oResult.ArtifactPath}");
        Console.WriteLine();
        Console.WriteLine("  Print, cool, then measure FOUR dimensions, three readings each:");
        Console.WriteLine("    X and Y across the flat faces, a few mm up from the bed.");
        Console.WriteLine("    Z twice: bed to shelf, and bed to the tall face. Both contain the");
        Console.WriteLine("    same first-layer squish, so their difference contains none.");
        Console.WriteLine("    Give all three readings per dimension, comma-separated — the spread");
        Console.WriteLine("    between them is the surface's own uncertainty and the tool uses it.");
        Console.WriteLine();
        Console.WriteLine($"    compare --design {oResult.ArtifactPath} --units mm \\");
        Console.WriteLine($"            --voxel-mm {fBlockVoxel:F4} \\");
        Console.WriteLine("            --measured <X1,X2,X3>x<Y1,Y2,Y3>x<Zlow...>x<Zhigh...> \\");
        Console.WriteLine($"            --instrument-accuracy-mm {fInstrAcc}");
        return 0;
    }
    catch (Exception e) when (e is ResolutionFloorException or GeometryValidationException or ArgumentException)
    {
        Console.Error.WriteLine(e.Message);
        return 1;
    }
}

if (args is ["run-lens-gauge", ..])
{
    if (!CommandOptions.BTryRead(args, Console.Error, out CommandOptions? oRead))
        return 2;
    IReadOnlyDictionary<string, string> oOpts = oRead.Values;

    LensFitGaugeParams oGaugeDefault = LensFitGaugeParams.ODefault();
    NumberOptions oNumbers = new(oOpts);
    LensFitGaugeParams oGauge = new()
    {
        BoreStartMm = oNumbers.FSingleOr("bore-start-mm", oGaugeDefault.BoreStartMm),
        BoreStepMm = oNumbers.FSingleOr("bore-step-mm", oGaugeDefault.BoreStepMm),
        BoreCount = oNumbers.NInt32Or("bore-count", oGaugeDefault.BoreCount),
        BoreSpacingMm = oNumbers.FSingleOr("bore-spacing-mm", oGaugeDefault.BoreSpacingMm),
        EdgeMarginMm = oNumbers.FSingleOr("edge-margin-mm", oGaugeDefault.EdgeMarginMm),
        PlateThicknessMm = oNumbers.FSingleOr("plate-thickness-mm", oGaugeDefault.PlateThicknessMm),
        TallyDotMm = oNumbers.FSingleOr("tally-dot-mm", oGaugeDefault.TallyDotMm),
    };
    if (oNumbers.BRefused(Console.Error))
        return 2;

    // Required like every model run's voxel size (ADR-0003); until 2026-12-20
    // a missing value fell back to the floor, a quarter of the bore step. A
    // refusal for a missing value names the floor; going coarser is refused by
    // the model.
    if (!VoxelOption.BTryRead(oOpts, out float fGaugeVoxel, out string strGaugeVoxelError))
    {
        Console.Error.WriteLine(strGaugeVoxelError);
        float fFloorMm = LensFitGaugeModel.FResolutionFloorMm(oGauge);
        if (!oOpts.ContainsKey("voxel-mm") && float.IsFinite(fFloorMm) && fFloorMm > 0f)
        {
            Console.Error.WriteLine(
                $"This gauge's resolution floor is {fFloorMm:F4} mm: a voxel size above zero "
                + "and at or below it is accepted, a coarser one is refused.");
        }
        return 2;
    }

    try
    {
        LensFitGaugeRunResult oResult = LensFitGaugeRun.Execute(
            oGauge, fGaugeVoxel,
            oOpts.GetValueOrDefault("artifacts", "artifacts"),
            oOpts.GetValueOrDefault("ledger", "ledger.db"),
            BuildCommit.StrCurrent);

        Console.WriteLine($"run {oResult.RunId}: PASS  {LensFitGaugeModel.StrModelId}");
        Console.WriteLine(
            $"  plate      {oResult.Geometry.BBoxXMm:F2} x {oResult.Geometry.BBoxYMm:F2} x "
            + $"{oResult.Geometry.BBoxZMm:F2} mm (voxel {fGaugeVoxel:F4} mm)");
        Console.WriteLine("  bores      dots  nominal");
        for (int n = 0; n < oGauge.BoreCount; n++)
        {
            Console.WriteLine(
                $"             {new string('.', n + 1),-5} "
                + $"{LensFitGaugeModel.FBoreDiameterMm(oGauge, n):F2} mm");
        }
        Console.WriteLine($"  artifact   sha256:{oResult.ArtifactSha256}");
        Console.WriteLine($"  stl        {oResult.ArtifactPath}");
        Console.WriteLine();
        Console.WriteLine("  Print flat, no supports. Push the lens barrel through each bore.");
        Console.WriteLine("  The one that goes in snugly without force is the answer; count its");
        Console.WriteLine("  DOTS, not its position. Then size the real bore from that nominal");
        Console.WriteLine("  figure, not from the barrel's measured diameter -- the difference");
        Console.WriteLine("  between the two is this printer's offset, which is the point.");
        Console.WriteLine();
        Console.WriteLine("  If the smallest bore is already loose, the ladder was aimed wrong:");
        Console.WriteLine("  re-run with a lower --bore-start-mm.");
        return 0;
    }
    catch (Exception e) when (e is ResolutionFloorException or GeometryValidationException or ArgumentException)
    {
        Console.Error.WriteLine(e.Message);
        return 1;
    }
}

if (args is ["run-camera-mount", ..])
{
    if (!CommandOptions.BTryRead(args, Console.Error, out CommandOptions? oRead))
        return 2;
    IReadOnlyDictionary<string, string> oOpts = oRead.Values;

    if (!VoxelOption.BTryRead(oOpts, out float fMountVoxelMm, out string strMountVoxelError))
    {
        Console.Error.WriteLine(strMountVoxelError);
        return 2;
    }

    CameraMountParams oMountDefault = CameraMountParams.ODefault();
    NumberOptions oNumbers = new(oOpts);
    CameraMountParams oMount = new()
    {
        BarrelDiameterMm = oNumbers.FSingleOr("barrel-diameter-mm", oMountDefault.BarrelDiameterMm),
        BoreDiameterMm = oNumbers.FSingleOr("bore-diameter-mm", oMountDefault.BoreDiameterMm),
        BarrelFreeLengthMm = oNumbers.FSingleOr("barrel-free-length-mm", oMountDefault.BarrelFreeLengthMm),
        LipDiameterMm = oNumbers.FSingleOr("lip-diameter-mm", oMountDefault.LipDiameterMm),
        AxisToUsbEdgeMm = oNumbers.FSingleOr("axis-to-usb-edge-mm", oMountDefault.AxisToUsbEdgeMm),
        BoardLengthMm = oNumbers.FSingleOr("board-length-mm", oMountDefault.BoardLengthMm),
        FloorDropMm = oNumbers.FSingleOr("floor-drop-mm", oMountDefault.FloorDropMm),
        BoreLandMm = oNumbers.FSingleOr("bore-land-mm", oMountDefault.BoreLandMm),
        PlateThicknessMm = oNumbers.FSingleOr("plate-thickness-mm", oMountDefault.PlateThicknessMm),
        LipPocketMm = oNumbers.FSingleOr("lip-pocket-mm", oMountDefault.LipPocketMm),
        BaseThicknessMm = oNumbers.FSingleOr("base-thickness-mm", oMountDefault.BaseThicknessMm),
        BaseFrontMm = oNumbers.FSingleOr("base-front-mm", oMountDefault.BaseFrontMm),
        BaseBackMm = oNumbers.FSingleOr("base-back-mm", oMountDefault.BaseBackMm),
        WidthMm = oNumbers.FSingleOr("width-mm", oMountDefault.WidthMm),
        PlateHeadroomMm = oNumbers.FSingleOr("plate-headroom-mm", oMountDefault.PlateHeadroomMm),
        LensTipFromPcbMm = oNumbers.FSingleOr("lens-tip-from-pcb-mm", oMountDefault.LensTipFromPcbMm),
        LensAxisFromLowXEdgeMm = oNumbers.FSingle("lens-axis-from-low-x-edge-mm")
            ?? oMountDefault.LensAxisFromLowXEdgeMm,
        LensOnLowZFace = oNumbers.BSwitch("lens-on-low-z-face")
            ?? oMountDefault.LensOnLowZFace,
    };

    // The assembly check (ADR-0024). Tolerance is an input like the voxel
    // size: no default, because a default would be a constant nobody chose.
    float fMountTolMm = oNumbers.FSingleRequired(
        "tolerance-mm",
        "--tolerance-mm is required: the assembly check treats surfaces closer than this as "
        + "touching, it must span at least two voxels, and it takes no default (ADR-0024).");
    if (oNumbers.BRefused(Console.Error))
        return 2;
    List<string> aFeatureErrors = [];
    PartFeatures? oBoardFeatures = PartsRegistry.OLoadFeatures(
        oOpts.GetValueOrDefault("parts", PartsRegistry.StrResolveDir(Environment.CurrentDirectory)),
        CameraMountModel.StrPartId, aFeatureErrors);
    if (oBoardFeatures is null)
    {
        foreach (string s in aFeatureErrors)
            Console.Error.WriteLine(s);
        return 1;
    }
    string[] aAcceptUnverified = oOpts.TryGetValue("accept-unverified-access", out string? strAccept)
        ? strAccept.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        : [];

    try
    {
        CameraMountRunResult oResult = CameraMountRun.Execute(
            oMount, fMountVoxelMm,
            oBoardFeatures, fMountTolMm, aAcceptUnverified,
            oOpts.GetValueOrDefault("artifacts", "artifacts"),
            oOpts.GetValueOrDefault("ledger", "ledger.db"),
            BuildCommit.StrCurrent);

        Console.WriteLine($"run {oResult.RunId}: PASS  {CameraMountModel.StrModelId}");
        Console.WriteLine(
            $"  fixture    {oResult.Geometry.BBoxXMm:F2} x {oResult.Geometry.BBoxYMm:F2} x "
            + $"{oResult.Geometry.BBoxZMm:F2} mm (voxel {fMountVoxelMm:F4} mm)");
        Console.WriteLine(
            $"  bore       {oMount.BoreDiameterMm:F2} mm nominal through "
            + $"{oMount.BoreLandMm:F2} mm of land, for a {oMount.BarrelDiameterMm:F2} mm "
            + $"barrel with {oMount.BarrelFreeLengthMm:F2} mm free");
        Console.WriteLine(
            $"  lip seat   {oMount.LipPocketMm:F2} mm square pocket for a "
            + $"{oMount.LipDiameterMm:F2} mm lip");
        Console.WriteLine(
            $"  axis       {CameraMountModel.FAxisHeightMm(oMount):F2} mm above the bench, "
            + $"board hung USB edge up, lower edge {oMount.FloorDropMm:F2} mm above the base");
        Console.WriteLine($"  artifact   sha256:{oResult.ArtifactSha256}");
        Console.WriteLine();
        Console.WriteLine("  Assembly check PASSED against the board's OpenPartsCore features.");
        Console.WriteLine("  The camera now sees the scene upside down: set the sensor's vflip and");
        Console.WriteLine("  hmirror together (a 180 degree rotation) in the firmware.");
        Console.WriteLine($"  stl        {oResult.ArtifactPath}");
        Console.WriteLine();
        Console.WriteLine("  The bore is 14.95 + 0.25, the offset MEASURED on 2026-09-25 from a");
        Console.WriteLine("  printed lens-fit-gauge (run 86). It is known to about half that");
        Console.WriteLine("  gauge's 0.25 mm ladder step, so a tight or loose fit is inside the");
        Console.WriteLine("  figure's uncertainty and wants a finer ladder, not a guess.");
        Console.WriteLine();
        Console.WriteLine("  Acceptance, in Oh-Ben-Claw, with and without the fixture:");
        Console.WriteLine("    python scripts/vision/bench_floor.py knock-test 60 1.0 COM10 20");
        Console.WriteLine("  Knock the desk mid-run and compare the `edge` peak.");
        return 0;
    }
    catch (Exception e) when (e is ResolutionFloorException or GeometryValidationException
                                 or ArgumentException or AssemblyCheckFailedException)
    {
        Console.Error.WriteLine(e.Message);
        return 1;
    }
}

if (args is ["run-sensor-node-enclosure", ..])
{
    if (!CommandOptions.BTryRead(args, Console.Error, out CommandOptions? oRead))
        return 2;
    IReadOnlyDictionary<string, string> oOpts = oRead.Values;
    if (!VoxelOption.BTryRead(oOpts, out float fEncVoxelMm, out string strEncVoxelError))
    {
        Console.Error.WriteLine(strEncVoxelError);
        return 2;
    }
    NumberOptions oNumbers = new(oOpts);
    float fEncTolMm = oNumbers.FSingleRequired(
        "tolerance-mm",
        "--tolerance-mm is required: the assembly check treats surfaces closer than this as "
        + "touching, it must span at least two voxels, and it takes no default (ADR-0024).");
    if (oNumbers.BRefused(Console.Error))
        return 2;
    List<string> aEncErrors = [];
    string strEncParts = oOpts.GetValueOrDefault("parts", PartsRegistry.StrResolveDir(Environment.CurrentDirectory));
    PartFeatures? oNodeFeatures = PartsRegistry.OLoadFeatures(
        strEncParts, SensorNodeEnclosureModel.StrPartId, aEncErrors);
    IReadOnlyList<MountingHole>? aNodeHoles = oNodeFeatures is null
        ? null : PartsRegistry.OLoadMountingHoles(strEncParts, oNodeFeatures, aEncErrors);
    if (oNodeFeatures is null || aNodeHoles is null)
    {
        foreach (string s in aEncErrors)
            Console.Error.WriteLine(s);
        return 1;
    }
    string[] aEncAccept = oOpts.TryGetValue("accept-unverified-access", out string? strEncAccept)
        ? strEncAccept.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        : [];

    try
    {
        SensorNodeEnclosureRunResult oEnc = SensorNodeEnclosureRun.Execute(
            SensorNodeEnclosureParams.ODefault(), fEncVoxelMm, oNodeFeatures, aNodeHoles, fEncTolMm, aEncAccept,
            oOpts.GetValueOrDefault("artifacts", "artifacts"),
            oOpts.GetValueOrDefault("ledger", "ledger.db"),
            BuildCommit.StrCurrent);
        Console.WriteLine($"PASS  {SensorNodeEnclosureModel.StrModelId} (voxel {fEncVoxelMm:F4} mm)");
        foreach (SensorNodeEnclosurePartResult o in new[] { oEnc.Base, oEnc.Lid })
        {
            Console.WriteLine(
                $"  run {o.RunId} {o.Part,-4}  {o.Geometry.BBoxXMm:F2} x {o.Geometry.BBoxYMm:F2} x "
                + $"{o.Geometry.BBoxZMm:F2} mm  sha256:{o.ArtifactSha256}");
            Console.WriteLine($"            {o.ArtifactPath}");
        }
        Console.WriteLine(
            $"  Assembly check PASSED; access accepted unverified: {string.Join(", ", oEnc.Fit.AccessAccepted.Select(s => s.Split(':')[0]))}");
        return 0;
    }
    catch (Exception e) when (e is ResolutionFloorException or GeometryValidationException
                                 or ArgumentException or AssemblyCheckFailedException)
    {
        Console.Error.WriteLine(e.Message);
        return 1;
    }
}

if (args is ["run-module-plate", ..])
{
    if (!CommandOptions.BTryRead(args, Console.Error, out CommandOptions? oRead))
        return 2;
    IReadOnlyDictionary<string, string> oOpts = oRead.Values;
    if (!oOpts.TryGetValue("part", out string? strPlatePart))
    {
        Console.Error.WriteLine("--part is required: the registry id of the board, such as electronic/<name>.");
        return 2;
    }
    if (!VoxelOption.BTryRead(oOpts, out float fPlateVoxelMm, out string strPlateVoxelError))
    {
        Console.Error.WriteLine(strPlateVoxelError);
        return 2;
    }
    // Every figure is required: the board comes from the registry, the rest is
    // the caller's choice or the printer's, and none takes a default (ADR-0028).
    string[] aPlateFlags =
    [
        "plate-thickness-mm", "margin-mm", "post-height-mm",
        "post-diameter-mm", "screw-diameter-mm", "hole-clearance-mm",
    ];
    NumberOptions oNumbers = new(oOpts);
    Dictionary<string, float> oPlateMm = [];
    foreach (string strFlag in aPlateFlags)
    {
        oPlateMm[strFlag] = oNumbers.FSingleRequired(
            strFlag, $"--{strFlag} is required and takes no default (ADR-0028).");
    }
    if (oNumbers.BRefused(Console.Error))
        return 2;
    List<string> aPlateErrors = [];
    PcbOutline? oPlateBoard = PartsRegistry.OLoadPcbOutline(
        oOpts.GetValueOrDefault("parts", PartsRegistry.StrResolveDir(Environment.CurrentDirectory)),
        strPlatePart, aPlateErrors);
    if (oPlateBoard is null)
    {
        foreach (string s in aPlateErrors)
            Console.Error.WriteLine(s);
        return 1;
    }

    try
    {
        ScanBenchRunResult oPlate = ModulePlateRun.Execute(
            new ModulePlateParams
            {
                Board = oPlateBoard,
                PlateThicknessMm = oPlateMm["plate-thickness-mm"],
                MarginMm = oPlateMm["margin-mm"],
                PostHeightMm = oPlateMm["post-height-mm"],
                PostDiameterMm = oPlateMm["post-diameter-mm"],
                ScrewDiameterMm = oPlateMm["screw-diameter-mm"],
                HoleClearanceMm = oPlateMm["hole-clearance-mm"],
            },
            fPlateVoxelMm,
            oOpts.GetValueOrDefault("artifacts", "artifacts"),
            oOpts.GetValueOrDefault("ledger", "ledger.db"),
            BuildCommit.StrCurrent);
        Console.WriteLine($"PASS  {ModulePlateModel.StrModelId} (voxel {fPlateVoxelMm:F4} mm) for {oPlateBoard.PartId}");
        Console.WriteLine(
            $"  run {oPlate.RunId}  {oPlate.Geometry.BBoxXMm:F2} x {oPlate.Geometry.BBoxYMm:F2} x "
            + $"{oPlate.Geometry.BBoxZMm:F2} mm  {oPlateBoard.Holes.Count} posts  sha256:{oPlate.ArtifactSha256}");
        Console.WriteLine($"            {oPlate.ArtifactPath}");
        return 0;
    }
    catch (Exception e) when (e is ResolutionFloorException or GeometryValidationException or ArgumentException)
    {
        Console.Error.WriteLine(e.Message);
        return 1;
    }
}

if (args is ["compensate", ..])
{
    if (!CommandOptions.BTryRead(args, Console.Error, out CommandOptions? oRead))
        return 2;
    IReadOnlyDictionary<string, string> oOpts = oRead.Values;

    if (!oOpts.TryGetValue("comparison", out string? strComparison))
    {
        Console.Error.WriteLine(
            "--comparison <sha256> is required: a compensation is a reading of one "
            + "recorded measurement, not a fresh calculation.");
        return 2;
    }
    if (!oOpts.ContainsKey("propose-to-profile") && oRead.BRefusedAsUnused(
            Console.Error,
            "is given without --propose-to-profile, so it would not be used: it is read only when "
            + "a proposal is sent to the studio.",
            "machines", "machine-id", "gcode", "studio"))
    {
        return 2;
    }
    NumberOptions oNumbers = new(oOpts);
    double fMaxSpread = oNumbers.FDoubleRequired(
        "max-axis-spread-pct",
        "--max-axis-spread-pct is required and takes no default. How much X/Y "
        + "disagreement still permits a single shrinkage factor is a process "
        + "judgement, not a constant this tool may pick for you.");
    if (oNumbers.BRefused(Console.Error))
        return 2;

    try
    {
        CompensationRunResult oResult = CompensationRun.Execute(
            oOpts.GetValueOrDefault("artifacts", "artifacts"),
            oOpts.GetValueOrDefault("ledger", "ledger.db"),
            strComparison,
            fMaxSpread,
            BuildCommit.StrCurrent);

        CompensationProposal oProp = oResult.Proposal;
        Console.WriteLine($"run {oResult.RunId}: {oProp.Verdict}  (material: {oResult.Material}, "
            + $"spool: {oResult.FilamentRef})");
        Console.WriteLine($"  {oProp.Reason}");
        if (oProp.Actionable)
        {
            Console.WriteLine(
                $"  nominal XY {oProp.NominalXyMm:F3} mm, measured {oProp.MeasuredXyMm:F3} mm "
                + $"(spread {oProp.AxisSpreadPct:F3} pts)");
            Console.WriteLine(
                "  hand this pair to AdvancedStudio's shrinkage calculator; this tool "
                + "does not compute slicer settings.");
        }
        if (oProp.ZDeviationPct is double fZDev)
            Console.WriteLine($"  z deviated {fZDev:F3} % — reported separately, never folded into XY");
        Console.WriteLine($"  record sha256:{oResult.RecordSha256}");

        if (oOpts.TryGetValue("propose-to-profile", out string? strProfileKey))
        {
            // Required only on this branch. `compensate` alone computes and
            // records without knowing anything about the machine — measuring
            // an uncalibrated printer is how you discover it is uncalibrated,
            // and demanding the registry to do that would make the diagnosis
            // impossible. Proposing is the step that needs the machine.
            if (!oOpts.TryGetValue("machines", out string? strMachines)
                || !oOpts.TryGetValue("machine-id", out string? strMachineId))
            {
                Console.Error.WriteLine(
                    "--propose-to-profile also requires --machines <machines.json> and "
                    + "--machine-id <id>. A shrinkage figure is only about the material if "
                    + "the machine's axes are known good; without that, part of it is the "
                    + "machine, stored under the material's name. The comparison above is "
                    + "recorded either way.");
                return 2;
            }

            MachineCalibration oMachine = MachineCalibration.ORead(strMachines, strMachineId);
            Console.WriteLine($"  calibration: {oMachine.State} — {oMachine.Reason}");

            // The flow the part was printed at, from its own G-code
            // (AdvancedStudio ADR-0004). The comparison does not record which
            // G-code was printed, so it is named here. A file with no flow
            // ratio fails rather than proposing without one.
            double? fPrintedFlow = null;
            if (oOpts.TryGetValue("gcode", out string? strGcode))
            {
                fPrintedFlow = GcodeFlowRatio.FRead(strGcode);
                Console.WriteLine(
                    $"  printed flow: {fPrintedFlow.Value.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)} "
                    + $"(from {Path.GetFileName(strGcode)})");
            }
            else
            {
                Console.WriteLine(
                    "  printed flow: not declared — pass --gcode <file the part was printed from> "
                    + "so the studio can check it matches the profile's calibrated flow");
            }

            string strConfirmation = CompensationRun.StrPropose(
                oResult,
                oOpts.GetValueOrDefault("studio", StudioAddress.StrDefaultUrl).TrimEnd('/'),
                strProfileKey,
                oMachine,
                fPrintedFlow);
            Console.WriteLine(
                $"  proposal {strConfirmation} — awaiting human approval in the studio dashboard");
        }
        return oProp.Actionable ? 0 : 1;
    }
    catch (Exception e) when (e is CompensationException or ArgumentException)
    {
        Console.Error.WriteLine(e.Message);
        return 1;
    }
}

if (args is ["handoff", ..])
{
    if (!CommandOptions.BTryRead(args, Console.Error, out CommandOptions? oRead))
        return 2;
    IReadOnlyDictionary<string, string> oOpts = oRead.Values;

    NumberOptions oNumbers = new(oOpts);
    long nRunId = oNumbers.NInt64Required("run", "--run <ledger run id> is required.");
    if (oNumbers.BRefused(Console.Error))
        return 2;
    if (!oOpts.TryGetValue("stage", out string? strStage))
    {
        Console.Error.WriteLine("--stage <dir> is required (the slicing workspace to copy the artifact into).");
        return 2;
    }
    if (oRead.BFlag("offline") && oRead.BRefusedAsUnused(
            Console.Error,
            "is given with --offline, which does not use it: an offline handoff contacts no studio.",
            "studio"))
    {
        return 2;
    }

    try
    {
        HandoffResult oResult = StudioHandoff.Execute(
            strArtifactsDir: oOpts.GetValueOrDefault("artifacts", "artifacts"),
            strLedgerPath: oOpts.GetValueOrDefault("ledger", "ledger.db"),
            nRunId: nRunId,
            strStageDir: strStage,
            strStudioUrl: oOpts.GetValueOrDefault("studio", StudioAddress.StrDefaultUrl).TrimEnd('/'),
            strGcodeFilename: oOpts.GetValueOrDefault("print"),
            bOffline: oRead.BFlag("offline"),
            strUploadFilename: oOpts.GetValueOrDefault("upload"));

        Console.WriteLine($"handoff {oResult.HandoffId}: {oResult.Status}");
        Console.WriteLine($"  staged  {oResult.StagedStlPath}");
        if (oResult.UploadProposalId.Length > 0)
            Console.WriteLine($"  upload proposal {oResult.UploadProposalId} — awaiting human approval");
        if (oResult.ProposalId.Length > 0)
            Console.WriteLine($"  print proposal  {oResult.ProposalId} — awaiting human approval");
        if (oResult.WillRun.Length > 0)
            Console.WriteLine($"  will run: {oResult.WillRun}");
        return 0;
    }
    catch (StudioUnreachableException e)
    {
        // The handoff states the fact; the advice is this route's, where
        // --offline is an option the caller can give (ADR-0033). It names
        // the options an offline handoff refuses, so the rerun is not refused.
        Console.Error.WriteLine(
            e.Message + " Start studio-core, or rerun with --offline, and without --studio, --upload "
            + "or --print, to record a staged-offline handoff.");
        return 1;
    }
    catch (HandoffException e)
    {
        Console.Error.WriteLine(e.Message);
        return 1;
    }
}

if (args is ["verify-artifact", ..])
{
    // Second opinion on a run's sidecar from Blender's mesh kernel (ADR-0017).
    //   --run <id>               ledger run id of an STL-producing run (required)
    //   --blender <exe>          Blender executable (default: $ODC_BLENDER); absent → skipped, exit 3
    //   --volume-tol-pct <v>     required, no default: a default percentage is a number nobody measured
    //   --bbox-tol-mm <v>        default 2 x the run's voxel size, recorded with that derivation
    //   --artifacts / --ledger   as for run-enclosure
    if (!CommandOptions.BTryRead(args, Console.Error, out CommandOptions? oRead))
        return 2;
    IReadOnlyDictionary<string, string> oOpts = oRead.Values;
    NumberOptions oNumbers = new(oOpts);
    long nRunId = oNumbers.NInt64Required("run", "--run <ledger run id> is required.");
    double fVolTol = oNumbers.FDoubleRequired(
        "volume-tol-pct",
        "--volume-tol-pct is required and takes no default: two kernels count volume "
        + "differently by about a voxel shell, and how much of that you accept is a "
        + "decision, not a constant.");
    double? fBboxTol = oNumbers.FDouble("bbox-tol-mm");
    if (oNumbers.BRefused(Console.Error))
        return 2;
    string? strBlender = oOpts.GetValueOrDefault("blender") ?? Environment.GetEnvironmentVariable("ODC_BLENDER");
    if (string.IsNullOrWhiteSpace(strBlender) || !File.Exists(strBlender))
    {
        // Skipped is honest; it is not a pass, and it writes no record.
        Console.Error.WriteLine(
            $"verify-artifact SKIPPED: no Blender at '{strBlender ?? "(unset)"}'. " +
            "Pass --blender <exe> or set ODC_BLENDER. No verification record was written.");
        return 3;
    }

    try
    {
        CrossCheckResult oResult = BlenderCrossCheck.Execute(
            strArtifactsDir: oOpts.GetValueOrDefault("artifacts", "artifacts"),
            strLedgerPath: oOpts.GetValueOrDefault("ledger", "ledger.db"),
            nRunId: nRunId,
            strBlenderExe: strBlender,
            fVolumeTolPct: fVolTol,
            fBboxTolMm: fBboxTol,
            strCommit: BuildCommit.StrCurrent);

        Console.WriteLine($"verification {oResult.VerificationRunId}: {(oResult.Passed ? "AGREES" : "DISAGREES")}  (Blender {oResult.Measurement.BlenderVersion})");
        foreach (ClaimCheck c in oResult.Claims)
        {
            string strTol = c.ToleranceKind == "pct" ? $"{c.Tolerance:F3} %" : $"{c.Tolerance:F3} mm";
            Console.WriteLine($"  {(c.Agrees ? "ok  " : "FAIL")} {c.Claim,-16} sidecar {c.Sidecar,10:F3}  blender {c.Blender,10:F3}  delta {c.Delta,8:F3}  tol {strTol}");
        }
        Console.WriteLine($"  {(oResult.Manifold ? "ok  " : "FAIL")} watertight        non-manifold {oResult.Measurement.NonManifoldEdges}, boundary {oResult.Measurement.BoundaryEdges}");
        Console.WriteLine($"  record     sha256:{oResult.RecordSha256}");
        return oResult.Passed ? 0 : 1;
    }
    catch (CrossCheckException e)
    {
        Console.Error.WriteLine(e.Message);
        return 1;
    }
}

if (args is ["render-thumbnail", ..])
{
    // A picture of a run's artifact, with the settings that produced it (ADR-0022).
    //   --run <id>               ledger run id of an STL-producing run (required)
    //   --blender <exe>          Blender executable (default: $ODC_BLENDER); absent → skipped, exit 3
    //   --artifacts / --ledger   as for run-enclosure
    //
    // There is no tolerance argument because there is nothing to judge. This
    // renders and records; it does not check anything, and the record says so.
    if (!CommandOptions.BTryRead(args, Console.Error, out CommandOptions? oRead))
        return 2;
    IReadOnlyDictionary<string, string> oOpts = oRead.Values;
    NumberOptions oNumbers = new(oOpts);
    long nRunId = oNumbers.NInt64Required("run", "--run <ledger run id> is required.");
    if (oNumbers.BRefused(Console.Error))
        return 2;
    string? strBlender = oOpts.GetValueOrDefault("blender") ?? Environment.GetEnvironmentVariable("ODC_BLENDER");
    if (string.IsNullOrWhiteSpace(strBlender) || !File.Exists(strBlender))
    {
        Console.Error.WriteLine(
            $"render-thumbnail SKIPPED: no Blender at '{strBlender ?? "(unset)"}'. " +
            "Pass --blender <exe> or set ODC_BLENDER. No thumbnail record was written.");
        return 3;
    }

    try
    {
        ThumbnailResult oThumb = ThumbnailRender.Execute(
            strArtifactsDir: oOpts.GetValueOrDefault("artifacts", "artifacts"),
            strLedgerPath: oOpts.GetValueOrDefault("ledger", "ledger.db"),
            nRunId: nRunId,
            strBlenderExe: strBlender,
            strCommit: BuildCommit.StrCurrent);

        Console.WriteLine($"thumbnail {oThumb.ThumbnailRunId} of run {nRunId}  (Blender {oThumb.Settings.BlenderVersion})");
        Console.WriteLine($"  extent     {oThumb.Settings.ExtentX:F3} x {oThumb.Settings.ExtentY:F3} x {oThumb.Settings.ExtentZ:F3} mm");
        Console.WriteLine($"  render     {oThumb.Settings.Engine} {oThumb.Settings.Projection} {oThumb.Settings.ResolutionPx}px, AA {oThumb.Settings.AntiAliasing}");
        Console.WriteLine($"  image      sha256:{oThumb.ImageSha256}");
        Console.WriteLine($"  record     sha256:{oThumb.RecordSha256}");
        Console.WriteLine("  note       a picture, not a measurement: use verify-artifact for a claim about numbers.");
        return 0;
    }
    catch (ThumbnailException e)
    {
        Console.Error.WriteLine(e.Message);
        return 1;
    }
}

string strTool = Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "unknown";
string strPicoGK = typeof(PicoGK.Library).Assembly.GetName().Version?.ToString() ?? "unknown";

Console.WriteLine($"OpenDesignCore {strTool}");
Console.WriteLine($"PicoGK assembly {strPicoGK} (pinned package 2.2.0, ADR-0008)");
Console.WriteLine($"ShapeKernel: compiled from submodule tag ShapeKernel-v2.1.0");
Console.WriteLine();
Console.WriteLine("usage: OpenDesignCore validate-data [dir] [--parts <dir>]");
Console.WriteLine("       OpenDesignCore run-enclosure --voxel-mm <v> [--part <id>] [--clearance-mm <v>] [--wall-mm <v>]");
Console.WriteLine("                                    [--data <dir>] [--parts <dir>] [--artifacts <dir>] [--ledger <path>]");
Console.WriteLine("       OpenDesignCore run-cradle --stl <path> --units <mm|cm|m|in|ft> --voxel-mm <v> --clearance-mm <v>");
Console.WriteLine("                                 --scan-origin <cad-export|metrology-scan|photogrammetry>");
Console.WriteLine("                                 [--scale-ref <length-mm>:<what was measured, and how>]");
Console.WriteLine("                                 [--scale-ref-span <span in file units>]   (required for photogrammetry;");
Console.WriteLine("                                                                            scale is derived, --scale refused)");
Console.WriteLine("                                 [--wall-mm <v>] [--split <0..1>] [--scale <f>]");
Console.WriteLine("                                 [--artifacts <dir>] [--ledger <path>]");
Console.WriteLine("       OpenDesignCore run-calibration-block --instrument-accuracy-mm <v> --voxel-mm <v>");
Console.WriteLine("                                            [--x-mm <v>] [--y-mm <v>] [--z-mm <v>] [--step-z-mm <v>]");
Console.WriteLine("                                            [--tall-depth-y-mm <v>] [--artifacts <dir>] [--ledger <path>]");
Console.WriteLine("       OpenDesignCore run-lens-gauge --voxel-mm <v> [--bore-start-mm <v>] [--bore-step-mm <v>]");
Console.WriteLine("                                     [--bore-count <n>] [--bore-spacing-mm <v>] [--edge-margin-mm <v>]");
Console.WriteLine("                                     [--plate-thickness-mm <v>] [--tally-dot-mm <v>]");
Console.WriteLine("                                     [--artifacts <dir>] [--ledger <path>]");
Console.WriteLine("       OpenDesignCore run-camera-mount --voxel-mm <v> --tolerance-mm <v> [--parts <dir>]");
Console.WriteLine("                                       [--accept-unverified-access <id>,<id>,...]");
Console.WriteLine("                                       [--lens-axis-from-low-x-edge-mm <v>] [--lens-on-low-z-face <true|false>]");
Console.WriteLine("                                       [--barrel-diameter-mm <v>] [--bore-diameter-mm <v>] [--barrel-free-length-mm <v>]");
Console.WriteLine("                                       [--lip-diameter-mm <v>] [--axis-to-usb-edge-mm <v>] [--board-length-mm <v>]");
Console.WriteLine("                                       [--floor-drop-mm <v>] [--bore-land-mm <v>] [--plate-thickness-mm <v>]");
Console.WriteLine("                                       [--lip-pocket-mm <v>] [--base-thickness-mm <v>] [--base-front-mm <v>]");
Console.WriteLine("                                       [--base-back-mm <v>] [--width-mm <v>] [--plate-headroom-mm <v>]");
Console.WriteLine("                                       [--lens-tip-from-pcb-mm <v>] [--artifacts <dir>] [--ledger <path>]");
Console.WriteLine("       OpenDesignCore run-sensor-node-enclosure --voxel-mm <v> --tolerance-mm <v> [--parts <dir>]");
Console.WriteLine("                                                [--accept-unverified-access <id>,<id>,...]");
Console.WriteLine("                                                [--artifacts <dir>] [--ledger <path>]");
Console.WriteLine("       OpenDesignCore run-module-plate --part <registry id> --voxel-mm <v> --plate-thickness-mm <v>");
Console.WriteLine("                                       --margin-mm <v> --post-height-mm <v> --post-diameter-mm <v>");
Console.WriteLine("                                       --screw-diameter-mm <v> --hole-clearance-mm <v>");
Console.WriteLine("                                       [--parts <dir>] [--artifacts <dir>] [--ledger <path>]");
Console.WriteLine("       OpenDesignCore compare --design <stl> --units <u> --voxel-mm <v> --material <m>");
Console.WriteLine("                              (--scan <stl> --scan-origin <cad-export|metrology-scan|photogrammetry>");
Console.WriteLine("                                 [--scale-ref <length-mm>:<what was measured, and how>]");
Console.WriteLine("                                 [--scale-ref-span <span in file units>]");
Console.WriteLine("                                 [--scan-accuracy-mm <v>]");
Console.WriteLine("                               | --measured <X>x<Y>x<Z>, or <X>x<Y>x<Zlow>x<Zhigh> with --nominal-step-z-mm <v>)");
Console.WriteLine("                              (each measured dimension takes 1..n comma-separated readings)");
Console.WriteLine("                              [--instrument-accuracy-mm <v>]");
Console.WriteLine("                              [--filament-ref <catalog>:<dataset-version>:<path>[#uuid]]");
Console.WriteLine("                              [--artifacts <dir>] [--ledger <path>]");
Console.WriteLine("       OpenDesignCore compensate --comparison <sha256> --max-axis-spread-pct <v>");
Console.WriteLine("                                 [--propose-to-profile <key> --machines <path> --machine-id <id>");
Console.WriteLine("                                  [--gcode <file the part was printed from>] [--studio <url>]]");
Console.WriteLine("                                 [--artifacts <dir>] [--ledger <path>]");
Console.WriteLine("       OpenDesignCore handoff --run <id> --stage <dir>");
Console.WriteLine("                              ([--studio <url>] [--upload <gcode>] [--print <gcode>] | --offline)");
Console.WriteLine("                              [--artifacts <dir>] [--ledger <path>]");
Console.WriteLine("       OpenDesignCore verify-artifact --run <id> --volume-tol-pct <v> [--blender <exe>]");
Console.WriteLine("                                      [--bbox-tol-mm <v>] [--artifacts <dir>] [--ledger <path>]");
Console.WriteLine("       OpenDesignCore render-thumbnail --run <id> [--blender <exe>]");
Console.WriteLine("                                       [--artifacts <dir>] [--ledger <path>]");
Console.WriteLine("                                       (a picture, not a measurement -- ADR-0022)");
Console.WriteLine();
Console.WriteLine("A number is written with a decimal point and no unit, such as 2.5. A decimal comma,");
Console.WriteLine("a unit, NaN and Infinity are refused. Only --measured takes a comma: there it separates");
Console.WriteLine("repeated readings of one dimension, so 40,5 is two readings.");
Console.WriteLine();
Console.WriteLine("A command reads only the options listed for it here. An option it does not have, an");
Console.WriteLine("option given twice, an option with no value and a word that is no option are each");
Console.WriteLine("refused with exit code 2, before anything is run. A value does not begin with --.");
Console.WriteLine("compare takes the options of one form: --scan-origin, --scale-ref and --scale-ref-span");
Console.WriteLine("go with --scan, --nominal-step-z-mm with four dimensions given to --measured. It takes");
Console.WriteLine("one accuracy, --instrument-accuracy-mm or --scan-accuracy-mm, and reads either on both");
Console.WriteLine("forms. --scale-ref-span needs --scale-ref.");
Console.WriteLine("compensate takes --machines, --machine-id, --gcode and --studio only with");
Console.WriteLine("--propose-to-profile. handoff --offline takes no --studio, --upload or --print.");

// Reached with no arguments, and also when args[0] is not one of the
// commands above. Until 2026-12-20 a misspelt command returned 0 like a
// request for help, so a script that mistyped one saw success.
if (args.Length > 0 && args[0] is not ("help" or "--help" or "-h"))
{
    Console.Error.WriteLine($"Unknown command '{args[0]}'. The usage text lists the commands.");
    return 2;
}
return 0;
