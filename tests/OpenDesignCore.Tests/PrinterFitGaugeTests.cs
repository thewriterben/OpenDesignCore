using System.Numerics;
using System.Text.Json;
using OpenDesignCore.Models;
using OpenDesignCore.Runs;
using PicoGK;
using Xunit;
using Xunit.Abstractions;

namespace OpenDesignCore.Tests;

/// <summary>
/// The gauge is an instrument: a column's dots name a clearance, and the hole
/// under them has to be the size that clearance means. The tests are about the
/// ways it could misreport while exporting cleanly: neighbouring columns
/// running together at a coarse voxel, a label on the wrong column, a pose
/// that draws something other than the plate, and a sidecar from which the
/// reading cannot be worked back.
/// </summary>
public sealed class PrinterFitGaugeTests(ITestOutputHelper oOutput) : IDisposable
{
    private readonly string _strTempDir =
        Directory.CreateTempSubdirectory("odc-printer-fit-gauge-tests").FullName;

    public void Dispose() => Directory.Delete(_strTempDir, recursive: true);

    private string StrArtifacts => Path.Combine(_strTempDir, "artifacts");
    private string StrLedger => Path.Combine(_strTempDir, "ledger.db");

    internal const string StrTestSource = "test values, not real parts";

    /// <summary>
    /// STATED TEST VALUES. These are not measurements of any pin, plate or
    /// hole. They are round numbers chosen so that the resolution floor comes
    /// out at its measured term, twice the clearance step (0.2 mm), and not at
    /// the eighth-of-a-feature term (2 mm dot / 8 = 0.25 mm).
    /// </summary>
    internal static PrinterFitGaugeParams OTestValues(string strOrientation = PrinterFitGaugeModel.StrOrientationXy)
    {
        bool bFlat = strOrientation == PrinterFitGaugeModel.StrOrientationXy;
        return new PrinterFitGaugeParams
        {
            Orientation = strOrientation,
            ProbePinDiameterMm = 6f,
            ProbePlateThicknessMm = 3f,
            ProbeHoleDiameterMm = bFlat ? 8f : null,
            PegHeightMm = bFlat ? 4f : null,
            ClearanceStartMm = -0.1f,
            ClearanceStepMm = 0.1f,
            RungCount = 4,
            PlateThicknessMm = 3f,
            WallMm = 3f,
            NotchDepthMm = 6f,
            TallyDotMm = 2f,
            ReferenceWidthMm = 10f,
            FootDepthMm = bFlat ? null : 12f,
            FootHeightMm = bFlat ? null : 2f,
        };
    }

    private PrinterFitGaugeRunResult ORun(PrinterFitGaugeParams oParams, float? fVoxelSizeMm = null)
        => PrinterFitGaugeRun.Execute(
            oParams, StrTestSource, fVoxelSizeMm ?? PrinterFitGaugeModel.FResolutionFloorMm(oParams),
            StrArtifacts, StrLedger, "test-commit");

    private JsonDocument OSidecar(PrinterFitGaugeRunResult oResult) => JsonDocument.Parse(
        File.ReadAllBytes(OpenDesignCore.Provenance.ArtifactStore.StrPathFor(
            StrArtifacts, oResult.ProvenanceSha256, ".provenance.json")));

    // ── no parts of its own ──────────────────────────────────────────────────

    [Fact]
    public void TheParamsKeepNoDefaultSet()
    {
        // Any static member handing back a filled-in set is a pin nobody measured.
        Assert.DoesNotContain(
            typeof(PrinterFitGaugeParams).GetMembers(
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic
                | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.DeclaredOnly),
            o => o is System.Reflection.MethodInfo { ReturnType: var t } && t == typeof(PrinterFitGaugeParams)
                || o is System.Reflection.PropertyInfo { PropertyType: var tp } && tp == typeof(PrinterFitGaugeParams)
                || o is System.Reflection.FieldInfo { FieldType: var tf } && tf == typeof(PrinterFitGaugeParams));

        // And every input is `required`, the optional ones too: leaving the
        // pegs or the foot out is said with a null, not by saying nothing.
        Assert.All(
            typeof(PrinterFitGaugeParams).GetProperties(),
            o => Assert.True(
                o.IsDefined(typeof(System.Runtime.CompilerServices.RequiredMemberAttribute), false),
                $"{o.Name} is not required"));
    }

