using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using OpenDesignCore.Mcp;
using Xunit;

namespace OpenDesignCore.Tests;

/// <summary>
/// The tool methods and their guards. Transport is the SDK's business; what is
/// ours is what the tools accept, refuse, and return.
/// </summary>
[Collection(ProcessEnvironmentCollection.StrName)]
public sealed class McpToolsTests : IDisposable
{
    private readonly string _strPrevRoot = Environment.GetEnvironmentVariable("ODC_ROOT") ?? "";
    private readonly string _strPrevRegistry =
        Environment.GetEnvironmentVariable(OpenDesignCore.Data.PartsRegistry.StrEnvVar) ?? "";
    private readonly string _strTempDir =
        Directory.CreateTempSubdirectory("odc-mcp-tests").FullName;

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("ODC_ROOT", _strPrevRoot.Length > 0 ? _strPrevRoot : null);
        Environment.SetEnvironmentVariable(
            OpenDesignCore.Data.PartsRegistry.StrEnvVar, _strPrevRegistry.Length > 0 ? _strPrevRegistry : null);
        Directory.Delete(_strTempDir, recursive: true);
    }

    /// <summary>
    /// The top-level <c>commit</c> of a sidecar written by this build (ADR-0032).
    /// Until 2026-12-21 every run over MCP recorded the word <c>mcp</c> there.
    /// </summary>
    private static string StrBuildCommitField =>
        "\"commit\":\"" + OpenDesignCore.Provenance.BuildCommit.StrCurrent + "\"";

    private static string StrRepoRoot()
    {
        DirectoryInfo? oDir = new(AppContext.BaseDirectory);
        while (oDir is not null && !File.Exists(Path.Combine(oDir.FullName, "OpenDesignCore.sln")))
            oDir = oDir.Parent;
        Assert.NotNull(oDir);
        return oDir.FullName;
    }

    /// <summary>Run rows only: <c>list_runs</c> reads the ledger, not the store.</summary>
    private void SeedRuns(int nCount)
    {
        using OpenDesignCore.Provenance.Ledger oLedger = new(Path.Combine(_strTempDir, "ledger.db"));
        for (int i = 1; i <= nCount; i++)
        {
            oLedger.NAppend(new OpenDesignCore.Provenance.RunRecord
            {
                CreatedUtc = "2026-12-21T00:00:00.0000000Z",
                Model = "enclosure-shell/0.1",
                VoxelSizeMm = "0.20",
                InputsJson = "{}",
                VersionsJson = "{}",
                ArtifactSha256 = i.ToString("x64", CultureInfo.InvariantCulture),
                ProvenanceSha256 = i.ToString("x64", CultureInfo.InvariantCulture),
                Passed = true,
            });
        }
    }

    private static long[] AIds(string strJson)
    {
        using JsonDocument oDoc = JsonDocument.Parse(strJson);
        return [.. oDoc.RootElement.EnumerateArray().Select(o => o.GetProperty("id").GetInt64())];
    }

    /// <summary>
    /// A limit outside the range is refused, not moved into it (ADR-0033).
    /// Measured over stdio on <c>main</c> at <c>589a4d20</c> with a ledger of
    /// 205 runs: limits 0 and -5 returned one run, and limits 201 and 500
    /// returned the same 200 runs as limit 200, each with no error and
    /// nothing in the reply to say the limit had been changed.
    /// </summary>
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(-5)]
    [InlineData(201)]
    [InlineData(500)]
    [InlineData(int.MinValue)]
    [InlineData(int.MaxValue)]
    public void ListRuns_RefusesALimitOutsideItsRange_NamingTheRangeAndTheValueSent(int nLimit)
    {
        Environment.SetEnvironmentVariable("ODC_ROOT", _strTempDir);

        McpGuardException oEx = Assert.Throws<McpGuardException>(() => OdcTools.ListRuns(nLimit));

        Assert.Equal(
            $"limit must be from 1 to 200; the call gave {nLimit.ToString(CultureInfo.InvariantCulture)}. " +
            "Nothing was listed.",
            oEx.Message);
        // Refused before the ledger is opened: opening it would create the file.
        Assert.False(File.Exists(Path.Combine(_strTempDir, "ledger.db")), "A refused list_runs opened the ledger.");
    }

    [Fact]
    public void ListRuns_ReturnsTheNewestRunsUpToTheLimit_NewestLast()
    {
        Environment.SetEnvironmentVariable("ODC_ROOT", _strTempDir);
        SeedRuns(3);

        Assert.Equal([3L], AIds(OdcTools.ListRuns(1)));
        Assert.Equal([2L, 3L], AIds(OdcTools.ListRuns(2)));
        Assert.Equal([1L, 2L, 3L], AIds(OdcTools.ListRuns(McpGuard.NMaxListRows)));
        Assert.Equal([1L, 2L, 3L], AIds(OdcTools.ListRuns()));
    }

    /// <summary>
    /// The range a caller reads in the tool's schema is the one the guard
    /// holds. An attribute cannot be built from the constant, so this test
    /// is what keeps the two from drifting.
    /// </summary>
    [Fact]
    public void ListRuns_ItsLimitDescriptionStatesTheRangeTheGuardHolds()
    {
        System.Reflection.ParameterInfo oLimit =
            Assert.Single(typeof(OdcTools).GetMethod(nameof(OdcTools.ListRuns))!.GetParameters());
        string strDescription = Assert.Single(
            oLimit.GetCustomAttributes(typeof(System.ComponentModel.DescriptionAttribute), false)
                .Cast<System.ComponentModel.DescriptionAttribute>()).Description;

        Assert.Contains(
            $"from 1 to {McpGuard.NMaxListRows.ToString(CultureInfo.InvariantCulture)}", strDescription);
        Assert.Contains("refused", strDescription);
    }

    [Fact]
    public void ListModels_DeclaresEveryModelAndItsFloor()
    {
        using JsonDocument oDoc = JsonDocument.Parse(OdcTools.ListModels());
        List<string> aIds = [.. oDoc.RootElement.EnumerateArray().Select(o => o.GetProperty("id").GetString()!)];

        Assert.Contains("enclosure-shell/0.1", aIds);
        Assert.Contains("scan-cradle/0.1", aIds);
        Assert.All(oDoc.RootElement.EnumerateArray(),
            o => Assert.False(string.IsNullOrWhiteSpace(o.GetProperty("resolution_floor").GetString())));
    }

    /// <summary>
    /// Every model the engine declares must appear in the catalogue.
    ///
    /// <para>
    /// This test replaces the hole that let `calibration-block/0.2` sit missing
    /// from `list_models` from the day it shipped until 2026-09-25. The check
    /// above asserts `Contains` on ids written out by hand, so it cannot fail
    /// when a model is added — it was named `...DeclaresBothModels` and stayed
    /// true while the engine grew to four. A catalogue that nothing compares
    /// against the thing it catalogues goes stale silently, which is this
    /// repo's recurring failure and the reason
    /// `tests/firmware_identity_roster.rs` exists in the sibling project.
    /// </para>
    ///
    /// <para>
    /// Models are found by reflection on the `StrModelId` const every model
    /// declares, so adding a model to the engine and not to the catalogue is a
    /// red test rather than a quiet omission. A model that genuinely cannot be
    /// run here is still listed, with a null `run_tool` saying so.
    /// </para>
    /// </summary>
    [Fact]
    public void ListModels_OmitsNoModelTheEngineDeclares()
    {
        // Scoped to the Models namespace on purpose. `StrModelId` is spelled the
        // same in two unrelated roles here: a geometry model's id, and a record
        // schema's id in Verification (`blender-crosscheck/0.1`,
        // `dimensional-compare/0.1`, `compensation-proposal/0.1`,
        // `blender-thumbnail/0.1`). The first version of this test found all
        // eight and demanded the catalogue list records it has no business
        // listing. The namespace is the real boundary; the shared name is a
        // GLOSSARY problem for another change.
        List<string> aDeclared = [.. typeof(OpenDesignCore.Models.EnclosureShellModel).Assembly
            .GetTypes()
            .Where(t => t.Namespace == "OpenDesignCore.Models")
            .Select(t => t.GetField(
                "StrModelId",
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static))
            .Where(f => f is not null && f.IsLiteral && f.FieldType == typeof(string))
            .Select(f => (string)f!.GetRawConstantValue()!)
            .Distinct()];

        Assert.True(aDeclared.Count >= 4, $"expected the engine to declare several models, found {aDeclared.Count}");

        using JsonDocument oDoc = JsonDocument.Parse(OdcTools.ListModels());
        List<string> aListed = [.. oDoc.RootElement.EnumerateArray().Select(o => o.GetProperty("id").GetString()!)];

        List<string> aMissing = [.. aDeclared.Where(s => !aListed.Contains(s))];
        Assert.True(
            aMissing.Count == 0,
            $"the engine declares [{string.Join(", ", aMissing)}] but list_models does not offer "
            + $"them. Listed: [{string.Join(", ", aListed)}]. A model absent from the catalogue "
            + "cannot be asked about; if it cannot be run here, list it with a null run_tool.");
    }

    [Fact]
    public void ListModels_SaysWhichModelsItCannotActuallyRun()
    {
        // The catalogue lists more models than this server can run, so it has to
        // say which — otherwise listing them turns a silent omission into a
        // silent lie, which is worse.
        using JsonDocument oDoc = JsonDocument.Parse(OdcTools.ListModels());

        Dictionary<string, string?> oRunTools = oDoc.RootElement.EnumerateArray().ToDictionary(
            o => o.GetProperty("id").GetString()!,
            o => o.GetProperty("run_tool").ValueKind == JsonValueKind.Null
                ? null
                : o.GetProperty("run_tool").GetString());

        Assert.Equal("run_enclosure", oRunTools["enclosure-shell/0.1"]);
        Assert.Equal("run_cradle", oRunTools["scan-cradle/0.1"]);
        Assert.Equal("run_webcam_stand", oRunTools[OpenDesignCore.Models.WebcamStandModel.StrModelId]);
        Assert.Equal(
            "run_scan_bench_camera_plate", oRunTools[OpenDesignCore.Models.ScanBenchCameraPlateModel.StrModelId]);
        Assert.Equal("run_scan_bench_pi_plate", oRunTools[OpenDesignCore.Models.ScanBenchPiPlateModel.StrModelId]);
        Assert.Equal("run_scan_bench_foot", oRunTools[OpenDesignCore.Models.ScanBenchFootModel.StrModelId]);
        Assert.Equal("run_scan_bench_washer", oRunTools[OpenDesignCore.Models.ScanBenchWasherModel.StrModelId]);
        Assert.Equal("run_printer_fit_gauge", oRunTools[OpenDesignCore.Models.PrinterFitGaugeModel.StrModelId]);
        Assert.Equal("run_module_plate", oRunTools[OpenDesignCore.Models.ModulePlateModel.StrModelId]);
        Assert.Null(oRunTools["calibration-block/0.2"]);
        Assert.Null(oRunTools[OpenDesignCore.Models.CameraMountModel.StrModelId]);
        Assert.Null(oRunTools["lens-fit-gauge/0.1"]);
    }

    /// <summary>Point the tools at a fixture registry (ADR-0016) for the duration of a test.</summary>
    private void UseFixtureRegistry()
    {
        Environment.SetEnvironmentVariable("ODC_ROOT", StrRepoRoot());
        Environment.SetEnvironmentVariable(
            OpenDesignCore.Data.PartsRegistry.StrEnvVar,
            TestRegistry.StrWrite(Path.Combine(_strTempDir, "OpenPartsCore")));
    }

    [Fact]
    public void ListParts_SeparatesOfferedFromNotOfferedAndNamesTheRegistry()
    {
        UseFixtureRegistry();

        using JsonDocument oDoc = JsonDocument.Parse(OdcTools.ListParts());
        JsonElement oRoot = oDoc.RootElement;

        Assert.Equal("OpenPartsCore", oRoot.GetProperty("registry").GetProperty("repo").GetString());

        JsonElement oPart = Assert.Single(
            oRoot.GetProperty("offered").EnumerateArray(),
            o => o.GetProperty("id").GetString() == TestRegistry.StrFixtureId);
        Assert.Equal(TestRegistry.FX, oPart.GetProperty("envelope_mm").GetProperty("x").GetDouble());
        Assert.False(string.IsNullOrWhiteSpace(oPart.GetProperty("envelope_citation").GetString()));

        // Compact by default: ids only, with the count and the one shared reason.
        Assert.Equal(1, oRoot.GetProperty("not_offered_count").GetInt32());
        JsonElement oUnoffered = Assert.Single(oRoot.GetProperty("not_offered").EnumerateArray());
        Assert.Equal(TestRegistry.StrUnofferedId, oUnoffered.GetString());
        Assert.Contains("includeReasons", oRoot.GetProperty("not_offered_reason").GetString());
    }

    /// <summary>
    /// The verbose shape is opt-in. The first shape of list_parts was ~4.9k tokens
    /// for the shipped registry and pushed an 8k-context agent past its window.
    /// </summary>
    [Fact]
    public void ListParts_ReasonsAndFullCitationsAreOptIn()
    {
        UseFixtureRegistry();

        using JsonDocument oDoc = JsonDocument.Parse(OdcTools.ListParts(includeReasons: true, fullCitations: true));
        JsonElement oRoot = oDoc.RootElement;
        JsonElement oUnoffered = Assert.Single(oRoot.GetProperty("not_offered").EnumerateArray());
        Assert.Equal(TestRegistry.StrUnofferedId, oUnoffered.GetProperty("id").GetString());
        Assert.Contains("no envelope_mm", oUnoffered.GetProperty("reason").GetString());
        Assert.Equal(JsonValueKind.Null, oRoot.GetProperty("not_offered_reason").ValueKind);
    }

    [Fact]
    public void RunEnclosure_RefusesAnUnofferedPartWithItsReason()
    {
        UseFixtureRegistry();
        McpGuardException oEx = Assert.Throws<McpGuardException>(
            () => OdcTools.RunEnclosure(TestRegistry.StrUnofferedId, voxelMm: 0.5));
        Assert.Contains("not offered", oEx.Message);
        Assert.Contains("list_parts", oEx.Message);
    }

    [Fact]
    public void RunEnclosure_RefusesVoxelSizeFinerThanTheMcpLimit()
    {
        UseFixtureRegistry();
        McpGuardException oEx = Assert.Throws<McpGuardException>(
            () => OdcTools.RunEnclosure(TestRegistry.StrFixtureId, voxelMm: 0.001));
        Assert.Contains("finer than the MCP limit", oEx.Message);
    }

    [Fact]
    public void RunCradle_RefusesAutoUnits()
    {
        Environment.SetEnvironmentVariable("ODC_ROOT", _strTempDir);
        McpGuardException oEx = Assert.Throws<McpGuardException>(
            () => OdcTools.RunCradle("scan.stl", units: "auto", voxelMm: 0.4, clearanceMm: 0.4));
        Assert.Contains("AUTO is refused", oEx.Message);
    }

    [Fact]
    public void RunCradle_RefusesAnUndeclaredScanOrigin()
    {
        Environment.SetEnvironmentVariable("ODC_ROOT", _strTempDir);

        // Units are fine here; what is missing is the origin. The caller must
        // read why, not just that it failed (ADR-0019, and the refusal-
        // readability fix of 2026-09-07).
        McpGuardException oEx = Assert.Throws<McpGuardException>(
            () => OdcTools.RunCradle("scan.stl", units: "mm", voxelMm: 0.4, clearanceMm: 0.4));

        Assert.Contains("cad-export|metrology-scan|photogrammetry", oEx.Message);
        Assert.Contains("takes no default", oEx.Message);
    }

    [Fact]
    public void RunCradle_RefusesPhotogrammetryWithoutAScaleReference()
    {
        Environment.SetEnvironmentVariable("ODC_ROOT", _strTempDir);

        McpGuardException oEx = Assert.Throws<McpGuardException>(
            () => OdcTools.RunCradle(
                "scan.stl", units: "mm", voxelMm: 0.4, clearanceMm: 0.4, scanOrigin: "photogrammetry"));

        Assert.Contains("scale-free", oEx.Message);
    }

    /// <summary>
    /// A 100 mm cube at 0.05 mm with 0.4 mm clearance and the default 2.4 mm
    /// wall spans 105.6 x 105.6 x 103.2 mm, about 9.2e9 voxels. Until
    /// 2026-12-21 the voxel size passed and the build started; now the count
    /// is refused after the import and before any voxel work.
    /// </summary>
    [Fact]
    public void RunCradle_RefusesAScanPastTheVoxelBudget_AndRecordsNoRun()
    {
        Environment.SetEnvironmentVariable("ODC_ROOT", _strTempDir);
        WriteAsciiCubeStl(Path.Combine(_strTempDir, "big.stl"), 100.0);

        McpGuardException oEx = Assert.Throws<McpGuardException>(
            () => OdcTools.RunCradle(
                "big.stl", units: "mm", voxelMm: 0.05, clearanceMm: 0.4, scanOrigin: "metrology-scan"));

        Assert.Contains("over the MCP budget", oEx.Message);
        Assert.Contains("100.0 x 100.0 x 100.0 mm", oEx.Message);
        Assert.Contains("105.6 x 105.6 x 103.2 mm", oEx.Message);
        Assert.Contains("nothing was built and no run was recorded", oEx.Message);
        Assert.False(File.Exists(Path.Combine(_strTempDir, "ledger.db")), "A refused run_cradle opened the ledger.");

        // The scan is the only file in the store, and the refusal names it.
        string strStored = Assert.Single(
            Directory.GetFiles(Path.Combine(_strTempDir, "artifacts"), "*", SearchOption.AllDirectories));
        Assert.Contains(Path.GetFileNameWithoutExtension(strStored), oEx.Message);
    }

    /// <summary>An axis-aligned cube from the origin, as ASCII STL, edge in mm.</summary>
    private static void WriteAsciiCubeStl(string strPath, double fEdgeMm)
    {
        string S(double f) => f.ToString("R", CultureInfo.InvariantCulture);
        double e = fEdgeMm;
        double[][] aCorner =
        [
            [0, 0, 0], [e, 0, 0], [e, e, 0], [0, e, 0],
            [0, 0, e], [e, 0, e], [e, e, e], [0, e, e],
        ];
        // Two outward-wound triangles per face.
        int[][] aTri =
        [
            [0, 2, 1], [0, 3, 2], [4, 5, 6], [4, 6, 7],
            [0, 1, 5], [0, 5, 4], [2, 3, 7], [2, 7, 6],
            [1, 2, 6], [1, 6, 5], [3, 0, 4], [3, 4, 7],
        ];
        System.Text.StringBuilder oSb = new();
        oSb.AppendLine("solid cube");
        foreach (int[] aT in aTri)
        {
            oSb.AppendLine("  facet normal 0 0 0");
            oSb.AppendLine("    outer loop");
            foreach (int i in aT)
                oSb.AppendLine($"      vertex {S(aCorner[i][0])} {S(aCorner[i][1])} {S(aCorner[i][2])}");
            oSb.AppendLine("    endloop");
            oSb.AppendLine("  endfacet");
        }
        oSb.AppendLine("endsolid cube");
        File.WriteAllText(strPath, oSb.ToString());
    }

    /// <summary>
    /// Calls <c>run_webcam_stand</c> with the stated test values of
    /// <see cref="WebcamStandTests.OTestValues"/>, each overridable.
    /// </summary>
    private static string StrRunWebcamStand(
        double? voxelMm = null, double? railThicknessMm = null, string measuredFrom = "test values, not a webcam")
    {
        OpenDesignCore.Models.WebcamStandParams o = WebcamStandTests.OTestValues();
        return OdcTools.RunWebcamStand(
            clipWidthMm: o.ClipWidthMm,
            clipMinGripMm: o.ClipMinGripMm,
            clipMaxGripMm: o.ClipMaxGripMm,
            clipFrontLipDepthMm: o.ClipFrontLipDepthMm,
            measuredFrom: measuredFrom,
            gripClearanceMm: o.GripClearanceMm,
            railThicknessMm: railThicknessMm ?? o.RailThicknessMm,
            railHeightMm: o.RailHeightMm,
            cheekWidthMm: o.CheekWidthMm,
            cheekHeightMm: o.CheekHeightMm,
            baseThicknessMm: o.BaseThicknessMm,
            baseWidthMm: o.BaseWidthMm,
            baseFrontMm: o.BaseFrontMm,
            baseBackMm: o.BaseBackMm,
            voxelMm: voxelMm ?? OpenDesignCore.Models.WebcamStandModel.FResolutionFloorMm(o));
    }

    [Fact]
    public void RunWebcamStand_RunsTheModelAndRecordsIt()
    {
        Environment.SetEnvironmentVariable("ODC_ROOT", _strTempDir);

        using JsonDocument oRun = JsonDocument.Parse(StrRunWebcamStand());
        Assert.True(File.Exists(oRun.RootElement.GetProperty("artifact_path").GetString()));

        // Read back through the server's own tools, as the assistant would.
        long nRunId = oRun.RootElement.GetProperty("run_id").GetInt64();
        using JsonDocument oRuns = JsonDocument.Parse(OdcTools.ListRuns());
        JsonElement oRow = Assert.Single(
            oRuns.RootElement.EnumerateArray(), o => o.GetProperty("id").GetInt64() == nRunId);
        Assert.Equal(OpenDesignCore.Models.WebcamStandModel.StrModelId, oRow.GetProperty("model").GetString());

        string strProvenance = OdcTools.GetProvenance(nRunId);
        Assert.Contains(StrBuildCommitField, strProvenance);
        Assert.Contains("grip_clearance_mm", strProvenance);
        Assert.Contains("test values, not a webcam", strProvenance);
    }

    [Fact]
    public void RunWebcamStand_TakesNoDefaultForAnyFigure()
    {
        // run_enclosure and run_cradle default their clearance and wall. This
        // tool must not: a defaulted clip width is a webcam nobody measured, and
        // a defaulted clearance is a fit nobody recorded.
        //
        // The clearance has two sources (ADR-0027), so the parameters of each
        // may be left out, and those nine only. Left out means null and never a
        // number: the tool refuses a call that names neither source
        // (RunWebcamStand_TakesItsClearanceFromExactlyOneSource).
        string[] aClearanceSources =
        [
            "gripClearanceMm", "fitMachinesPath", "fitMachineId", "fitMaterial",
            "fitNozzleDiameterMm", "fitLayerHeightMm", "fitOrientation", "fitGrade", "fitAsOf",
        ];
        System.Reflection.ParameterInfo[] aParams =
            typeof(OdcTools).GetMethod(nameof(OdcTools.RunWebcamStand))!.GetParameters();

        Assert.Equal(aClearanceSources, aParams.Where(o => o.HasDefaultValue).Select(o => o.Name));
        Assert.All(aParams.Where(o => o.HasDefaultValue), o => Assert.Null(o.DefaultValue));
    }

    /// <summary>
    /// Calls <c>run_webcam_stand</c> with the stated test values and the
    /// clearance from whichever source the arguments name. Nothing here is
    /// filled in: an argument left null reaches the tool as null.
    /// </summary>
    private static string StrRunWebcamStandWithClearance(
        double? gripClearanceMm = null, string? fitMachinesPath = null, string? fitMachineId = null,
        string? fitMaterial = null, double? fitNozzleDiameterMm = null, double? fitLayerHeightMm = null,
        string? fitOrientation = null, string? fitGrade = null, string? fitAsOf = null)
    {
        OpenDesignCore.Models.WebcamStandParams o = WebcamStandTests.OTestValues();
        return OdcTools.RunWebcamStand(
            clipWidthMm: o.ClipWidthMm,
            clipMinGripMm: o.ClipMinGripMm,
            clipMaxGripMm: o.ClipMaxGripMm,
            clipFrontLipDepthMm: o.ClipFrontLipDepthMm,
            measuredFrom: "test values, not a webcam",
            railThicknessMm: o.RailThicknessMm,
            railHeightMm: o.RailHeightMm,
            cheekWidthMm: o.CheekWidthMm,
            cheekHeightMm: o.CheekHeightMm,
            baseThicknessMm: o.BaseThicknessMm,
            baseWidthMm: o.BaseWidthMm,
            baseFrontMm: o.BaseFrontMm,
            baseBackMm: o.BaseBackMm,
            voxelMm: 0.2,
            gripClearanceMm: gripClearanceMm,
            fitMachinesPath: fitMachinesPath,
            fitMachineId: fitMachineId,
            fitMaterial: fitMaterial,
            fitNozzleDiameterMm: fitNozzleDiameterMm,
            fitLayerHeightMm: fitLayerHeightMm,
            fitOrientation: fitOrientation,
            fitGrade: fitGrade,
            fitAsOf: fitAsOf);
    }

    /// <summary>
    /// The same call with the clearance read from the fixture record
    /// (<see cref="TestFitMachines"/>) under the working root, each part of
    /// the entry's name overridable.
    /// </summary>
    private string StrRunWebcamStandFromRecord(
        string strMachineId = TestFitMachines.StrBench, string strOrientation = "xz",
        string strGrade = "snug", string strAsOf = "2026-12-15", string strPath = "registry/machines.json")
    {
        Environment.SetEnvironmentVariable("ODC_ROOT", _strTempDir);
        TestMachines.StrWrite(Path.Combine(_strTempDir, "registry"), TestFitMachines.StrStandardFile());
        return StrRunWebcamStandWithClearance(
            fitMachinesPath: strPath, fitMachineId: strMachineId, fitMaterial: "pla",
            fitNozzleDiameterMm: 0.4, fitLayerHeightMm: 0.2, fitOrientation: strOrientation,
            fitGrade: strGrade, fitAsOf: strAsOf);
    }

    private static int NRecordedRuns()
    {
        using JsonDocument oRuns = JsonDocument.Parse(OdcTools.ListRuns());
        return oRuns.RootElement.GetArrayLength();
    }

    [Fact]
    public void RunWebcamStand_ReadsItsClearanceFromTheMachineRecord()
    {
        // The link against its absence, through the tool. The fixture's snug
        // clearance in xz is 0.3 mm. A typed 0.3 must give the same part; a
        // typed 0.5 must give another. If the tool read the record and built
        // with anything else, one of the two comparisons fails.
        using JsonDocument oLinked = JsonDocument.Parse(StrRunWebcamStandFromRecord());
        using JsonDocument oSameTyped = JsonDocument.Parse(StrRunWebcamStandWithClearance(gripClearanceMm: 0.3));
        using JsonDocument oOtherTyped = JsonDocument.Parse(StrRunWebcamStandWithClearance(gripClearanceMm: 0.5));

        string? strLinked = oLinked.RootElement.GetProperty("artifact_sha256").GetString();
        Assert.Equal(oSameTyped.RootElement.GetProperty("artifact_sha256").GetString(), strLinked);
        Assert.NotEqual(oOtherTyped.RootElement.GetProperty("artifact_sha256").GetString(), strLinked);

        // The answer carries the measurement, so the caller can say what the
        // part was built from. A typed run's answer has no such block.
        JsonElement oFit = oLinked.RootElement.GetProperty("grip_clearance_fit");
        Assert.Equal("0.3", oFit.GetProperty("value_mm").GetString());
        Assert.Equal(TestFitMachines.StrHow, oFit.GetProperty("how_measured").GetString());
        Assert.Equal(TestFitMachines.StrValidUntil, oFit.GetProperty("valid_until").GetString());
        Assert.False(oSameTyped.RootElement.TryGetProperty("grip_clearance_fit", out _));

        // And the stored record of the run does too, read back as the
        // assistant would read it.
        using JsonDocument oProvenance = JsonDocument.Parse(
            OdcTools.GetProvenance(oLinked.RootElement.GetProperty("run_id").GetInt64()));
        JsonElement oInputs = oProvenance.RootElement.GetProperty("inputs");
        Assert.Equal("0.30", oInputs.GetProperty("grip_clearance_mm").GetString());
        Assert.Equal(TestFitMachines.StrBench, oInputs.GetProperty("grip_clearance_fit").GetProperty("machine_id").GetString());
        Assert.Equal("xz", oInputs.GetProperty("grip_clearance_fit").GetProperty("orientation").GetString());
        Assert.Equal("2026-12-15", oInputs.GetProperty("grip_clearance_fit").GetProperty("as_of").GetString());

        using JsonDocument oTypedProvenance = JsonDocument.Parse(
            OdcTools.GetProvenance(oSameTyped.RootElement.GetProperty("run_id").GetInt64()));
        Assert.False(oTypedProvenance.RootElement.GetProperty("inputs").TryGetProperty("grip_clearance_fit", out _));
    }

    [Fact]
    public void RunWebcamStand_TheGradeAndTheOrientationChooseTheNotch()
    {
        // xz snug is 0.3, xz loose is 0.6, xy snug is 0.2: three entries of one
        // record, three different parts.
        using JsonDocument oXzSnug = JsonDocument.Parse(StrRunWebcamStandFromRecord());
        using JsonDocument oXzLoose = JsonDocument.Parse(StrRunWebcamStandFromRecord(strGrade: "loose"));
        using JsonDocument oXySnug = JsonDocument.Parse(StrRunWebcamStandFromRecord(strOrientation: "xy"));

        string[] aHashes =
        [
            oXzSnug.RootElement.GetProperty("artifact_sha256").GetString()!,
            oXzLoose.RootElement.GetProperty("artifact_sha256").GetString()!,
            oXySnug.RootElement.GetProperty("artifact_sha256").GetString()!,
        ];
        Assert.Equal(3, aHashes.Distinct().Count());
        Assert.Equal("0.6", oXzLoose.RootElement.GetProperty("grip_clearance_fit").GetProperty("value_mm").GetString());
        Assert.Equal("0.2", oXySnug.RootElement.GetProperty("grip_clearance_fit").GetProperty("value_mm").GetString());
    }

    [Fact]
    public void RunWebcamStand_AMissingFitEntryIsRefused()
    {
        // No entry is not a reason to fall back to a number: nothing is built
        // and nothing is recorded.
        McpGuardException eNull = Assert.Throws<McpGuardException>(
            () => StrRunWebcamStandFromRecord(strMachineId: TestFitMachines.StrUnmeasured));
        Assert.Contains("has no fit measured", eNull.Message);

        McpGuardException eVersion0 = Assert.Throws<McpGuardException>(
            () => StrRunWebcamStandFromRecord(strMachineId: TestFitMachines.StrVersion0));
        Assert.Contains("version 0 record", eVersion0.Message);

        McpGuardException eGrade = Assert.Throws<McpGuardException>(
            () => StrRunWebcamStandFromRecord(strGrade: "press"));
        Assert.Contains("has no 'press' clearance measured", eGrade.Message);

        McpGuardException eMachine = Assert.Throws<McpGuardException>(
            () => StrRunWebcamStandFromRecord(strMachineId: "no-such-printer"));
        Assert.Contains("No machine 'no-such-printer'", eMachine.Message);

        McpGuardException eFile = Assert.Throws<McpGuardException>(
            () => StrRunWebcamStandFromRecord(strPath: "registry/elsewhere.json"));
        Assert.Contains("No machine registry", eFile.Message);

        Assert.Equal(0, NRecordedRuns());
    }

    [Fact]
    public void RunWebcamStand_TheWrongOrientationIsRefused()
    {
        // The record holds xz and xy. A stand printed in yz gets neither: a
        // fit measured in one plane is not used for another.
        McpGuardException e = Assert.Throws<McpGuardException>(
            () => StrRunWebcamStandFromRecord(strOrientation: "yz"));

        Assert.Contains("holds no fit entry", e.Message);
        Assert.Contains("printed in yz", e.Message);
        Assert.Contains("not used for another", e.Message);
        Assert.Equal(0, NRecordedRuns());
    }

    [Fact]
    public void RunWebcamStand_AnExpiredMeasurementIsRefused()
    {
        // valid_until is the last valid day; the day is the caller's argument.
        using JsonDocument oLastDay = JsonDocument.Parse(
            StrRunWebcamStandFromRecord(strAsOf: TestFitMachines.StrValidUntil));
        Assert.True(oLastDay.RootElement.TryGetProperty("grip_clearance_fit", out _));

        McpGuardException e = Assert.Throws<McpGuardException>(
            () => StrRunWebcamStandFromRecord(strAsOf: "2027-06-02"));
        Assert.Contains("expired", e.Message);
        Assert.Equal(1, NRecordedRuns());

        McpGuardException eDay = Assert.Throws<McpGuardException>(
            () => StrRunWebcamStandFromRecord(strAsOf: "15/12/2026"));
        Assert.Contains("yyyy-MM-dd", eDay.Message);
    }

    [Fact]
    public void RunWebcamStand_TakesItsClearanceFromExactlyOneSource()
    {
        Environment.SetEnvironmentVariable("ODC_ROOT", _strTempDir);
        TestMachines.StrWrite(Path.Combine(_strTempDir, "registry"), TestFitMachines.StrStandardFile());

        // Both: which one built the part would be a guess.
        McpGuardException eBoth = Assert.Throws<McpGuardException>(() => StrRunWebcamStandWithClearance(
            gripClearanceMm: 0.3, fitMachinesPath: "registry/machines.json",
            fitMachineId: TestFitMachines.StrBench, fitMaterial: "pla", fitNozzleDiameterMm: 0.4,
            fitLayerHeightMm: 0.2, fitOrientation: "xz", fitGrade: "snug", fitAsOf: "2026-12-15"));
        Assert.Contains("given twice", eBoth.Message);

        // One stray fit parameter beside a typed number is still both.
        McpGuardException eStray = Assert.Throws<McpGuardException>(
            () => StrRunWebcamStandWithClearance(gripClearanceMm: 0.3, fitGrade: "snug"));
        Assert.Contains("given twice", eStray.Message);
        Assert.Contains("fitGrade", eStray.Message);

        // Neither: there is no default clearance.
        McpGuardException eNeither = Assert.Throws<McpGuardException>(() => StrRunWebcamStandWithClearance());
        Assert.Contains("has no source", eNeither.Message);

        // Part of a name: the missing parts are named, none is filled in.
        McpGuardException ePart = Assert.Throws<McpGuardException>(() => StrRunWebcamStandWithClearance(
            fitMachinesPath: "registry/machines.json", fitMachineId: TestFitMachines.StrBench,
            fitMaterial: "pla", fitNozzleDiameterMm: 0.4, fitLayerHeightMm: 0.2, fitGrade: "snug"));
        Assert.Contains("named in part", ePart.Message);
        Assert.Contains("fitOrientation, fitAsOf", ePart.Message);

        Assert.Equal(0, NRecordedRuns());
    }

    [Fact]
    public void RunWebcamStand_ReadsNoMachineRecordOutsideTheWorkingRoot()
    {
        string strOutside = TestMachines.StrWrite(
            Directory.CreateTempSubdirectory("odc-mcp-outside").FullName, TestFitMachines.StrStandardFile());
        try
        {
            McpGuardException eAbsolute = Assert.Throws<McpGuardException>(
                () => StrRunWebcamStandFromRecord(strPath: strOutside));
            Assert.Contains("Absolute paths", eAbsolute.Message);

            McpGuardException eEscape = Assert.Throws<McpGuardException>(
                () => StrRunWebcamStandFromRecord(
                    strPath: Path.Combine("..", Path.GetFileName(Path.GetDirectoryName(strOutside)!), "machines.json")));
            Assert.Contains("escapes the working root", eEscape.Message);
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(strOutside)!, recursive: true);
        }
    }

    [Fact]
    public void RunWebcamStand_RefusalsCarryTheModelsReason()
    {
        Environment.SetEnvironmentVariable("ODC_ROOT", _strTempDir);
        OpenDesignCore.Models.WebcamStandParams o = WebcamStandTests.OTestValues();

        // Only McpGuardException's message reaches an MCP caller; anything else
        // arrives as "An error occurred". The model's reasons are what a caller
        // needs in order to correct the call.
        McpGuardException eFloor = Assert.Throws<McpGuardException>(() => StrRunWebcamStand(
            voxelMm: OpenDesignCore.Models.WebcamStandModel.FResolutionFloorMm(o) * 1.5));
        Assert.Contains("resolution floor", eFloor.Message);

        McpGuardException eRail = Assert.Throws<McpGuardException>(
            () => StrRunWebcamStand(railThicknessMm: o.ClipMaxGripMm + 1));
        Assert.Contains("grip range", eRail.Message);

        McpGuardException eSource = Assert.Throws<McpGuardException>(
            () => StrRunWebcamStand(measuredFrom: ""));
        Assert.Contains("measured", eSource.Message);
    }

    // ── the printer fit gauge ────────────────────────────────────────────────

    /// <summary>
    /// Calls <c>run_printer_fit_gauge</c> with the stated test values of
    /// <see cref="PrinterFitGaugeTests.OTestValues"/>, some overridable.
    /// </summary>
    private static string StrRunPrinterFitGauge(
        string strOrientation = "xy", double? voxelMm = null, bool bDropFoot = false,
        string measuredFrom = PrinterFitGaugeTests.StrTestSource)
    {
        OpenDesignCore.Models.PrinterFitGaugeParams o = PrinterFitGaugeTests.OTestValues(strOrientation);
        return OdcTools.RunPrinterFitGauge(
            orientation: o.Orientation,
            probePinDiameterMm: o.ProbePinDiameterMm,
            probePlateThicknessMm: o.ProbePlateThicknessMm,
            probeHoleDiameterMm: o.ProbeHoleDiameterMm,
            pegHeightMm: o.PegHeightMm,
            measuredFrom: measuredFrom,
            clearanceStartMm: o.ClearanceStartMm,
            clearanceStepMm: o.ClearanceStepMm,
            rungCount: o.RungCount,
            plateThicknessMm: o.PlateThicknessMm,
            wallMm: o.WallMm,
            notchDepthMm: o.NotchDepthMm,
            tallyDotMm: o.TallyDotMm,
            referenceWidthMm: o.ReferenceWidthMm,
            footDepthMm: bDropFoot ? null : o.FootDepthMm,
            footHeightMm: bDropFoot ? null : o.FootHeightMm,
            voxelMm: voxelMm ?? OpenDesignCore.Models.PrinterFitGaugeModel.FResolutionFloorMm(o));
    }

    [Fact]
    public void RunPrinterFitGauge_RunsTheModelAndRecordsIt()
    {
        Environment.SetEnvironmentVariable("ODC_ROOT", _strTempDir);

        using JsonDocument oRun = JsonDocument.Parse(StrRunPrinterFitGauge());
        Assert.True(File.Exists(oRun.RootElement.GetProperty("artifact_path").GetString()));

        // Read back through the server's own tools, as the assistant would.
        long nRunId = oRun.RootElement.GetProperty("run_id").GetInt64();
        using JsonDocument oRuns = JsonDocument.Parse(OdcTools.ListRuns());
        JsonElement oRow = Assert.Single(
            oRuns.RootElement.EnumerateArray(), o => o.GetProperty("id").GetInt64() == nRunId);
        Assert.Equal(
            OpenDesignCore.Models.PrinterFitGaugeModel.StrModelId, oRow.GetProperty("model").GetString());

        // The column table is what turns a reading into a clearance, so it has
        // to come back to the caller that will be told the reading.
        string strProvenance = OdcTools.GetProvenance(nRunId);
        Assert.Contains(StrBuildCommitField, strProvenance);
        Assert.Contains("clearance_mm", strProvenance);
        Assert.Contains("tally_dots", strProvenance);
        Assert.Contains(PrinterFitGaugeTests.StrTestSource, strProvenance);
    }

    [Fact]
    public void RunPrinterFitGauge_TakesNoDefaultForAnyFigure()
    {
        // The pegs and the foot are optional, and are left out with an explicit
        // null. A default would let a caller leave them out without saying so.
        Assert.All(
            typeof(OdcTools).GetMethod(nameof(OdcTools.RunPrinterFitGauge))!.GetParameters(),
            o => Assert.False(o.HasDefaultValue, $"{o.Name} has a default"));
    }

    [Fact]
    public void RunPrinterFitGauge_RefusalsCarryTheModelsReason()
    {
        Environment.SetEnvironmentVariable("ODC_ROOT", _strTempDir);
        OpenDesignCore.Models.PrinterFitGaugeParams o = PrinterFitGaugeTests.OTestValues();

        McpGuardException eFloor = Assert.Throws<McpGuardException>(() => StrRunPrinterFitGauge(
            voxelMm: OpenDesignCore.Models.PrinterFitGaugeModel.FResolutionFloorMm(o) * 1.5));
        Assert.Contains("resolution floor", eFloor.Message);

        // An upright gauge with no foot has no outer dimensions to hand the
        // volume guard. The refusal must still be the model's sentence, not a
        // null-reference from working one out.
        McpGuardException eFoot = Assert.Throws<McpGuardException>(
            () => StrRunPrinterFitGauge(strOrientation: "xz", bDropFoot: true));
        Assert.Contains("foot", eFoot.Message);

        McpGuardException eOrientation = Assert.Throws<McpGuardException>(
            () => StrRunPrinterFitGauge(strOrientation: "sideways"));
        Assert.Contains("xy, xz, yz", eOrientation.Message);

        McpGuardException eSource = Assert.Throws<McpGuardException>(
            () => StrRunPrinterFitGauge(measuredFrom: ""));
        Assert.Contains("measured", eSource.Message);
    }

    // ── the scan bench's four parts ──────────────────────────────────────────

    /// <summary>
    /// Calls <c>run_scan_bench_camera_plate</c> with the stated test values of
    /// <see cref="ScanBenchTests.OCameraPlateTestValues"/>, each overridable.
    /// </summary>
    private static string StrRunScanBenchCameraPlate(
        double? voxelMm = null, double? reachMm = null, string ribAxis = "along_extrusion",
        string measuredFrom = ScanBenchTests.StrTestSource)
    {
        OpenDesignCore.Models.ScanBenchCameraPlateParams o = ScanBenchTests.OCameraPlateTestValues();
        return OdcTools.RunScanBenchCameraPlate(
            profileWidthMm: o.ProfileWidthMm,
            plateLengthMm: o.PlateLengthMm,
            plateThicknessMm: o.PlateThicknessMm,
            frameScrewDiameterMm: o.FrameScrewDiameterMm,
            frameScrewSpacingMm: o.FrameScrewSpacingMm,
            tripodScrewDiameterMm: o.TripodScrewDiameterMm,
            tripodHeadDiameterMm: o.TripodHeadDiameterMm,
            holeClearanceMm: o.HoleClearanceMm,
            reachMm: reachMm ?? o.ReachMm,
            armEndMarginMm: o.ArmEndMarginMm,
            ribAxis: ribAxis,
            ribFaceOffsetMm: o.RibFaceOffsetMm,
            ribWidthMm: o.RibWidthMm,
            ribHeightMm: o.RibHeightMm,
            measuredFrom: measuredFrom,
            voxelMm: voxelMm ?? OpenDesignCore.Models.ScanBenchCameraPlateModel.FResolutionFloorMm(o));
    }

    private static string StrRunScanBenchPiPlate(
        double? voxelMm = null, double? cableSlotCentreXMm = null,
        string measuredFrom = ScanBenchTests.StrTestSource)
    {
        OpenDesignCore.Models.ScanBenchPiPlateParams o = ScanBenchTests.OPiPlateTestValues();
        return OdcTools.RunScanBenchPiPlate(
            profileWidthMm: o.ProfileWidthMm,
            frameScrewDiameterMm: o.FrameScrewDiameterMm,
            frameScrewSpacingMm: o.FrameScrewSpacingMm,
            bodyWidthMm: o.BodyWidthMm,
            bodyLengthMm: o.BodyLengthMm,
            bodyDepthMm: o.BodyDepthMm,
            flangeWidthMm: o.FlangeWidthMm,
            flangeThicknessMm: o.FlangeThicknessMm,
            boardHolePitchXMm: o.BoardHolePitchXMm,
            boardHolePitchYMm: o.BoardHolePitchYMm,
            boardOffsetXMm: o.BoardOffsetXMm,
            boardOffsetYMm: o.BoardOffsetYMm,
            standoffScrewDiameterMm: o.StandoffScrewDiameterMm,
            holeClearanceMm: o.HoleClearanceMm,
            cableSlotCentreXMm: cableSlotCentreXMm ?? o.CableSlotCentreXMm,
            cableSlotCentreYMm: o.CableSlotCentreYMm,
            cableSlotWidthMm: o.CableSlotWidthMm,
            cableSlotLengthMm: o.CableSlotLengthMm,
            measuredFrom: measuredFrom,
            voxelMm: voxelMm ?? OpenDesignCore.Models.ScanBenchPiPlateModel.FResolutionFloorMm(o));
    }

    private static string StrRunScanBenchFoot(double? voxelMm = null, double? slotTravelMm = null)
    {
        OpenDesignCore.Models.ScanBenchFootParams o = ScanBenchTests.OFootTestValues();
        return OdcTools.RunScanBenchFoot(
            profileWidthMm: o.ProfileWidthMm,
            wallThicknessMm: o.WallThicknessMm,
            wallHeightMm: o.WallHeightMm,
            soleThicknessMm: o.SoleThicknessMm,
            frameScrewDiameterMm: o.FrameScrewDiameterMm,
            holeClearanceMm: o.HoleClearanceMm,
            slotLowMm: o.SlotLowMm,
            slotTravelMm: slotTravelMm ?? o.SlotTravelMm,
            voxelMm: voxelMm ?? OpenDesignCore.Models.ScanBenchFootModel.FResolutionFloorMm(o));
    }

    private static string StrRunScanBenchWasher(double? voxelMm = null, double? outerDiameterMm = null)
    {
        OpenDesignCore.Models.ScanBenchWasherParams o = ScanBenchTests.OWasherTestValues();
        return OdcTools.RunScanBenchWasher(
            outerDiameterMm: outerDiameterMm ?? o.OuterDiameterMm,
            thicknessMm: o.ThicknessMm,
            screwDiameterMm: o.ScrewDiameterMm,
            holeClearanceMm: o.HoleClearanceMm,
            voxelMm: voxelMm ?? OpenDesignCore.Models.ScanBenchWasherModel.FResolutionFloorMm(o));
    }

    [Fact]
    public void RunScanBench_EachToolRunsItsModelAndRecordsIt()
    {
        Environment.SetEnvironmentVariable("ODC_ROOT", _strTempDir);

        (string strModelId, string strJson, string strRecorded)[] aRuns =
        [
            (OpenDesignCore.Models.ScanBenchCameraPlateModel.StrModelId, StrRunScanBenchCameraPlate(), "rib_axis"),
            (OpenDesignCore.Models.ScanBenchPiPlateModel.StrModelId, StrRunScanBenchPiPlate(), "board_hole_pitch_x_mm"),
            (OpenDesignCore.Models.ScanBenchFootModel.StrModelId, StrRunScanBenchFoot(), "slot_travel_mm"),
            (OpenDesignCore.Models.ScanBenchWasherModel.StrModelId, StrRunScanBenchWasher(), "outer_diameter_mm"),
        ];

        // Read back through the server's own tools, as the assistant would.
        using JsonDocument oRuns = JsonDocument.Parse(OdcTools.ListRuns());
        foreach ((string strModelId, string strJson, string strRecorded) in aRuns)
        {
            using JsonDocument oRun = JsonDocument.Parse(strJson);
            Assert.True(File.Exists(oRun.RootElement.GetProperty("artifact_path").GetString()));

            long nRunId = oRun.RootElement.GetProperty("run_id").GetInt64();
            JsonElement oRow = Assert.Single(
                oRuns.RootElement.EnumerateArray(), o => o.GetProperty("id").GetInt64() == nRunId);
            Assert.Equal(strModelId, oRow.GetProperty("model").GetString());

            string strProvenance = OdcTools.GetProvenance(nRunId);
            Assert.Contains(StrBuildCommitField, strProvenance);
            Assert.Contains(strRecorded, strProvenance);
            Assert.Contains("hole_clearance_mm", strProvenance);
        }

        // The two plates carry what their figures were measured on.
        using JsonDocument oCamera = JsonDocument.Parse(aRuns[0].strJson);
        Assert.Contains(
            ScanBenchTests.StrTestSource,
            OdcTools.GetProvenance(oCamera.RootElement.GetProperty("run_id").GetInt64()));
    }

    [Theory]
    [InlineData(nameof(OdcTools.RunScanBenchCameraPlate))]
    [InlineData(nameof(OdcTools.RunScanBenchPiPlate))]
    [InlineData(nameof(OdcTools.RunScanBenchFoot))]
    [InlineData(nameof(OdcTools.RunScanBenchWasher))]
    [InlineData(nameof(OdcTools.RunModulePlate))]
    public void RunScanBench_NoToolTakesADefaultForAnyFigure(string strMethod)
    {
        // A defaulted hole pattern is a board nobody measured, and a defaulted
        // clearance is a fit nobody recorded.
        System.Reflection.ParameterInfo[] aParams = typeof(OdcTools).GetMethod(strMethod)!.GetParameters();
        Assert.NotEmpty(aParams);
        Assert.All(aParams, o => Assert.False(o.HasDefaultValue, $"{strMethod}: {o.Name} has a default"));
        Assert.Contains(aParams, o => o.Name == "voxelMm");
        Assert.Contains(aParams, o => o.Name == "holeClearanceMm");
    }

    [Fact]
    public void RunModulePlate_DrillsTheServersOwnRecordAndRefusesWhatItCannot()
    {
        Environment.SetEnvironmentVariable("ODC_ROOT", _strTempDir);
        string strParts = Path.Combine(_strTempDir, "parts");
        TestRegistry.StrWriteEntry(
            strParts, "electronic", "test-board.json", ModulePlateTests.OTestRecord().ToJsonString());
        Environment.SetEnvironmentVariable(OpenDesignCore.Data.PartsRegistry.StrEnvVar, strParts);

        using JsonDocument oRun = JsonDocument.Parse(OdcTools.RunModulePlate(
            ModulePlateTests.StrTestId, plateThicknessMm: 3, marginMm: 2, postHeightMm: 5,
            postDiameterMm: 8, screwDiameterMm: 3, holeClearanceMm: 0.5, voxelMm: 0.5));
        Assert.True(File.Exists(oRun.RootElement.GetProperty("artifact_path").GetString()));
        string strProvenance = OdcTools.GetProvenance(oRun.RootElement.GetProperty("run_id").GetInt64());
        Assert.Contains(StrBuildCommitField, strProvenance);
        Assert.Contains("registry_file_sha256", strProvenance);
        Assert.Contains("test-board.brd", strProvenance);

        // The caller names a part, never a path: the registry is the server's.
        Assert.Contains("is not a registry part id", Assert.Throws<McpGuardException>(
            () => OdcTools.RunModulePlate("electronic/../../outside", 3, 2, 5, 8, 3, 0.5, 0.5)).Message);
        Assert.Contains("no registry file", Assert.Throws<McpGuardException>(
            () => OdcTools.RunModulePlate("electronic/absent-board", 3, 2, 5, 8, 3, 0.5, 0.5)).Message);
        // The model's own reasons reach the caller, as they do for the scan bench.
        Assert.Contains("resolution floor", Assert.Throws<McpGuardException>(
            () => OdcTools.RunModulePlate(ModulePlateTests.StrTestId, 3, 2, 5, 8, 3, 0.5, 0.6)).Message);
        Assert.Contains("wider than the 3.2 mm drill", Assert.Throws<McpGuardException>(
            () => OdcTools.RunModulePlate(ModulePlateTests.StrTestId, 3, 2, 5, 8, 3.3, 0.5, 0.5)).Message);
    }

    [Fact]
    public void RunScanBench_RefusalsCarryTheModelsReason()
    {
        Environment.SetEnvironmentVariable("ODC_ROOT", _strTempDir);

        // Only McpGuardException's message reaches an MCP caller; anything else
        // arrives as "An error occurred". The model's reasons are what a caller
        // needs in order to correct the call.
        Assert.Contains("resolution floor", Assert.Throws<McpGuardException>(
            () => StrRunScanBenchCameraPlate(voxelMm: 0.75)).Message);
        Assert.Contains("resolution floor", Assert.Throws<McpGuardException>(
            () => StrRunScanBenchPiPlate(voxelMm: 0.75)).Message);
        Assert.Contains("resolution floor", Assert.Throws<McpGuardException>(
            () => StrRunScanBenchFoot(voxelMm: 0.75)).Message);
        Assert.Contains("resolution floor", Assert.Throws<McpGuardException>(
            () => StrRunScanBenchWasher(voxelMm: 0.75)).Message);

        Assert.Contains("land on the extrusion", Assert.Throws<McpGuardException>(
            () => StrRunScanBenchCameraPlate(reachMm: 5)).Message);
        Assert.Contains("lies under the post", Assert.Throws<McpGuardException>(
            () => StrRunScanBenchPiPlate(cableSlotCentreXMm: 5)).Message);
        Assert.Contains("fourth foot", Assert.Throws<McpGuardException>(
            () => StrRunScanBenchFoot(slotTravelMm: 0)).Message);
        Assert.Contains("not smaller than", Assert.Throws<McpGuardException>(
            () => StrRunScanBenchWasher(outerDiameterMm: 6)).Message);

        Assert.Contains("measured", Assert.Throws<McpGuardException>(
            () => StrRunScanBenchCameraPlate(measuredFrom: "")).Message);
        Assert.Contains("measured", Assert.Throws<McpGuardException>(
            () => StrRunScanBenchPiPlate(measuredFrom: " ")).Message);

        // The rib's direction is a word, and a wrong word is refused with the
        // two right ones, not run as whichever comes first.
        Assert.Contains("across_extrusion", Assert.Throws<McpGuardException>(
            () => StrRunScanBenchCameraPlate(ribAxis: "sideways")).Message);
    }

    [Fact]
    public void PathsEscapingTheRoot_AreRefused()
    {
        Assert.Throws<McpGuardException>(
            () => McpGuard.StrResolveInsideRoot(_strTempDir, Path.Combine("..", "..", "secrets.stl")));
        Assert.Throws<McpGuardException>(
            () => McpGuard.StrResolveInsideRoot(_strTempDir, Path.Combine(Path.GetTempPath(), "abs.stl")));
    }

    [Fact]
    public void APathIntoASiblingWhoseNameBeginsWithTheRootsName_IsRefused()
    {
        // `<tmp>/proj` and `<tmp>/proj-evil`: the second's full path starts with
        // the first's as a string, and is outside it as a folder.
        string strRoot = Path.Combine(_strTempDir, "proj");
        Directory.CreateDirectory(strRoot);
        Directory.CreateDirectory(Path.Combine(_strTempDir, "proj-evil"));

        Assert.Throws<McpGuardException>(
            () => McpGuard.StrResolveInsideRoot(strRoot, Path.Combine("..", "proj-evil", "x.stl")));

        // Still inside: the root itself, a child, and a root given with a trailing separator.
        Assert.Equal(Path.GetFullPath(strRoot), McpGuard.StrResolveInsideRoot(strRoot, "."));
        Assert.Equal(Path.Combine(Path.GetFullPath(strRoot), "sub", "x.stl"),
            McpGuard.StrResolveInsideRoot(strRoot, Path.Combine("sub", "x.stl")));
        Assert.Equal(Path.Combine(Path.GetFullPath(strRoot), "x.stl"),
            McpGuard.StrResolveInsideRoot(strRoot + Path.DirectorySeparatorChar, "x.stl"));
    }

    [Fact]
    public void VolumeBudget_RefusesImplausiblyLargeRequests()
    {
        // 200 mm cube at 0.05 mm voxels is ~6.4e10 voxels.
        McpGuardException oEx = Assert.Throws<McpGuardException>(
            () => McpGuard.CheckVolume(200, 200, 200, 0.05f));
        Assert.Contains("over the MCP budget", oEx.Message);
    }

    [Fact]
    public void VolumeBudget_ReasonReadsTheSameInEveryCulture()
    {
        // run_cradle passes this reason on whole, so a comma-decimal culture
        // must not turn "6.40E+010" into "6,40E+010". The executables run in
        // invariant globalization, and so does a CI step, where a named culture
        // such as de-DE cannot be made; a copy of the invariant culture with a
        // comma separator stands in for one and needs no ICU.
        CultureInfo oBefore = CultureInfo.CurrentCulture;
        CultureInfo oComma = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        oComma.NumberFormat.NumberDecimalSeparator = ",";
        try
        {
            CultureInfo.CurrentCulture = oComma;
            McpGuardException oEx = Assert.Throws<McpGuardException>(
                () => McpGuard.CheckVolume(200, 200, 200, 0.05f));
            Assert.Contains("~6.40E+010 voxels", oEx.Message);
            Assert.Contains("budget of 2.00E+009.", oEx.Message);
        }
        finally
        {
            CultureInfo.CurrentCulture = oBefore;
        }
    }

    [Fact]
    public void ServerRegistration_DiscoversEveryTool()
    {
        // Proves WithTools<OdcTools>() actually exposes the surface: same
        // registration path Program.cs uses, inspected through DI.
        Microsoft.Extensions.DependencyInjection.ServiceCollection oServices = new();
        oServices.AddMcpServer().WithTools<OdcTools>();

        using ServiceProvider oProvider = oServices.BuildServiceProvider();
        List<string> aNames = [.. oProvider
            .GetServices<ModelContextProtocol.Server.McpServerTool>()
            .Select(o => o.ProtocolTool.Name)];

        Assert.Equal(14, aNames.Count);
        foreach (string strExpected in new[]
        {
            "list_models", "list_parts", "list_runs", "get_provenance",
            "run_enclosure", "run_cradle", "run_webcam_stand", "handoff_to_studio",
            "run_scan_bench_camera_plate", "run_scan_bench_pi_plate",
            "run_scan_bench_foot", "run_scan_bench_washer", "run_printer_fit_gauge",
            "run_module_plate",
        })
        {
            Assert.Contains(strExpected, aNames);
        }
    }

    [Fact]
    public void NoApprovalToolIsExposed()
    {
        // ADR-0009: this server can propose, never approve. If someone adds an
        // approval tool, this test is the alarm.
        IEnumerable<string> aToolNames = typeof(OdcTools)
            .GetMethods()
            .SelectMany(o => o.GetCustomAttributes(
                typeof(ModelContextProtocol.Server.McpServerToolAttribute), inherit: false))
            .Cast<ModelContextProtocol.Server.McpServerToolAttribute>()
            .Select(o => o.Name ?? "");

        Assert.DoesNotContain(aToolNames, s =>
            s.Contains("approve", StringComparison.OrdinalIgnoreCase)
            || s.Contains("confirm", StringComparison.OrdinalIgnoreCase));
    }
}
