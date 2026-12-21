using System.Numerics;
using System.Text.Json;
using OpenDesignCore.Models;
using OpenDesignCore.Runs;
using PicoGK;
using Xunit;
using Xunit.Abstractions;

namespace OpenDesignCore.Tests;

/// <summary>
/// The scan bench's four printed parts. Each is a flat solid whose only fits
/// are holes a screw has to pass, and none carries a camera, a board or a
/// printer of its own. The tests are about the ways a part could break either
/// while exporting cleanly.
/// </summary>
public sealed class ScanBenchTests(ITestOutputHelper oOutput) : IDisposable
{
    private readonly string _strTempDir =
        Directory.CreateTempSubdirectory("odc-scan-bench-tests").FullName;

    public void Dispose() => Directory.Delete(_strTempDir, recursive: true);

    private string StrArtifacts => Path.Combine(_strTempDir, "artifacts");
    private string StrLedger => Path.Combine(_strTempDir, "ledger.db");

    internal const string StrTestSource = "test values, not a camera or a board";

    // ── stated test values ───────────────────────────────────────────────────
    //
    // Round numbers chosen so the geometry is small and the worked volumes in
    // tests/reference come out in a line. They describe no camera, no board and
    // no printer's fit, and were measured on nothing; the models have no default
    // set, so a test supplies its own. The 0.5 mm clearance is what puts every
    // floor at 0.5 mm.

    internal static ScanBenchCameraPlateParams OCameraPlateTestValues() => new()
    {
        ProfileWidthMm = 20f,
        PlateLengthMm = 40f,
        PlateThicknessMm = 4f,
        FrameScrewDiameterMm = 5f,
        FrameScrewSpacingMm = 20f,
        TripodScrewDiameterMm = 6f,
        TripodHeadDiameterMm = 12f,
        HoleClearanceMm = 0.5f,
        ReachMm = 10f,
        ArmEndMarginMm = 10f,
        RibAxis = ScanBenchRibAxis.AlongExtrusion,
        RibFaceOffsetMm = 5f,
        RibWidthMm = 3f,
        RibHeightMm = 3f,
    };

    internal static ScanBenchPiPlateParams OPiPlateTestValues() => new()
    {
        ProfileWidthMm = 20f,
        FrameScrewDiameterMm = 5f,
        FrameScrewSpacingMm = 40f,
        BodyWidthMm = 70f,
        BodyLengthMm = 60f,
        BodyDepthMm = 5f,
        FlangeWidthMm = 6f,
        FlangeThicknessMm = 2f,
        BoardHolePitchXMm = 50f,
        BoardHolePitchYMm = 44f,
        BoardOffsetXMm = 2f,
        BoardOffsetYMm = -3f,
        StandoffScrewDiameterMm = 3f,
        HoleClearanceMm = 0.5f,
        CableSlotCentreXMm = 20f,
        CableSlotCentreYMm = 0f,
        CableSlotWidthMm = 6f,
        CableSlotLengthMm = 20f,
    };

    internal static ScanBenchFootParams OFootTestValues() => new()
    {
        ProfileWidthMm = 20f,
        WallThicknessMm = 4f,
        WallHeightMm = 24f,
        SoleThicknessMm = 3f,
        FrameScrewDiameterMm = 5f,
        HoleClearanceMm = 0.5f,
        SlotLowMm = 8f,
        SlotTravelMm = 6f,
    };

    internal static ScanBenchWasherParams OWasherTestValues() => new()
    {
        OuterDiameterMm = 20f,
        ThicknessMm = 2f,
        ScrewDiameterMm = 5f,
        HoleClearanceMm = 0.5f,
    };

    private ScanBenchRunResult ORun(ScanBenchCameraPlateParams o, float? fVoxelMm = null, string strFrom = StrTestSource) =>
        ScanBenchRun.ExecuteCameraPlate(
            o, strFrom, fVoxelMm ?? ScanBenchCameraPlateModel.FResolutionFloorMm(o),
            StrArtifacts, StrLedger, "test-commit");

    private ScanBenchRunResult ORun(ScanBenchPiPlateParams o, float? fVoxelMm = null, string strFrom = StrTestSource) =>
        ScanBenchRun.ExecutePiPlate(
            o, strFrom, fVoxelMm ?? ScanBenchPiPlateModel.FResolutionFloorMm(o),
            StrArtifacts, StrLedger, "test-commit");

    private ScanBenchRunResult ORun(ScanBenchFootParams o, float? fVoxelMm = null) =>
        ScanBenchRun.ExecuteFoot(
            o, fVoxelMm ?? ScanBenchFootModel.FResolutionFloorMm(o), StrArtifacts, StrLedger, "test-commit");

    private ScanBenchRunResult ORun(ScanBenchWasherParams o, float? fVoxelMm = null) =>
        ScanBenchRun.ExecuteWasher(
            o, fVoxelMm ?? ScanBenchWasherModel.FResolutionFloorMm(o), StrArtifacts, StrLedger, "test-commit");

    private JsonDocument OSidecar(ScanBenchRunResult oResult) => JsonDocument.Parse(
        File.ReadAllBytes(OpenDesignCore.Provenance.ArtifactStore.StrPathFor(
            StrArtifacts, oResult.ProvenanceSha256, ".provenance.json")));