    [Fact]
    public void ABlankMeasuredFromIsRefused()
    {
        ArgumentException e = Assert.Throws<ArgumentException>(() => PrinterFitGaugeRun.Execute(
            OTestValues(), "  ", 0.2f, StrArtifacts, StrLedger, "test-commit"));
        Assert.Contains("measured-from", e.Message);
    }

    // ── the schedule: what a column means ────────────────────────────────────

    [Fact]
    public void AColumnsSizesFollowTheClearanceItStandsFor()
    {
        PrinterFitGaugeParams o = OTestValues();

        // Worked by hand from the stated values: start -0.1, step 0.1.
        float[] afClearance = [-0.1f, 0.0f, 0.1f, 0.2f];
        float[] afHole = [5.8f, 6.0f, 6.2f, 6.4f];     // pin 6 + 2 c: a hole opens as c grows
        float[] afNotch = [2.8f, 3.0f, 3.2f, 3.4f];    // plate 3 + 2 c
        float[] afPeg = [8.2f, 8.0f, 7.8f, 7.6f];      // hole 8 - 2 c: a peg shrinks as c grows

        for (int n = 0; n < o.RungCount; n++)
        {
            Assert.Equal(afClearance[n], PrinterFitGaugeModel.FClearanceMm(o, n), 5);
            Assert.Equal(afHole[n], PrinterFitGaugeModel.FHoleDiameterMm(o, n), 5);
            Assert.Equal(afNotch[n], PrinterFitGaugeModel.FNotchWidthMm(o, n), 5);
            Assert.Equal(afPeg[n], PrinterFitGaugeModel.FPegDiameterMm(o, n), 5);
        }
    }

    [Fact]
    public void ARunListsEveryColumnSoAReadingCanBeWorkedBack()
    {
        PrinterFitGaugeRunResult oResult = ORun(OTestValues());

        Assert.True(File.Exists(oResult.ArtifactPath));
        using JsonDocument oDoc = OSidecar(oResult);
        JsonElement oRoot = oDoc.RootElement;

        Assert.Equal(PrinterFitGaugeModel.StrModelId, oRoot.GetProperty("model").GetString());
        Assert.Equal("test-commit", oRoot.GetProperty("commit").GetString());
        Assert.Equal("0.2000", oRoot.GetProperty("voxel_size_mm").GetString());

        JsonElement oInputs = oRoot.GetProperty("inputs");
        Assert.Equal(StrTestSource, oInputs.GetProperty("measured_from").GetString());
        Assert.Equal("xy", oInputs.GetProperty("orientation").GetString());
        Assert.Equal("6.000", oInputs.GetProperty("probe_pin_diameter_mm").GetString());
        Assert.Equal("3.000", oInputs.GetProperty("probe_plate_thickness_mm").GetString());
        Assert.Equal("8.000", oInputs.GetProperty("probe_hole_diameter_mm").GetString());
        Assert.Equal("-0.100", oInputs.GetProperty("clearance_start_mm").GetString());
        Assert.Equal("0.100", oInputs.GetProperty("clearance_step_mm").GetString());
        Assert.Equal(4, oInputs.GetProperty("rung_count").GetInt32());
        Assert.Equal("10.000", oInputs.GetProperty("reference_width_mm").GetString());
        Assert.Equal(JsonValueKind.Null, oInputs.GetProperty("foot_depth_mm").ValueKind);

        // The table a reading is looked up in. Column 2 carries three dots and
        // stands for 0.1 mm per side.
        JsonElement oColumns = oRoot.GetProperty("derived").GetProperty("columns");
        Assert.Equal(4, oColumns.GetArrayLength());
        JsonElement oThird = oColumns[2];
        Assert.Equal(2, oThird.GetProperty("column").GetInt32());
        Assert.Equal(3, oThird.GetProperty("tally_dots").GetInt32());
        Assert.Equal("0.100", oThird.GetProperty("clearance_mm").GetString());
        Assert.Equal("6.200", oThird.GetProperty("hole_diameter_mm").GetString());
        Assert.Equal("3.200", oThird.GetProperty("notch_width_mm").GetString());
        Assert.Equal("7.800", oThird.GetProperty("peg_diameter_mm").GetString());

        // The sidecar says in its own words that it is not a fit entry.
        Assert.Contains(
            oRoot.GetProperty("caveats").EnumerateArray(),
            o => o.GetString()!.Contains("not a fit entry"));
    }

