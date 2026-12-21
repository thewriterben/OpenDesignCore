using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using OpenDesignCore.Data;
using OpenDesignCore.Models;
using OpenDesignCore.Runs;
using PicoGK;
using Xunit;

namespace OpenDesignCore.Tests;

/// <summary>
/// The module plate (ADR-0028): the strict reader of
/// <c>attributes.pcb_outline</c>, the model, and the run's sidecar.
///
/// <para>
/// In the process-environment collection because the last two tests read the
/// real registry through <see cref="TestRegistry.StrSiblingRegistryOrNull"/>,
/// which reads <c>ODC_OPENPARTSCORE</c>.
/// </para>
/// </summary>
[Collection(ProcessEnvironmentCollection.StrName)]
public sealed class ModulePlateTests : IDisposable
{
    private readonly string _strTempDir =
        Directory.CreateTempSubdirectory("odc-module-plate-tests").FullName;

    public void Dispose() => Directory.Delete(_strTempDir, recursive: true);

    private string StrRegistry => Path.Combine(_strTempDir, "registry");
    private string StrArtifacts => Path.Combine(_strTempDir, "artifacts");
    private string StrLedger => Path.Combine(_strTempDir, "ledger.db");

    internal const string StrTestId = "electronic/test-board";

    // ── stated test values ───────────────────────────────────────────────────
    //
    // A board 30 x 20 mm with three holes and its fourth corner, (27, 17),
    // empty, so a mirrored plate cannot pass for a right one. Round numbers
    // chosen for the test; they describe no board and were measured on nothing.
    // The plate's figures put its floor at 0.5 mm: bore 3 + 2 * 0.5 = 4, wall
    // (8 - 4) / 2 = 2.

    internal static JsonObject OTestRecord() => new()
    {
        ["id"] = StrTestId,
        ["attributes"] = new JsonObject
        {
            ["pcb_outline"] = new JsonObject
            {
                ["frame"] = PartsRegistry.StrPcbOutlineFrame,
                ["x_mm"] = 30,
                ["y_mm"] = 20,
                ["holes"] = new JsonArray
                {
                    new JsonObject { ["x_mm"] = 3, ["y_mm"] = 3, ["drill_mm"] = 3.2, ["plated"] = false },
                    new JsonObject { ["x_mm"] = 27, ["y_mm"] = 3, ["drill_mm"] = 3.2, ["plated"] = false },
                    new JsonObject { ["x_mm"] = 3, ["y_mm"] = 17, ["drill_mm"] = 3.5, ["plated"] = true },
                },
                ["source"] = new JsonObject
                {
                    ["citation"] = "test:no-repo@0:test-board.brd",
                    ["note"] = "test values, not a board",
                },
            },
        },
    };

    private string StrWriteRecord(JsonObject oRecord)
    {
        string strJson = oRecord.ToJsonString();
        TestRegistry.StrWriteEntry(StrRegistry, "electronic", "test-board.json", strJson);
        return strJson;
    }

    private PcbOutline OLoadTestBoard()
    {
        StrWriteRecord(OTestRecord());
        List<string> aErrors = [];
        PcbOutline? oBoard = PartsRegistry.OLoadPcbOutline(StrRegistry, StrTestId, aErrors);
        Assert.True(oBoard is not null, string.Join("\n", aErrors));
        return oBoard;
    }

    private static ModulePlateParams OTestValues(PcbOutline oBoard) => new()
    {
        Board = oBoard,
        PlateThicknessMm = 3f,
        MarginMm = 2f,
        PostHeightMm = 5f,
        PostDiameterMm = 8f,
        ScrewDiameterMm = 3f,
        HoleClearanceMm = 0.5f,
    };

    private ScanBenchRunResult ORun(ModulePlateParams p, float fVoxelMm, string? strArtifacts = null) =>
        ModulePlateRun.Execute(p, fVoxelMm, strArtifacts ?? StrArtifacts, StrLedger, "test-commit");

    // ── the reader ───────────────────────────────────────────────────────────