    /// <summary>
    /// True when a round pin of the given radius, run from one face to the
    /// other and beyond, meets no material.
    /// </summary>
    private static bool BPinPasses(
        Library oLib, Voxels vox, Vector3 vecFaceA, Vector3 vecFaceB, float fPinRadiusMm, float fVoxelMm) =>
        ScanBenchSolids.VoxBore(oLib, vecFaceA, vecFaceB, fPinRadiusMm, ScanBenchSolids.FOverMm(fVoxelMm))
            .voxBoolIntersect(vox).bIsEmpty();

    // ── no camera, board or fit of their own ─────────────────────────────────

    [Theory]
    [InlineData(typeof(ScanBenchCameraPlateParams))]
    [InlineData(typeof(ScanBenchPiPlateParams))]
    [InlineData(typeof(ScanBenchFootParams))]
    [InlineData(typeof(ScanBenchWasherParams))]
    [InlineData(typeof(ModulePlateParams))]
    public void NoParamsRecordKeepsADefaultSet(Type oType)
    {
        // Any static member handing back a filled-in set is a camera, a board
        // or a printer's fit that nobody measured.
        Assert.DoesNotContain(
            oType.GetMembers(
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic
                | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.DeclaredOnly),
            o => o is System.Reflection.MethodInfo { ReturnType: var t } && t == oType
                || o is System.Reflection.PropertyInfo { PropertyType: var tp } && tp == oType
                || o is System.Reflection.FieldInfo { FieldType: var tf } && tf == oType);

        // And every figure is `required`, the rib's direction included, so
        // leaving one out does not compile.
        System.Reflection.PropertyInfo[] aProps = oType.GetProperties();
        Assert.NotEmpty(aProps);
        Assert.All(
            aProps.Where(o => o.Name != "EqualityContract"),
            o => Assert.True(
                o.IsDefined(typeof(System.Runtime.CompilerServices.RequiredMemberAttribute), false),
                $"{oType.Name}.{o.Name} is not required"));
    }

    // ── what a run records ───────────────────────────────────────────────────

    [Fact]
    public void ACameraPlateRunRecordsEveryInputAndWhereTheCameraFiguresCameFrom()
    {
        ScanBenchCameraPlateParams oParams = OCameraPlateTestValues();
        ScanBenchRunResult oResult = ORun(oParams);

        Assert.True(File.Exists(oResult.ArtifactPath));
        using JsonDocument oDoc = OSidecar(oResult);
        JsonElement oRoot = oDoc.RootElement;

        Assert.Equal(ScanBenchCameraPlateModel.StrModelId, oRoot.GetProperty("model").GetString());
        Assert.Equal("test-commit", oRoot.GetProperty("commit").GetString());
        Assert.Equal("0.5000", oRoot.GetProperty("voxel_size_mm").GetString());

        JsonElement oInputs = oRoot.GetProperty("inputs");
        Assert.Equal(StrTestSource, oInputs.GetProperty("measured_from").GetString());
        Assert.Equal("20.000", oInputs.GetProperty("profile_width_mm").GetString());
        Assert.Equal("40.000", oInputs.GetProperty("plate_length_mm").GetString());
        Assert.Equal("4.000", oInputs.GetProperty("plate_thickness_mm").GetString());
        Assert.Equal("5.000", oInputs.GetProperty("frame_screw_diameter_mm").GetString());
        Assert.Equal("20.000", oInputs.GetProperty("frame_screw_spacing_mm").GetString());
        Assert.Equal("6.000", oInputs.GetProperty("tripod_screw_diameter_mm").GetString());
        Assert.Equal("12.000", oInputs.GetProperty("tripod_head_diameter_mm").GetString());
        Assert.Equal("0.500", oInputs.GetProperty("hole_clearance_mm").GetString());
        Assert.Equal("10.000", oInputs.GetProperty("reach_mm").GetString());
        Assert.Equal("10.000", oInputs.GetProperty("arm_end_margin_mm").GetString());
        Assert.Equal("along_extrusion", oInputs.GetProperty("rib_axis").GetString());
        Assert.Equal("5.000", oInputs.GetProperty("rib_face_offset_mm").GetString());
        Assert.Equal("3.000", oInputs.GetProperty("rib_width_mm").GetString());
        Assert.Equal("3.000", oInputs.GetProperty("rib_height_mm").GetString());

        // One input per member of the record, plus measured_from: a figure
        // added to the model and forgotten in the run would leave the sidecar
        // unable to reproduce the part.
        Assert.Equal(
            typeof(ScanBenchCameraPlateParams).GetProperties().Count(o => o.Name != "EqualityContract") + 1,
            oInputs.EnumerateObject().Count());

        JsonElement oDerived = oRoot.GetProperty("derived");
        Assert.Equal("6.000", oDerived.GetProperty("frame_hole_diameter_mm").GetString());
        Assert.Equal("7.000", oDerived.GetProperty("tripod_hole_diameter_mm").GetString());
        Assert.Equal("40.000", oDerived.GetProperty("outer_x_mm").GetString());
        Assert.Equal("40.000", oDerived.GetProperty("outer_y_mm").GetString());
        Assert.Equal("7.000", oDerived.GetProperty("outer_z_mm").GetString());
        Assert.Equal("0.5000", oDerived.GetProperty("resolution_floor_mm").GetString());

        // What the model does not check has to travel with the part.
        Assert.NotEmpty(oRoot.GetProperty("caveats").EnumerateArray());
    }