    [Fact]
    public void TheSameInputsGiveTheSameBytes()
    {
        System.Diagnostics.Stopwatch oClock = System.Diagnostics.Stopwatch.StartNew();
        PrinterFitGaugeRunResult oFirst = ORun(OTestValues());
        TimeSpan oAtTheFloor = oClock.Elapsed;
        PrinterFitGaugeRunResult oSecond = ORun(OTestValues());

        Assert.Equal(oFirst.ArtifactSha256, oSecond.ArtifactSha256);
        Assert.Equal(oFirst.ProvenanceSha256, oSecond.ProvenanceSha256);

        // What a run costs, for the reading procedure's "how long, how big".
        oClock.Restart();
        PrinterFitGaugeRunResult oFiner = ORun(OTestValues(), 0.1f);
        oOutput.WriteLine(
            $"voxel 0.2 mm: {new FileInfo(oFirst.ArtifactPath).Length} bytes of STL in "
            + $"{oAtTheFloor.TotalSeconds:F1} s; voxel 0.1 mm: "
            + $"{new FileInfo(oFiner.ArtifactPath).Length} bytes in {oClock.Elapsed.TotalSeconds:F1} s");
    }

    // ── the floor ────────────────────────────────────────────────────────────

    [Fact]
    public void AVoxelCoarserThanTheFloorIsRefused()
    {
        PrinterFitGaugeParams o = OTestValues();
        Assert.Equal(0.2f, PrinterFitGaugeModel.FResolutionFloorMm(o), 5);

        using OdcLibrary oLib = new(0.25f);
        ResolutionFloorException e = Assert.Throws<ResolutionFloorException>(
            () => PrinterFitGaugeModel.VoxBuild(oLib, o, 0.25f));
        Assert.Contains("resolution floor", e.Message);
        Assert.Contains("clearance step", e.Message);
    }

    [Fact]
    public void AFinerStepLowersTheFloor()
    {
        // The floor follows the step, not only the feature sizes: halve the
        // step and neighbouring holes are half as far apart.
        PrinterFitGaugeParams o = OTestValues() with { ClearanceStepMm = 0.05f };
        Assert.Equal(0.1f, PrinterFitGaugeModel.FResolutionFloorMm(o), 5);
    }