    [Fact]
    public void TheReaderKeepsTheRecordsFiguresAndSaysWhichBytesTheyCameFrom()
    {
        PcbOutline oBoard = OLoadTestBoard();
        byte[] abFile = File.ReadAllBytes(Path.Combine(StrRegistry, "data", "electronic", "test-board.json"));

        Assert.Equal(StrTestId, oBoard.PartId);
        Assert.Equal(30.0, oBoard.XMm);
        Assert.Equal(20.0, oBoard.YMm);
        Assert.Equal(
            new[] { new PcbHole(3, 3, 3.2, false), new PcbHole(27, 3, 3.2, false), new PcbHole(3, 17, 3.5, true) },
            oBoard.Holes);
        Assert.Equal("test:no-repo@0:test-board.brd", oBoard.Citation);
        Assert.Null(oBoard.Url);
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(abFile)), oBoard.FileSha256);
        // A folder that is not a checkout has no commit, and says so.
        Assert.Equal("unresolved", oBoard.RegistryCommit);
    }

    [Theory]
    [InlineData("electronic/../test-board")]
    [InlineData("../electronic/test-board")]
    [InlineData("electronic/.test-board")]
    [InlineData("electronic/Test-Board")]
    [InlineData("electronic/test-board\n")]
    [InlineData("vendors/test-board")]
    [InlineData("test-board")]
    public void AnIdThatIsNotARegistryIdIsRefusedBeforeAnyFileIsOpened(string strId)
    {
        StrWriteRecord(OTestRecord());
        List<string> aErrors = [];
        Assert.Null(PartsRegistry.OLoadPcbOutline(StrRegistry, strId, aErrors));
        Assert.Contains("is not a registry part id", Assert.Single(aErrors));
    }

    [Theory]
    [InlineData("no outline", "has no attributes.pcb_outline")]
    [InlineData("id differs", "id does not match")]
    [InlineData("frame differs", "is understood")]
    [InlineData("unknown key", "has unknown key 'height_mm'")]
    [InlineData("unknown hole key", "has unknown key 'pad_mm'")]
    [InlineData("side zero", "both sides must be above 0")]
    [InlineData("no holes", ".holes missing or empty")]
    [InlineData("plated not a bool", "plated missing or not true or false")]
    [InlineData("drill zero", ".drill_mm is 0; it must be above 0")]
    [InlineData("hole outside", "is not inside the 30 x 20 mm outline")]
    [InlineData("holes overlap", "overlap")]
    [InlineData("not an Eagle file", "does not name an Eagle .brd file")]
    [InlineData("no source", ".source missing")]
    public void ARecordAPlateCannotBeDrilledAgainstIsRefusedAndSaysWhy(string strCase, string strExpected)
    {
        JsonObject oRecord = OTestRecord();
        JsonObject oPcb = oRecord["attributes"]!["pcb_outline"]!.AsObject();
        JsonArray aHoles = oPcb["holes"]!.AsArray();
        switch (strCase)
        {
            case "no outline": oRecord["attributes"]!.AsObject().Remove("pcb_outline"); break;
            case "id differs": oRecord["id"] = "electronic/other-board"; break;
            case "frame differs": oPcb["frame"] = "Origin at the board's centre."; break;
            case "unknown key": oPcb["height_mm"] = 1.6; break;
            case "unknown hole key": aHoles[0]!["pad_mm"] = 5; break;
            case "side zero": oPcb["y_mm"] = 0; break;
            case "no holes": oPcb["holes"] = new JsonArray(); break;
            case "plated not a bool": aHoles[0]!["plated"] = "no"; break;
            case "drill zero": aHoles[0]!["drill_mm"] = 0; break;
            // 29 + 3.2 / 2 is past the 30 mm side.
            case "hole outside": aHoles[1]!["x_mm"] = 29; break;
            // 2 mm apart, with 1.6 mm radii.
            case "holes overlap": aHoles[1]!["x_mm"] = 5; break;
            case "not an Eagle file": oPcb["source"]!["citation"] = "repo:no/repo@0:board.kicad_pcb"; break;
            case "no source": oPcb.Remove("source"); break;
            default: throw new ArgumentException(strCase);
        }
        StrWriteRecord(oRecord);

        List<string> aErrors = [];
        Assert.Null(PartsRegistry.OLoadPcbOutline(StrRegistry, StrTestId, aErrors));
        Assert.Contains(aErrors, s => s.Contains(strExpected, StringComparison.Ordinal));
    }

    // ── the model ────────────────────────────────────────────────────────────

    [Fact]
    public void EachPostStandsUnderItsHoleAndTheEmptyCornerStaysEmpty()
    {
        ModulePlateParams p = OTestValues(OLoadTestBoard());
        const float fVoxelMm = 0.5f;
        Assert.Equal(fVoxelMm, ModulePlateModel.FResolutionFloorMm(p));
        using OdcLibrary oLib = new(fVoxelMm);
        Voxels vox = ModulePlateModel.VoxBuild(oLib, p, fVoxelMm);
        ModulePlateModel.Validate(oLib, vox, p, fVoxelMm);

        // At the floor each bore is least well made: a pin the screw's size
        // passes every one, from the plate's underside to the post's top, and
        // a pin one voxel fatter than the bore does not.
        float fTop = p.PlateThicknessMm + p.PostHeightMm;
        float fOver = ScanBenchSolids.FOverMm(fVoxelMm);
        bool BPinPasses(Vector2 c, float fR) =>
            ScanBenchSolids.VoxBore(oLib, new Vector3(c, 0), new Vector3(c, fTop), fR, fOver)
                .voxBoolIntersect(vox).bIsEmpty();
        Vector2[] aCentres = [new(5, 5), new(29, 5), new(5, 19)];
        Assert.Equal(aCentres, ModulePlateModel.APostCentres(p));
        foreach (Vector2 c in aCentres)
            Assert.True(BPinPasses(c, p.ScrewDiameterMm / 2f), $"the screw did not pass the bore at {c}");
        Assert.False(
            BPinPasses(aCentres[0], ModulePlateModel.FBoreDiameterMm(p) / 2f + fVoxelMm),
            "a pin fatter than the bore passed it");

        // Above the plate, a post is the only material. One stands at each
        // hole; none at the record's empty corner, (27, 17) on the board. A
        // mirror in either axis would move the empty corner and fail this.
        bool BMaterialAround(Vector2 c) => !ScanBenchSolids.VoxBox(
                oLib,
                new Vector3(c.X - 3.5f, c.Y - 3.5f, p.PlateThicknessMm + 1f),
                new Vector3(c.X + 3.5f, c.Y + 3.5f, fTop - 1f))
            .voxBoolIntersect(vox).bIsEmpty();
        foreach (Vector2 c in aCentres)
            Assert.True(BMaterialAround(c), $"no post at {c}");
        Assert.False(BMaterialAround(new Vector2(29, 19)), "a post stands at the empty corner");
    }

    [Fact]
    public void BelowTheFloorTheRunIsRefusedAndTheLedgerNeverHearsOfIt()
    {
        ModulePlateParams p = OTestValues(OLoadTestBoard());
        Assert.Contains(
            "resolution floor",
            Assert.Throws<ResolutionFloorException>(() => ORun(p, 0.6f)).Message);
        Assert.False(File.Exists(StrLedger), "a refused run must not reach the ledger");
    }

    [Theory]
    [InlineData("screw wider than a drill", "wider than the 3.2 mm drill")]
    [InlineData("post no wider than a drill", "the board would slide over it")]
    [InlineData("bore as wide as the post", "is not narrower than the post")]
    [InlineData("no clearance", "a press fit")]
    [InlineData("negative margin", "the margin (--margin-mm; marginMm over MCP) must be 0 or more")]
    [InlineData("NaN margin", "the margin (--margin-mm; marginMm over MCP) must be 0 or more")]
    [InlineData("no thickness", "must be > 0")]
    [InlineData("infinite post", "finite number of millimetres")]
    [InlineData("post past the edge", "reaches past the plate's edge")]
    public void FiguresThatMakeNoPlateAreRefusedBeforeAnythingIsBuilt(string strCase, string strExpected)
    {
        ModulePlateParams p = OTestValues(OLoadTestBoard());
        p = strCase switch
        {
            "screw wider than a drill" => p with { ScrewDiameterMm = 3.3f },
            // Bore 2.6 + 0.6 = 3.2, wall 0.1, and the post 3.4 is narrower than the 3.5 drill.
            "post no wider than a drill" => p with { ScrewDiameterMm = 2.6f, HoleClearanceMm = 0.3f, PostDiameterMm = 3.4f },
            "bore as wide as the post" => p with { PostDiameterMm = 4f },
            "no clearance" => p with { HoleClearanceMm = 0f },
            "negative margin" => p with { MarginMm = -1f },
            "NaN margin" => p with { MarginMm = float.NaN },
            "no thickness" => p with { PlateThicknessMm = 0f },
            "infinite post" => p with { PostHeightMm = float.PositiveInfinity },
            // Without a margin the post at (3, 3), 8 mm across, starts at -1.
            "post past the edge" => p with { MarginMm = 0f },
            _ => throw new ArgumentException(strCase),
        };
        Assert.Contains(strExpected, Assert.Throws<ArgumentException>(() => ORun(p, 0.5f)).Message);
        Assert.False(File.Exists(StrLedger), "a refused run must not reach the ledger");
    }

    // ── the run ──────────────────────────────────────────────────────────────

    [Fact]
    public void ARunRecordsTheBoardAsReadAndWhichBytesItCameFrom()
    {
        PcbOutline oBoard = OLoadTestBoard();
        ScanBenchRunResult oResult = ORun(OTestValues(oBoard), 0.5f);

        Assert.True(File.Exists(oResult.ArtifactPath));
        Assert.Equal(34.0, oResult.Geometry.BBoxXMm, tolerance: 1.0);
        Assert.Equal(24.0, oResult.Geometry.BBoxYMm, tolerance: 1.0);
        Assert.Equal(8.0, oResult.Geometry.BBoxZMm, tolerance: 1.0);

        using JsonDocument oDoc = JsonDocument.Parse(File.ReadAllBytes(
            OpenDesignCore.Provenance.ArtifactStore.StrPathFor(
                StrArtifacts, oResult.ProvenanceSha256, ".provenance.json")));
        JsonElement oRoot = oDoc.RootElement;
        Assert.Equal(ModulePlateModel.StrModelId, oRoot.GetProperty("model").GetString());
        Assert.Equal("0.5000", oRoot.GetProperty("voxel_size_mm").GetString());
        Assert.Equal("test-commit", oRoot.GetProperty("commit").GetString());

        JsonElement oInputs = oRoot.GetProperty("inputs");
        Assert.Equal(StrTestId, oInputs.GetProperty("part_id").GetString());
        Assert.Equal("0.500", oInputs.GetProperty("hole_clearance_mm").GetString());
        Assert.Equal("2.000", oInputs.GetProperty("margin_mm").GetString());
        JsonElement oPcb = oInputs.GetProperty("pcb_outline");
        Assert.Equal(PartsRegistry.StrPcbOutlineFrame, oPcb.GetProperty("frame").GetString());
        Assert.Equal("30", oPcb.GetProperty("x_mm").GetString());
        Assert.Equal(oBoard.FileSha256, oPcb.GetProperty("registry_file_sha256").GetString());
        Assert.Equal("unresolved", oPcb.GetProperty("registry_commit").GetString());
        Assert.Equal("test:no-repo@0:test-board.brd", oPcb.GetProperty("source").GetProperty("citation").GetString());
        JsonElement[] aHoles = [.. oPcb.GetProperty("holes").EnumerateArray()];
        Assert.Equal(3, aHoles.Length);
        // Recorded as read, not rounded to the three places a typed figure gets.
        Assert.Equal("3.2", aHoles[0].GetProperty("drill_mm").GetString());
        Assert.True(aHoles[2].GetProperty("plated").GetBoolean());

        JsonElement oDerived = oRoot.GetProperty("derived");
        Assert.Equal("4.000", oDerived.GetProperty("bore_diameter_mm").GetString());
        Assert.Equal(
            new[] { "5.000,5.000", "29.000,5.000", "5.000,19.000" },
            oDerived.GetProperty("post_centres_mm").EnumerateArray().Select(e => e.GetString()));
        Assert.Contains(
            oRoot.GetProperty("caveats").EnumerateArray(),
            e => e.GetString()!.Contains("Eagle", StringComparison.Ordinal));

        Assert.True(File.Exists(StrLedger));
    }

    [Fact]
    public void TheSameBoardAndFiguresGiveTheSameBytes()
    {
        ModulePlateParams p = OTestValues(OLoadTestBoard());
        ScanBenchRunResult oA = ORun(p, 0.5f, Path.Combine(_strTempDir, "a"));
        ScanBenchRunResult oB = ORun(p, 0.5f, Path.Combine(_strTempDir, "b"));
        Assert.Equal(oA.ArtifactSha256, oB.ArtifactSha256);
        Assert.Equal(oA.ProvenanceSha256, oB.ProvenanceSha256);
    }

    // ── the registry's own records ───────────────────────────────────────────

    [Theory]
    [InlineData("electronic/sparkfun-15440-bme280-qwiic", 3)]
    [InlineData("electronic/adafruit-2652-bme280-stemma-qt", 4)]
    [InlineData("electronic/adafruit-326-oled-128x64-stemma-qt", 4)]
    [InlineData("electronic/sparkfun-23453-oled-128x64-qwiic", 4)]
    public void EveryOutlineInTheRegistryIsOneThisReaderAccepts(string strId, int nHoles)
    {
        string? strDir = TestRegistry.StrSiblingRegistryOrNull();
        if (strDir is null)
            return;
        List<string> aErrors = [];
        PcbOutline? oBoard = PartsRegistry.OLoadPcbOutline(strDir, strId, aErrors);
        Assert.True(oBoard is not null, string.Join("\n", aErrors));
        Assert.Equal(nHoles, oBoard.Holes.Count);
    }

    [Fact]
    public void TheSparkFunBme280PlateLeavesTheCornerItsBoardLeavesEmpty()
    {
        string? strDir = TestRegistry.StrSiblingRegistryOrNull();
        if (strDir is null)
            return;
        List<string> aErrors = [];
        PcbOutline? oBoard = PartsRegistry.OLoadPcbOutline(
            strDir, "electronic/sparkfun-15440-bme280-qwiic", aErrors);
        Assert.True(oBoard is not null, string.Join("\n", aErrors));

        // Test figures for the plate, not a recommendation. The board's three
        // holes are at its other three corners; its minimum corner has none.
        ModulePlateParams p = new()
        {
            Board = oBoard,
            PlateThicknessMm = 2f,
            MarginMm = 1f,
            PostHeightMm = 4f,
            PostDiameterMm = 6f,
            ScrewDiameterMm = 2.5f,
            HoleClearanceMm = 0.25f,
        };
        float fVoxelMm = ModulePlateModel.FResolutionFloorMm(p);
        ScanBenchRunResult oResult = ORun(p, fVoxelMm);
        Assert.Equal(27.4, oResult.Geometry.BBoxXMm, tolerance: 2.0 * fVoxelMm);

        using OdcLibrary oLib = new(fVoxelMm);
        Voxels vox = ModulePlateModel.VoxBuild(oLib, p, fVoxelMm);
        bool BPostAt(float fX, float fY) => !ScanBenchSolids.VoxBox(
                oLib, new Vector3(fX - 2.5f, fY - 2.5f, 3f), new Vector3(fX + 2.5f, fY + 2.5f, 5f))
            .voxBoolIntersect(vox).bIsEmpty();
        Assert.False(BPostAt(1f + 2.54f, 1f + 2.54f), "a post stands at the board's empty corner");
        Assert.True(BPostAt(1f + 22.86f, 1f + 2.54f));
        Assert.True(BPostAt(1f + 2.54f, 1f + 22.86f));
        Assert.True(BPostAt(1f + 22.86f, 1f + 22.86f));
    }
}