    [Fact]
    public void APiPlateRunRecordsEveryInputAndWhereTheBoardFiguresCameFrom()
    {
        ScanBenchPiPlateParams oParams = OPiPlateTestValues();
        ScanBenchRunResult oResult = ORun(oParams);

        Assert.True(File.Exists(oResult.ArtifactPath));
        using JsonDocument oDoc = OSidecar(oResult);
        JsonElement oRoot = oDoc.RootElement;
        Assert.Equal(ScanBenchPiPlateModel.StrModelId, oRoot.GetProperty("model").GetString());

        JsonElement oInputs = oRoot.GetProperty("inputs");
        Assert.Equal(StrTestSource, oInputs.GetProperty("measured_from").GetString());
        Assert.Equal("20.000", oInputs.GetProperty("profile_width_mm").GetString());
        Assert.Equal("5.000", oInputs.GetProperty("frame_screw_diameter_mm").GetString());
        Assert.Equal("40.000", oInputs.GetProperty("frame_screw_spacing_mm").GetString());
        Assert.Equal("70.000", oInputs.GetProperty("body_width_mm").GetString());
        Assert.Equal("60.000", oInputs.GetProperty("body_length_mm").GetString());
        Assert.Equal("5.000", oInputs.GetProperty("body_depth_mm").GetString());
        Assert.Equal("6.000", oInputs.GetProperty("flange_width_mm").GetString());
        Assert.Equal("2.000", oInputs.GetProperty("flange_thickness_mm").GetString());
        Assert.Equal("50.000", oInputs.GetProperty("board_hole_pitch_x_mm").GetString());
        Assert.Equal("44.000", oInputs.GetProperty("board_hole_pitch_y_mm").GetString());
        Assert.Equal("2.000", oInputs.GetProperty("board_offset_x_mm").GetString());
        Assert.Equal("-3.000", oInputs.GetProperty("board_offset_y_mm").GetString());
        Assert.Equal("3.000", oInputs.GetProperty("standoff_screw_diameter_mm").GetString());
        Assert.Equal("0.500", oInputs.GetProperty("hole_clearance_mm").GetString());
        Assert.Equal("20.000", oInputs.GetProperty("cable_slot_centre_x_mm").GetString());
        Assert.Equal("0.000", oInputs.GetProperty("cable_slot_centre_y_mm").GetString());
        Assert.Equal("6.000", oInputs.GetProperty("cable_slot_width_mm").GetString());
        Assert.Equal("20.000", oInputs.GetProperty("cable_slot_length_mm").GetString());
        Assert.Equal(
            typeof(ScanBenchPiPlateParams).GetProperties().Count(o => o.Name != "EqualityContract") + 1,
            oInputs.EnumerateObject().Count());

        JsonElement oDerived = oRoot.GetProperty("derived");
        Assert.Equal("6.000", oDerived.GetProperty("frame_hole_diameter_mm").GetString());
        Assert.Equal("4.000", oDerived.GetProperty("standoff_hole_diameter_mm").GetString());
        Assert.Equal("82.000", oDerived.GetProperty("outer_x_mm").GetString());
        Assert.Equal("72.000", oDerived.GetProperty("outer_y_mm").GetString());
        Assert.Equal("7.000", oDerived.GetProperty("outer_z_mm").GetString());
        Assert.NotEmpty(oRoot.GetProperty("caveats").EnumerateArray());
    }

    [Fact]
    public void AFootRunAndAWasherRunRecordEveryInput()
    {
        ScanBenchRunResult oFoot = ORun(OFootTestValues());
        Assert.True(File.Exists(oFoot.ArtifactPath));
        using (JsonDocument oDoc = OSidecar(oFoot))
        {
            JsonElement oRoot = oDoc.RootElement;
            Assert.Equal(ScanBenchFootModel.StrModelId, oRoot.GetProperty("model").GetString());
            JsonElement oInputs = oRoot.GetProperty("inputs");
            Assert.Equal("20.000", oInputs.GetProperty("profile_width_mm").GetString());
            Assert.Equal("4.000", oInputs.GetProperty("wall_thickness_mm").GetString());
            Assert.Equal("24.000", oInputs.GetProperty("wall_height_mm").GetString());
            Assert.Equal("3.000", oInputs.GetProperty("sole_thickness_mm").GetString());
            Assert.Equal("5.000", oInputs.GetProperty("frame_screw_diameter_mm").GetString());
            Assert.Equal("0.500", oInputs.GetProperty("hole_clearance_mm").GetString());
            Assert.Equal("8.000", oInputs.GetProperty("slot_low_mm").GetString());
            Assert.Equal("6.000", oInputs.GetProperty("slot_travel_mm").GetString());
            // No measured_from here: the foot fits the frame's profile and
            // screws, which are bought to a stated size, not measured.
            Assert.Equal(
                typeof(ScanBenchFootParams).GetProperties().Count(o => o.Name != "EqualityContract"),
                oInputs.EnumerateObject().Count());
            Assert.Equal("6.000", oRoot.GetProperty("derived").GetProperty("slot_width_mm").GetString());
            Assert.Equal("27.000", oRoot.GetProperty("derived").GetProperty("outer_z_mm").GetString());
        }

        ScanBenchRunResult oWasher = ORun(OWasherTestValues());
        Assert.True(File.Exists(oWasher.ArtifactPath));
        using (JsonDocument oDoc = OSidecar(oWasher))
        {
            JsonElement oRoot = oDoc.RootElement;
            Assert.Equal(ScanBenchWasherModel.StrModelId, oRoot.GetProperty("model").GetString());
            JsonElement oInputs = oRoot.GetProperty("inputs");
            Assert.Equal("20.000", oInputs.GetProperty("outer_diameter_mm").GetString());
            Assert.Equal("2.000", oInputs.GetProperty("thickness_mm").GetString());
            Assert.Equal("5.000", oInputs.GetProperty("screw_diameter_mm").GetString());
            Assert.Equal("0.500", oInputs.GetProperty("hole_clearance_mm").GetString());
            Assert.Equal(
                typeof(ScanBenchWasherParams).GetProperties().Count(o => o.Name != "EqualityContract"),
                oInputs.EnumerateObject().Count());
            Assert.Equal("6.000", oRoot.GetProperty("derived").GetProperty("hole_diameter_mm").GetString());
        }
    }