    /// <summary>
    /// The claim the floor rests on (ADR-0026): at the floor, every hole,
    /// notch and peg is within a quarter of the step of its drawn size, and
    /// each hole and notch is larger than the one before. A gauge that fails
    /// this exports cleanly and reads a wrong clearance.
    ///
    /// <para>
    /// The sizes are measured on the mesh, because the mesh is what is
    /// exported and printed: its vertices are turned back into the plate
    /// frame, and a hole's diameter is twice their mean distance from its
    /// axis. A measurement by removed volume was tried first and dropped: on
    /// a slab this small it moved by up to 0.14 mm with where the slab's own
    /// faces fell between voxels, while the mesh did not move at all.
    /// </para>
    /// </summary>
    [Theory]
    [InlineData(PrinterFitGaugeModel.StrOrientationXy, 1f)]
    [InlineData(PrinterFitGaugeModel.StrOrientationXz, 1f)]
    [InlineData(PrinterFitGaugeModel.StrOrientationYz, 1f)]
    [InlineData(PrinterFitGaugeModel.StrOrientationXy, 0.5f)]
    public void GaugeAtItsFloorKeepsEveryRungApart(string strOrientation, float fOfTheFloor)
    {
        // Sizes that are not multiples of the voxel. With the round test
        // values every notch wall lands on a voxel plane, the one place where
        // a careless build and a careful one give the same answer.
        PrinterFitGaugeParams o = OTestValues(strOrientation) with
        {
            ProbePinDiameterMm = 6.03f,
            ProbePlateThicknessMm = 3.07f,
            WallMm = 3.03f,
        };
        Assert.Equal(0.2f, PrinterFitGaugeModel.FResolutionFloorMm(o), 5);
        float fVoxel = fOfTheFloor * PrinterFitGaugeModel.FResolutionFloorMm(o);
        float fTolerance = o.ClearanceStepMm / 4f;

        using OdcLibrary oLib = new(fVoxel);
        Voxels voxGauge = PrinterFitGaugeModel.VoxBuild(oLib, o, fVoxel);
        PrinterFitGaugeModel.Validate(oLib, voxGauge, o, fVoxel);

        Mesh mshGauge = voxGauge.mshAsMesh();
        List<Vector3> aUvw = [];
        for (int i = 0; i < mshGauge.nVertexCount(); i++)
        {
            Vector3 vec = mshGauge.vecVertexAt(i);
            aUvw.Add(strOrientation switch
            {
                PrinterFitGaugeModel.StrOrientationXz => new Vector3(vec.X, vec.Z, -vec.Y),
                PrinterFitGaugeModel.StrOrientationYz => new Vector3(vec.Y, vec.Z, vec.X),
                _ => vec,
            });
        }

        float fT = o.PlateThicknessMm;
        float fV = PrinterFitGaugeModel.FPlateHeightMm(o);
        float fMargin = o.WallMm / 3f;

        // Twice the mean distance from an axis along w at (u, v), over the
        // vertices between two heights and no further out than the margin.
        double FDiameter(float fU, float fAxisV, float fW0, float fW1, float fDrawn) => 2.0 * aUvw
            .Where(vec => vec.Z > fW0 && vec.Z < fW1)
            .Select(vec => (double)Vector2.Distance(new Vector2(vec.X, vec.Y), new Vector2(fU, fAxisV)))
            .Where(fR => fR < fDrawn / 2f + fMargin)
            .Average();

        double fWorst = 0;
        List<double> aHoles = [], aNotches = [];
        for (int n = 0; n < o.RungCount; n++)
        {
            float fU = PrinterFitGaugeModel.FColumnCentreUMm(o, n);

            float fDrawnHole = PrinterFitGaugeModel.FHoleDiameterMm(o, n);
            double fHole = FDiameter(
                fU, PrinterFitGaugeModel.FHoleCentreVMm(o), fT / 4f, 3f * fT / 4f, fDrawnHole);

            // A notch's width is the distance between its two walls, each the
            // mean u of the vertices on it, taken through the middle of the
            // notch's depth and of the plate's thickness.
            float fDrawnNotch = PrinterFitGaugeModel.FNotchWidthMm(o, n);
            List<float> aWall = [.. aUvw
                .Where(vec => vec.Z > fT / 4f && vec.Z < 3f * fT / 4f
                    && vec.Y > fV - 0.75f * o.NotchDepthMm && vec.Y < fV - 0.25f * o.NotchDepthMm
                    && Math.Abs(vec.X - fU) < fDrawnNotch / 2f + fMargin)
                .Select(vec => vec.X)];
            double fNotch = aWall.Where(f => f > fU).Average() - aWall.Where(f => f < fU).Average();

            string strPeg = "";
            if (PrinterFitGaugeModel.BHasPegs(o))
            {
                float fDrawnPeg = PrinterFitGaugeModel.FPegDiameterMm(o, n);
                float fPegHeight = o.PegHeightMm!.Value;
                double fPeg = FDiameter(
                    fU, PrinterFitGaugeModel.FPegCentreVMm(o),
                    fT + 0.25f * fPegHeight, fT + 0.75f * fPegHeight, fDrawnPeg);
                fWorst = Math.Max(fWorst, Math.Abs(fPeg - fDrawnPeg));
                strPeg = $", peg drawn {fDrawnPeg:F3} built {fPeg:F4}";
            }

            oOutput.WriteLine(
                $"{strOrientation} column {n}: hole drawn {fDrawnHole:F3} built {fHole:F4}, "
                + $"notch drawn {fDrawnNotch:F3} built {fNotch:F4}{strPeg}");

            fWorst = Math.Max(fWorst, Math.Max(Math.Abs(fHole - fDrawnHole), Math.Abs(fNotch - fDrawnNotch)));
            aHoles.Add(fHole);
            aNotches.Add(fNotch);
        }

        oOutput.WriteLine(
            $"{strOrientation} voxel {fVoxel:F3}: worst departure {fWorst:F4} mm, allowed {fTolerance:F4} mm");
        Assert.True(fWorst <= fTolerance, $"worst departure {fWorst:F4} mm is over {fTolerance:F4} mm");
        for (int n = 1; n < o.RungCount; n++)
        {
            Assert.True(aHoles[n] > aHoles[n - 1], $"hole {n} is not larger than hole {n - 1}");
            Assert.True(aNotches[n] > aNotches[n - 1], $"notch {n} is not wider than notch {n - 1}");
        }
    }

    // ── the label ────────────────────────────────────────────────────────────

    [Fact]
    public void ColumnNCarriesNPlusOneDotsAndNoMore()
    {
        // Wide enough for three rows: nine columns, so column 8 fills a 3 x 3.
        PrinterFitGaugeParams o = OTestValues() with { RungCount = 9, ClearanceStartMm = 0f };
        float fVoxel = PrinterFitGaugeModel.FResolutionFloorMm(o);

        using OdcLibrary oLib = new(fVoxel);
        Voxels voxGauge = PrinterFitGaugeModel.VoxBuild(oLib, o, fVoxel);

        float fMid = o.PlateThicknessMm / 2f;
        for (int n = 0; n < o.RungCount; n++)
        {
            // All nine places a dot could be, whether or not column n uses them.
            int nOpen = 0;
            for (int k = 0; k < PrinterFitGaugeModel.NMaxRungs; k++)
            {
                Vector2 vecDot = PrinterFitGaugeModel.VecTallyDotUvMm(o, n, k);
                float fProbe = o.TallyDotMm / 2f;
                Voxels voxProbe = new(Utils.mshCreateCube(
                    oLib, new Vector3(fProbe), new Vector3(vecDot.X, vecDot.Y, fMid)));
                voxProbe.CalculateProperties(out float fAlone, out _);
                voxProbe.voxBoolIntersect(voxGauge).CalculateProperties(out float fKept, out _);
                if (fKept < 0.01f * fAlone)
                    nOpen++;
                else
                    Assert.True(fKept > 0.9f * fAlone, $"column {n} place {k} is half open");
            }

            Assert.Equal(n + 1, nOpen);
        }
    }

    // ── the pose ─────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(PrinterFitGaugeModel.StrOrientationXy)]
    [InlineData(PrinterFitGaugeModel.StrOrientationXz)]
    [InlineData(PrinterFitGaugeModel.StrOrientationYz)]
    public void TheBuiltGaugeFillsTheEnvelopeItsOrientationNames(string strOrientation)
    {
        PrinterFitGaugeParams o = OTestValues(strOrientation);
        float fVoxel = PrinterFitGaugeModel.FResolutionFloorMm(o);

        using OdcLibrary oLib = new(fVoxel);
        Voxels voxGauge = PrinterFitGaugeModel.VoxBuild(oLib, o, fVoxel);
        BBox3 oBox = voxGauge.oCalculateBoundingBox();
        Vector3 vecSize = oBox.vecSize();

        // Worked by hand from the stated values. Column width is a full row of
        // dots, 2 * (2 * 2) + 2 = 10; pitch 13; plate length 3 + 4 * 13 + 10 + 3
        // = 68. Flat: dots to 9, pegs to 20.2, holes to 29.6, plate height
        // 29.6 + 3 + 6 = 38.6, and the tongue takes it to 48.6; thickness 3 and
        // a 4 mm peg make 7. Upright there are no pegs and a 2 mm foot: dots
        // from 5 to 11, holes to 20.4, plate height 29.4, with the tongue 39.4;
        // the foot is 12 deep.
        Vector3 vecExpected = strOrientation switch
        {
            PrinterFitGaugeModel.StrOrientationXy => new Vector3(68f, 48.6f, 7f),
            PrinterFitGaugeModel.StrOrientationXz => new Vector3(68f, 12f, 39.4f),
            _ => new Vector3(12f, 68f, 39.4f),
        };

        Assert.Equal(vecExpected.X, PrinterFitGaugeModel.FOuterXMm(o), 3);
        Assert.Equal(vecExpected.Y, PrinterFitGaugeModel.FOuterYMm(o), 3);
        Assert.Equal(vecExpected.Z, PrinterFitGaugeModel.FOuterZMm(o), 3);

        float fSlack = 2f * fVoxel;
        Assert.InRange(vecSize.X, vecExpected.X - fSlack, vecExpected.X + fSlack);
        Assert.InRange(vecSize.Y, vecExpected.Y - fSlack, vecExpected.Y + fSlack);
        Assert.InRange(vecSize.Z, vecExpected.Z - fSlack, vecExpected.Z + fSlack);

        // It sits on the bed in every orientation: nothing below Z = 0.
        Assert.InRange(oBox.vecMin.Z, -fSlack, fSlack);
    }