    [Fact]
    public void AFigureFinerThanAHundredthIsRecordedWhole()
    {
        // The webcam stand records two decimals. A clearance of 0.125 mm would
        // then be written 0.13, and a rerun from the sidecar would cut a
        // different hole. These runs record three.
        ScanBenchWasherParams oParams = OWasherTestValues() with { HoleClearanceMm = 0.125f };
        using JsonDocument oDoc = OSidecar(ORun(oParams));

        Assert.Equal(
            "0.125", oDoc.RootElement.GetProperty("inputs").GetProperty("hole_clearance_mm").GetString());
        Assert.Equal(
            "5.250", oDoc.RootElement.GetProperty("derived").GetProperty("hole_diameter_mm").GetString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void ABlankMeasuredFromIsRefused(string strBlank)
    {
        // The camera's and the board's figures are measurements. A run that
        // does not say what they were measured on has none.
        ArgumentException eCamera = Assert.Throws<ArgumentException>(
            () => ORun(OCameraPlateTestValues(), strFrom: strBlank));
        Assert.Contains("measured-from is blank", eCamera.Message);

        ArgumentException ePi = Assert.Throws<ArgumentException>(
            () => ORun(OPiPlateTestValues(), strFrom: strBlank));
        Assert.Contains("measured-from is blank", ePi.Message);

        Assert.False(File.Exists(StrLedger), "a refused run must not reach the ledger");
    }

    [Fact]
    public void TheSameInputsGiveTheSameBytes()
    {
        (ScanBenchRunResult oA, ScanBenchRunResult oB)[] aPairs =
        [
            (ORun(OCameraPlateTestValues()), ORun(OCameraPlateTestValues())),
            (ORun(OPiPlateTestValues()), ORun(OPiPlateTestValues())),
            (ORun(OFootTestValues()), ORun(OFootTestValues())),
            (ORun(OWasherTestValues()), ORun(OWasherTestValues())),
        ];

        Assert.All(aPairs, o =>
        {
            Assert.Equal(o.oA.ArtifactSha256, o.oB.ArtifactSha256);
            Assert.Equal(o.oA.ProvenanceSha256, o.oB.ProvenanceSha256);
        });
        // Four different parts, not one artifact four times.
        Assert.Equal(4, aPairs.Select(o => o.oA.ArtifactSha256).Distinct().Count());
    }

    [Fact]
    public void TheTwoCameraPlatesAreOneModelRunTwice()
    {
        // The bench has an overhead camera and an oblique one. They differ in
        // how far the arm reaches, which is an input, so there is one model.
        ScanBenchCameraPlateParams oShort = OCameraPlateTestValues();
        ScanBenchCameraPlateParams oLong = oShort with { ReachMm = oShort.ReachMm + 15f };

        ScanBenchRunResult oA = ORun(oShort);
        ScanBenchRunResult oB = ORun(oLong);

        Assert.NotEqual(oA.ArtifactSha256, oB.ArtifactSha256);
        using JsonDocument oDoc = OSidecar(oB);
        Assert.Equal("25.000", oDoc.RootElement.GetProperty("inputs").GetProperty("reach_mm").GetString());
        Assert.Equal("55.000", oDoc.RootElement.GetProperty("derived").GetProperty("outer_x_mm").GetString());
    }

    // ── the resolution floor ─────────────────────────────────────────────────

    [Fact]
    public void AVoxelCoarserThanTheFloorIsRefused()
    {
        ScanBenchCameraPlateParams oCamera = OCameraPlateTestValues();
        ScanBenchPiPlateParams oPi = OPiPlateTestValues();
        ScanBenchFootParams oFoot = OFootTestValues();
        ScanBenchWasherParams oWasher = OWasherTestValues();

        Assert.Contains("resolution floor", Assert.Throws<ResolutionFloorException>(
            () => ORun(oCamera, ScanBenchCameraPlateModel.FResolutionFloorMm(oCamera) * 1.5f)).Message);
        Assert.Contains("resolution floor", Assert.Throws<ResolutionFloorException>(
            () => ORun(oPi, ScanBenchPiPlateModel.FResolutionFloorMm(oPi) * 1.5f)).Message);
        Assert.Contains("resolution floor", Assert.Throws<ResolutionFloorException>(
            () => ORun(oFoot, ScanBenchFootModel.FResolutionFloorMm(oFoot) * 1.5f)).Message);
        Assert.Contains("resolution floor", Assert.Throws<ResolutionFloorException>(
            () => ORun(oWasher, ScanBenchWasherModel.FResolutionFloorMm(oWasher) * 1.5f)).Message);

        Assert.False(File.Exists(StrLedger), "a refused run must not reach the ledger");
    }

    [Fact]
    public void TheFloorFollowsTheSmallestOfClearanceWallAndHole()
    {
        // Three terms, and each has to be able to set the floor, or it is
        // decoration. Clearance sets it for the stated values.
        ScanBenchWasherParams oBase = OWasherTestValues();
        Assert.Equal(0.5f, ScanBenchWasherModel.FResolutionFloorMm(oBase));

        // A thin washer: half its thickness.
        Assert.Equal(0.3f, ScanBenchWasherModel.FResolutionFloorMm(oBase with { ThicknessMm = 0.6f }));

        // A small hole under a loose fit: an eighth of the hole. 2 mm screw,
        // 1 mm clearance, 4 mm hole.
        Assert.Equal(
            0.5f,
            ScanBenchWasherModel.FResolutionFloorMm(
                oBase with { ScrewDiameterMm = 2f, HoleClearanceMm = 1f, ThicknessMm = 4f }));

        // The Pi plate's stated values sit where two terms agree: the
        // clearance, and an eighth of the 4 mm standoff hole.
        Assert.Equal(0.5f, ScanBenchPiPlateModel.FResolutionFloorMm(OPiPlateTestValues()));
        Assert.Equal(
            0.375f,
            ScanBenchPiPlateModel.FResolutionFloorMm(
                OPiPlateTestValues() with { StandoffScrewDiameterMm = 2f }));
    }

    // ── the holes are the fit ────────────────────────────────────────────────

    [Fact]
    public void AtTheFloorEveryHoleStillPassesItsScrew()
    {
        // The floor is the coarsest voxel a model accepts, so it is the run
        // where each hole is least well made. A pin the size of the screw is
        // run through every hole of every part in the voxel field. A pin one
        // voxel fatter than the hole is run through one of them too, and must
        // not pass: otherwise this test would be measuring nothing.
        const float fVoxelMm = 0.5f;
        using OdcLibrary oLib = new(fVoxelMm);

        ScanBenchWasherParams oW = OWasherTestValues();
        Voxels voxWasher = ScanBenchWasherModel.VoxBuild(oLib, oW, fVoxelMm);
        Vector3 vecW0 = new(0, 0, 0);
        Vector3 vecW1 = new(0, 0, oW.ThicknessMm);
        Assert.True(BPinPasses(oLib, voxWasher, vecW0, vecW1, oW.ScrewDiameterMm / 2f, fVoxelMm), "washer");
        Assert.False(
            BPinPasses(
                oLib, voxWasher, vecW0, vecW1,
                ScanBenchWasherModel.FHoleDiameterMm(oW) / 2f + fVoxelMm, fVoxelMm),
            "a pin fatter than the washer's hole passed it");

        ScanBenchCameraPlateParams oC = OCameraPlateTestValues();
        Voxels voxCamera = ScanBenchCameraPlateModel.VoxBuild(oLib, oC, fVoxelMm);
        foreach (float fY in new[] { -oC.FrameScrewSpacingMm / 2f, oC.FrameScrewSpacingMm / 2f })
        {
            Assert.True(
                BPinPasses(
                    oLib, voxCamera,
                    new Vector3(oC.ProfileWidthMm / 2f, fY, 0),
                    new Vector3(oC.ProfileWidthMm / 2f, fY, oC.PlateThicknessMm),
                    oC.FrameScrewDiameterMm / 2f, fVoxelMm),
                $"camera plate frame hole at Y = {fY}");
        }
        float fXt = ScanBenchCameraPlateModel.FTripodXMm(oC);
        Assert.True(
            BPinPasses(
                oLib, voxCamera, new Vector3(fXt, 0, 0), new Vector3(fXt, 0, oC.PlateThicknessMm),
                oC.TripodScrewDiameterMm / 2f, fVoxelMm),
            "camera plate tripod hole");

        ScanBenchPiPlateParams oP = OPiPlateTestValues();
        Voxels voxPi = ScanBenchPiPlateModel.VoxBuild(oLib, oP, fVoxelMm);
        float fPiTop = ScanBenchPiPlateModel.FOuterZMm(oP);
        foreach (float fY in new[] { -oP.FrameScrewSpacingMm / 2f, oP.FrameScrewSpacingMm / 2f })
        {
            Assert.True(
                BPinPasses(
                    oLib, voxPi, new Vector3(0, fY, 0), new Vector3(0, fY, fPiTop),
                    oP.FrameScrewDiameterMm / 2f, fVoxelMm),
                $"Pi plate frame hole at Y = {fY}");
        }
        foreach (Vector2 vecAt in ScanBenchPiPlateModel.AStandoffCentresMm(oP))
        {
            Assert.True(
                BPinPasses(
                    oLib, voxPi, new Vector3(vecAt.X, vecAt.Y, 0), new Vector3(vecAt.X, vecAt.Y, fPiTop),
                    oP.StandoffScrewDiameterMm / 2f, fVoxelMm),
                $"Pi plate standoff hole at ({vecAt.X}, {vecAt.Y})");
        }

        ScanBenchFootParams oF = OFootTestValues();
        Voxels voxFoot = ScanBenchFootModel.VoxBuild(oLib, oF, fVoxelMm);
        float fMid = oF.ProfileWidthMm / 2f;
        foreach (float fZ in new[]
        {
            oF.SoleThicknessMm + oF.SlotLowMm,
            oF.SoleThicknessMm + oF.SlotLowMm + oF.SlotTravelMm,
        })
        {
            Assert.True(
                BPinPasses(
                    oLib, voxFoot, new Vector3(-oF.WallThicknessMm, fMid, fZ), new Vector3(0, fMid, fZ),
                    oF.FrameScrewDiameterMm / 2f, fVoxelMm),
                $"foot slot in the wall at X = 0, screw at Z = {fZ}");
            Assert.True(
                BPinPasses(
                    oLib, voxFoot, new Vector3(fMid, -oF.WallThicknessMm, fZ), new Vector3(fMid, 0, fZ),
                    oF.FrameScrewDiameterMm / 2f, fVoxelMm),
                $"foot slot in the wall at Y = 0, screw at Z = {fZ}");
        }
        oOutput.WriteLine("every hole passed a pin of its screw's diameter at a 0.5 mm voxel");
    }

    [Fact]
    public void TheFootsSlotEndsWhereItsTravelEnds()
    {
        // The travel is how far the foot can be lowered. Past the slot's upper
        // end, and below its lower end, the screw must meet the wall: a slot
        // cut longer than asked would export just as cleanly.
        const float fVoxelMm = 0.5f;
        using OdcLibrary oLib = new(fVoxelMm);
        ScanBenchFootParams oF = OFootTestValues();
        Voxels voxFoot = ScanBenchFootModel.VoxBuild(oLib, oF, fVoxelMm);

        float fMid = oF.ProfileWidthMm / 2f;
        float fLow = oF.SoleThicknessMm + oF.SlotLowMm;
        float fHigh = fLow + oF.SlotTravelMm;
        bool BScrewAt(float fZ) => BPinPasses(
            oLib, voxFoot, new Vector3(-oF.WallThicknessMm, fMid, fZ), new Vector3(0, fMid, fZ),
            oF.FrameScrewDiameterMm / 2f, fVoxelMm);

        Assert.True(BScrewAt((fLow + fHigh) / 2f), "the screw does not pass mid-slot");
        Assert.False(BScrewAt(fHigh + 2f), "the screw passes 2 mm above the slot's upper end");
        Assert.False(BScrewAt(fLow - 2f), "the screw passes 2 mm below the slot's lower end");
    }

    [Fact]
    public void ASolidWithNoHoleIsRefusedByTheGate()
    {
        // The gate's promise is that a part whose hole is shut does not leave
        // the run. Each of these has the right envelope and no way through.
        const float fVoxelMm = 0.5f;
        using OdcLibrary oLib = new(fVoxelMm);

        ScanBenchWasherParams oW = OWasherTestValues();
        Voxels voxDisc = ScanBenchSolids.VoxDiscZ(oLib, oW.OuterDiameterMm / 2f, 0, oW.ThicknessMm);
        GeometryValidationException eWasher = Assert.Throws<GeometryValidationException>(
            () => ScanBenchWasherModel.Validate(oLib, voxDisc, oW, fVoxelMm));
        Assert.Contains("the screw hole is not open", eWasher.Message);

        // The real washer passes the same gate.
        ScanBenchWasherModel.Validate(
            oLib, ScanBenchWasherModel.VoxBuild(oLib, oW, fVoxelMm), oW, fVoxelMm);

        // A foot whose walls were never slotted.
        ScanBenchFootParams oF = OFootTestValues();
        Voxels voxShoe = ScanBenchSolids.VoxBox(
            oLib,
            new Vector3(-oF.WallThicknessMm, -oF.WallThicknessMm, 0),
            new Vector3(oF.ProfileWidthMm, oF.ProfileWidthMm, ScanBenchFootModel.FOuterZMm(oF)));
        voxShoe -= ScanBenchSolids.VoxBox(
            oLib,
            new Vector3(0, 0, oF.SoleThicknessMm),
            new Vector3(oF.ProfileWidthMm + 5, oF.ProfileWidthMm + 5, ScanBenchFootModel.FOuterZMm(oF) + 5));
        GeometryValidationException eFoot = Assert.Throws<GeometryValidationException>(
            () => ScanBenchFootModel.Validate(oLib, voxShoe, oF, fVoxelMm));
        Assert.Contains("a slot in the wall", eFoot.Message);
        Assert.Contains("is not open", eFoot.Message);
    }

    [Fact]
    public void APluggedCableSlotIsRefusedByTheGate()
    {
        // The slot is a box, checked by a box. The plate is built whole, then
        // a film one millimetre thick is laid across the slot's mouth.
        const float fVoxelMm = 0.5f;
        using OdcLibrary oLib = new(fVoxelMm);
        ScanBenchPiPlateParams oP = OPiPlateTestValues();

        Voxels voxPlate = ScanBenchPiPlateModel.VoxBuild(oLib, oP, fVoxelMm);
        ScanBenchPiPlateModel.Validate(oLib, voxPlate, oP, fVoxelMm);

        voxPlate += ScanBenchSolids.VoxBox(
            oLib,
            new Vector3(
                oP.CableSlotCentreXMm - oP.CableSlotWidthMm / 2f,
                oP.CableSlotCentreYMm - oP.CableSlotLengthMm / 2f, 0),
            new Vector3(
                oP.CableSlotCentreXMm + oP.CableSlotWidthMm / 2f,
                oP.CableSlotCentreYMm + oP.CableSlotLengthMm / 2f, 1f));

        GeometryValidationException e = Assert.Throws<GeometryValidationException>(
            () => ScanBenchPiPlateModel.Validate(oLib, voxPlate, oP, fVoxelMm));
        Assert.Contains("the cable slot is not open", e.Message);
    }

    // ── the rib ──────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(8f)]
    [InlineData(-8f)]
    public void ARibAcrossTheExtrusionStandsOnTheSideItsOffsetNames(float fOffsetMm)
    {
        // Measured in the voxel field, not read off the parameter: a box inside
        // where the rib should be is full of material, and the same box
        // mirrored to the other side of the tripod screw is empty. A sign the
        // model accepted and ignored would export just as cleanly.
        const float fVoxelMm = 0.5f;
        using OdcLibrary oLib = new(fVoxelMm);
        ScanBenchCameraPlateParams oP = OCameraPlateTestValues() with
        {
            RibAxis = ScanBenchRibAxis.AcrossExtrusion,
            RibFaceOffsetMm = fOffsetMm,
        };
        Voxels voxPlate = ScanBenchCameraPlateModel.VoxBuild(oLib, oP, fVoxelMm);
        ScanBenchCameraPlateModel.Validate(oLib, voxPlate, oP, fVoxelMm);

        float fSign = Math.Sign(fOffsetMm);
        float fNear = Math.Abs(fOffsetMm) + 1f;
        float fFar = Math.Abs(fOffsetMm) + oP.RibWidthMm - 1f;
        float fZ0 = oP.PlateThicknessMm + 1f;
        float fZ1 = oP.PlateThicknessMm + oP.RibHeightMm - 1f;
        float fX0 = oP.ProfileWidthMm + 2f;
        float fX1 = ScanBenchCameraPlateModel.FOuterXMm(oP) - 2f;

        Voxels VoxProbe(float fSide) => ScanBenchSolids.VoxBox(
            oLib,
            new Vector3(fX0, Math.Min(fSide * fNear, fSide * fFar), fZ0),
            new Vector3(fX1, Math.Max(fSide * fNear, fSide * fFar), fZ1));

        Voxels voxOnRib = VoxProbe(fSign);
        voxOnRib.CalculateProperties(out float fProbeVolume, out BBox3 _);
        voxOnRib.voxBoolIntersect(voxPlate).CalculateProperties(out float fFilled, out BBox3 _);
        oOutput.WriteLine($"offset {fOffsetMm}: probe {fProbeVolume:F2} mm³, of which rib {fFilled:F2} mm³");

        Assert.InRange(fFilled, 0.9f * fProbeVolume, 1.1f * fProbeVolume);
        Assert.True(
            VoxProbe(-fSign).voxBoolIntersect(voxPlate).bIsEmpty(),
            "there is material where the rib's mirror image would be");

        (Vector2 vecMin, Vector2 vecMax) = ScanBenchCameraPlateModel.ORibFootprintMm(oP);
        Assert.Equal(Math.Min(fOffsetMm, fOffsetMm + fSign * oP.RibWidthMm), vecMin.Y);
        Assert.Equal(Math.Max(fOffsetMm, fOffsetMm + fSign * oP.RibWidthMm), vecMax.Y);
    }

    [Fact]
    public void TheRibsDirectionIsOneOfTwoWordsAndNothingElse()
    {
        Assert.Equal(ScanBenchRibAxis.AlongExtrusion, ScanBenchRun.ERibAxis("along_extrusion"));
        Assert.Equal(ScanBenchRibAxis.AcrossExtrusion, ScanBenchRun.ERibAxis("across_extrusion"));
        Assert.Equal("along_extrusion", ScanBenchRun.StrRibAxis(ScanBenchRibAxis.AlongExtrusion));
        Assert.Equal("across_extrusion", ScanBenchRun.StrRibAxis(ScanBenchRibAxis.AcrossExtrusion));

        // No default and no near miss: which way the lens mount's flat faces
        // is a fact about the camera.
        foreach (string? strBad in new[] { "", "along", "Along_Extrusion", "x", null })
        {
            ArgumentException e = Assert.Throws<ArgumentException>(() => ScanBenchRun.ERibAxis(strBad));
            Assert.Contains("along_extrusion", e.Message);
        }

        ArgumentException eEnum = Assert.Throws<ArgumentException>(
            () => ORun(OCameraPlateTestValues() with { RibAxis = (ScanBenchRibAxis)7 }));
        Assert.Contains("is not a direction", eEnum.Message);
    }

    // ── refusals ─────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(0f)]
    [InlineData(-0.2f)]
    [InlineData(float.NaN)]
    public void AClearanceThatIsNotAPositiveNumberIsRefused(float fClearanceMm)
    {
        // The clearance is a fit record's figure. Zero is a press fit nobody
        // asked for, and NaN passes every `<=` test there is.
        Assert.Contains("holeClearanceMm must be > 0", Assert.Throws<ArgumentException>(
            () => ORun(OCameraPlateTestValues() with { HoleClearanceMm = fClearanceMm }, 0.5f)).Message);
        Assert.Contains("holeClearanceMm must be > 0", Assert.Throws<ArgumentException>(
            () => ORun(OPiPlateTestValues() with { HoleClearanceMm = fClearanceMm }, 0.5f)).Message);
        Assert.Contains("holeClearanceMm must be > 0", Assert.Throws<ArgumentException>(
            () => ORun(OFootTestValues() with { HoleClearanceMm = fClearanceMm }, 0.5f)).Message);
        Assert.Contains("holeClearanceMm must be > 0", Assert.Throws<ArgumentException>(
            () => ORun(OWasherTestValues() with { HoleClearanceMm = fClearanceMm }, 0.5f)).Message);
    }

    [Fact]
    public void ACameraPlateThatCouldNotBeFittedIsRefused()
    {
        ScanBenchCameraPlateParams o = OCameraPlateTestValues();

        Assert.Contains("land on the extrusion", Assert.Throws<ArgumentException>(
            () => ORun(o with { ReachMm = 5f })).Message);
        Assert.Contains("narrower than its thread", Assert.Throws<ArgumentException>(
            () => ORun(o with { TripodHeadDiameterMm = 4f })).Message);
        Assert.Contains("run together", Assert.Throws<ArgumentException>(
            () => ORun(o with { FrameScrewSpacingMm = 5f })).Message);
        Assert.Contains("breaks out of the plate's edge", Assert.Throws<ArgumentException>(
            () => ORun(o with { ArmEndMarginMm = 3f })).Message);
        Assert.Contains("breaks out of the plate's edge", Assert.Throws<ArgumentException>(
            () => ORun(o with { PlateLengthMm = 25f })).Message);
        Assert.Contains("inside its", Assert.Throws<ArgumentException>(
            () => ORun(o with { RibFaceOffsetMm = 2f })).Message);
        Assert.Contains("does not lie on the arm", Assert.Throws<ArgumentException>(
            () => ORun(o with { RibWidthMm = 6f })).Message);
        // A rib on the frame's side of the screw, far enough to stand on the
        // strip the frame screws hold down.
        Assert.Contains("does not lie on the arm", Assert.Throws<ArgumentException>(
            () => ORun(o with { RibFaceOffsetMm = -9f })).Message);
        Assert.Contains("the rib's width and height", Assert.Throws<ArgumentException>(
            () => ORun(o with { RibHeightMm = float.NaN })).Message);
        Assert.Contains("must be > 0", Assert.Throws<ArgumentException>(
            () => ORun(o with { PlateThicknessMm = 0f })).Message);

        Assert.False(File.Exists(StrLedger), "a refused run must not reach the ledger");
    }

    [Fact]
    public void APiPlateThatCouldNotBeFittedIsRefused()
    {
        ScanBenchPiPlateParams o = OPiPlateTestValues();

        ArgumentException eStandoff = Assert.Throws<ArgumentException>(
            () => ORun(o with { BoardHolePitchXMm = 10f, BoardOffsetXMm = 0f }));
        Assert.Contains("standoff hole", eStandoff.Message);
        Assert.Contains("lies under the post", eStandoff.Message);

        ArgumentException eSlot = Assert.Throws<ArgumentException>(
            () => ORun(o with { CableSlotCentreXMm = 5f }));
        Assert.Contains("the cable slot", eSlot.Message);
        Assert.Contains("lies under the post", eSlot.Message);

        Assert.Contains("runs into a standoff hole", Assert.Throws<ArgumentException>(
            () => ORun(o with { CableSlotCentreXMm = 27f, CableSlotCentreYMm = 10f })).Message);
        Assert.Contains("breaks out of the body's edge", Assert.Throws<ArgumentException>(
            () => ORun(o with { BodyLengthMm = 50f })).Message);
        Assert.Contains("run together", Assert.Throws<ArgumentException>(
            () => ORun(o with { FrameScrewSpacingMm = 5f })).Message);
        Assert.Contains("They would run together", Assert.Throws<ArgumentException>(
            () => ORun(o with { BoardHolePitchYMm = 3f })).Message);
        Assert.Contains("not narrower than", Assert.Throws<ArgumentException>(
            () => ORun(o with { FrameScrewDiameterMm = 20f })).Message);
        Assert.Contains("the board's hole pitches", Assert.Throws<ArgumentException>(
            () => ORun(o with { BoardOffsetYMm = float.NaN })).Message);
        Assert.Contains("the cable slot's width and length", Assert.Throws<ArgumentException>(
            () => ORun(o with { CableSlotLengthMm = 0f })).Message);

        Assert.False(File.Exists(StrLedger), "a refused run must not reach the ledger");
    }

    [Fact]
    public void AFootOrAWasherThatCouldNotBeMadeIsRefused()
    {
        ScanBenchFootParams oF = OFootTestValues();

        Assert.Contains("fourth foot", Assert.Throws<ArgumentException>(
            () => ORun(oF with { SlotTravelMm = 0f })).Message);
        Assert.Contains("cut into the sole", Assert.Throws<ArgumentException>(
            () => ORun(oF with { SlotLowMm = 1f })).Message);
        Assert.Contains("break out of the wall's top", Assert.Throws<ArgumentException>(
            () => ORun(oF with { WallHeightMm = 15f })).Message);
        Assert.Contains("not narrower than", Assert.Throws<ArgumentException>(
            () => ORun(oF with { ProfileWidthMm = 6f })).Message);
        Assert.Contains("must be > 0", Assert.Throws<ArgumentException>(
            () => ORun(oF with { SoleThicknessMm = float.NaN })).Message);

        ScanBenchWasherParams oW = OWasherTestValues();
        Assert.Contains("not smaller than", Assert.Throws<ArgumentException>(
            () => ORun(oW with { OuterDiameterMm = 6f })).Message);
        Assert.Contains("must be > 0", Assert.Throws<ArgumentException>(
            () => ORun(oW with { ThicknessMm = -1f })).Message);

        Assert.False(File.Exists(StrLedger), "a refused run must not reach the ledger");
    }
}