    [Fact]
    public void AnUprightGaugeOpensItsNotchesUpward()
    {
        // A notch is bridged if the plate stands on the wrong edge. The edge the
        // notches open in must be the top of the print, and the other edge on
        // the bed.
        PrinterFitGaugeParams o = OTestValues(PrinterFitGaugeModel.StrOrientationXz);
        Vector3 vecTop = PrinterFitGaugeModel.VecPose(o, 0, PrinterFitGaugeModel.FPlateHeightMm(o), 0);
        Vector3 vecBottom = PrinterFitGaugeModel.VecPose(o, 0, 0, 0);
        Assert.True(vecTop.Z > vecBottom.Z);
        Assert.Equal(0f, vecBottom.Z);
    }

    // ── refusals ─────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("flat")]
    [InlineData("XY")]
    [InlineData("")]
    public void AnOrientationThatIsNotAFitKeyIsRefused(string strOrientation)
    {
        ArgumentException e = Assert.Throws<ArgumentException>(
            () => PrinterFitGaugeModel.ValidateParams(OTestValues() with { Orientation = strOrientation }));
        Assert.Contains("xy, xz, yz", e.Message);
    }

    [Fact]
    public void PegsAreRefusedOnAnUprightGauge()
    {
        PrinterFitGaugeParams o = OTestValues(PrinterFitGaugeModel.StrOrientationXz) with
        {
            ProbeHoleDiameterMm = 8f,
            PegHeightMm = 4f,
        };
        ArgumentException e = Assert.Throws<ArgumentException>(() => PrinterFitGaugeModel.ValidateParams(o));
        Assert.Contains("unsupported", e.Message);
    }

    [Fact]
    public void HalfAPegLadderIsRefused()
    {
        ArgumentException e = Assert.Throws<ArgumentException>(
            () => PrinterFitGaugeModel.ValidateParams(OTestValues() with { PegHeightMm = null }));
        Assert.Contains("both or neither", e.Message);
    }

    [Fact]
    public void AFootIsRequiredUprightAndRefusedFlat()
    {
        ArgumentException eNone = Assert.Throws<ArgumentException>(() => PrinterFitGaugeModel.ValidateParams(
            OTestValues(PrinterFitGaugeModel.StrOrientationYz) with { FootDepthMm = null, FootHeightMm = null }));
        Assert.Contains("foot", eNone.Message);

        ArgumentException eFlat = Assert.Throws<ArgumentException>(() => PrinterFitGaugeModel.ValidateParams(
            OTestValues() with { FootDepthMm = 12f, FootHeightMm = 2f }));
        Assert.Contains("foot", eFlat.Message);

        ArgumentException eThin = Assert.Throws<ArgumentException>(() => PrinterFitGaugeModel.ValidateParams(
            OTestValues(PrinterFitGaugeModel.StrOrientationXz) with { FootDepthMm = 3f }));
        Assert.Contains("no foot", eThin.Message);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(10)]
    public void ARungCountOutsideTwoToNineIsRefused(int nRungs)
    {
        ArgumentException e = Assert.Throws<ArgumentException>(
            () => PrinterFitGaugeModel.ValidateParams(OTestValues() with { RungCount = nRungs }));
        Assert.Contains("rung count", e.Message);
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(-0.1f)]
    [InlineData(float.NaN)]
    public void AStepThatIsNotAStepIsRefused(float fStepMm)
    {
        ArgumentException e = Assert.Throws<ArgumentException>(
            () => PrinterFitGaugeModel.ValidateParams(OTestValues() with { ClearanceStepMm = fStepMm }));
        Assert.Contains("clearance step", e.Message);
    }

    [Fact]
    public void AnInterferenceThatLeavesNoHoleIsRefused()
    {
        // Start at -3 mm per side: the 6 mm pin's first hole would be 0 mm.
        ArgumentException e = Assert.Throws<ArgumentException>(
            () => PrinterFitGaugeModel.ValidateParams(OTestValues() with { ClearanceStartMm = -3f }));
        Assert.Contains("column 0", e.Message);
    }

    [Fact]
    public void APegLadderThatRunsOutIsRefused()
    {
        // Hole 8, step 1, nine rungs from 0: the last peg would be 8 - 16.
        ArgumentException e = Assert.Throws<ArgumentException>(() => PrinterFitGaugeModel.ValidateParams(
            OTestValues() with { ClearanceStartMm = 0f, ClearanceStepMm = 1f, RungCount = 9 }));
        Assert.Contains("last column's peg", e.Message);
    }
}
