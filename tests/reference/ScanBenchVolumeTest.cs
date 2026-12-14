using OpenDesignCore.Models;
using PicoGK;
using Xunit;
using Xunit.Abstractions;

namespace OpenDesignCore.Tests.Reference;

/// <summary>
/// Reference case: the four scan bench parts' voxel volumes against their
/// closed-form volumes.
///
/// <para>
/// Each part is boxes and round holes, so each has an exact volume. The models
/// cut a bounding solid with boxes and capsules; this computes the other way,
/// by adding the solids up and taking the holes off as cylinders, in doubles
/// and from the parameters alone. It calls none of the models' own derived
/// figures (hole diameters, outer sizes), so the two share no arithmetic. See
/// <c>README.md</c> for the entry.
/// </para>
///
/// <para>
/// <b>The inputs are stated test values.</b> The models keep no default set,
/// because the camera's and the board's figures are measurements and the
/// clearance is a printer's fit record. A volume check needs numbers, not a
/// camera, so these are round figures chosen for the test and describe nothing
/// that exists.
/// </para>
/// </summary>
public sealed class ScanBenchVolumeTest(ITestOutputHelper oOutput)
{
    // ── washer ───────────────────────────────────────────────────────────────

    /// <summary>Stated test values. Hole 5 + 2 * 0.5 = 6.</summary>
    private static ScanBenchWasherParams OWasher() => new()
    {
        OuterDiameterMm = 20f,
        ThicknessMm = 2f,
        ScrewDiameterMm = 5f,
        HoleClearanceMm = 0.5f,
    };

    /// <summary>
    /// <code>
    /// V = pi/4 * (outer² - hole²) * thickness,  hole = screw + 2*clearance
    /// </code>
    /// For the stated inputs: pi/4 * (400 - 36) * 2 = 182 pi = 571.770 mm³.
    /// </summary>
    private static double FWasherVolume(ScanBenchWasherParams p)
    {
        double fHole = p.ScrewDiameterMm + (2.0 * p.HoleClearanceMm);
        return Math.PI / 4.0 * (((double)p.OuterDiameterMm * p.OuterDiameterMm) - (fHole * fHole))
            * p.ThicknessMm;
    }

    /// <summary>
    /// Two annular faces, the outer wall and the hole's wall.
    /// For the stated inputs: 182 pi + 40 pi + 12 pi = 234 pi = 735.133 mm².
    /// </summary>
    private static double FWasherArea(ScanBenchWasherParams p)
    {
        double fHole = p.ScrewDiameterMm + (2.0 * p.HoleClearanceMm);
        double fFaces = 2 * Math.PI / 4.0 * (((double)p.OuterDiameterMm * p.OuterDiameterMm) - (fHole * fHole));
        double fWalls = Math.PI * (p.OuterDiameterMm + fHole) * p.ThicknessMm;
        return fFaces + fWalls;
    }

    // ── foot ─────────────────────────────────────────────────────────────────

    /// <summary>Stated test values. Slot 6 wide, its axis travelling 6.</summary>
    private static ScanBenchFootParams OFoot() => new()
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

    /// <summary>Area of one slot's outline: a rectangle and two half discs.</summary>
    private static double FFootSlotOutline(ScanBenchFootParams p)
    {
        double fSlot = p.FrameScrewDiameterMm + (2.0 * p.HoleClearanceMm);
        return (fSlot * p.SlotTravelMm) + (Math.PI * fSlot * fSlot / 4.0);
    }

    /// <summary>
    /// By adding solids: the sole, the wall along one side, the shorter wall
    /// that butts against it, less one slot through each wall.
    /// <code>
    /// V = (W+t)² * sole  +  t*(W+t)*h  +  W*t*h  -  2 * t * (slot*travel + pi*slot²/4)
    /// </code>
    /// For the stated inputs: 1728 + 2304 + 1920 - 2*4*(36 + 9 pi)
    /// = 5664 - 72 pi = 5437.805 mm³.
    /// </summary>
    private static double FFootVolume(ScanBenchFootParams p)
    {
        double fOuter = (double)p.ProfileWidthMm + p.WallThicknessMm;
        double fSole = fOuter * fOuter * p.SoleThicknessMm;
        double fLongWall = p.WallThicknessMm * fOuter * p.WallHeightMm;
        double fShortWall = (double)p.ProfileWidthMm * p.WallThicknessMm * p.WallHeightMm;
        return fSole + fLongWall + fShortWall - (2 * p.WallThicknessMm * FFootSlotOutline(p));
    }

    /// <summary>
    /// Face by face. Underside 576; the walls' L-shaped top 176; the sole's
    /// top inside the walls 400; the two outer faces 2 * 648; the two faces
    /// where the sole's edge and a wall's end show, 2 * 168; the two inner
    /// faces 2 * 480. That is 3744. Each slot takes its outline off an outer
    /// and an inner face and adds its own wall, outline length times wall
    /// thickness.
    /// For the stated inputs: 3744 - 4*(36 + 9 pi) + 2*4*(12 + 6 pi)
    /// = 3696 + 12 pi = 3733.699 mm².
    /// </summary>
    private static double FFootArea(ScanBenchFootParams p)
    {
        double fW = p.ProfileWidthMm;
        double fT = p.WallThicknessMm;
        double fH = p.WallHeightMm;
        double fOuter = fW + fT;
        double fTall = fH + p.SoleThicknessMm;
        double fSlot = p.FrameScrewDiameterMm + (2.0 * p.HoleClearanceMm);

        double fUnderside = fOuter * fOuter;
        double fWallTops = (fOuter * fOuter) - (fW * fW);
        double fSoleTop = fW * fW;
        double fOuterFaces = 2 * fOuter * fTall;
        double fEndFaces = 2 * ((fOuter * p.SoleThicknessMm) + (fT * fH));
        double fInnerFaces = 2 * fW * fH;
        double fSlotMouths = 4 * FFootSlotOutline(p);
        double fSlotWalls = 2 * fT * ((2.0 * p.SlotTravelMm) + (Math.PI * fSlot));

        return fUnderside + fWallTops + fSoleTop + fOuterFaces + fEndFaces + fInnerFaces
            - fSlotMouths + fSlotWalls;
    }

    // ── camera plate ─────────────────────────────────────────────────────────

    /// <summary>Stated test values. Not a camera; measured on nothing.</summary>
    private static ScanBenchCameraPlateParams OCameraPlate() => new()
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

    /// <summary>
    /// The plate, the rib standing on it along its whole length, less two
    /// frame holes and the tripod hole.
    /// <code>
    /// V = (W + reach + margin) * L * T  +  ribW * L * ribH
    ///     - pi/4 * (2*frameHole² + tripodHole²) * T
    /// </code>
    /// For the stated inputs: 6400 + 360 - pi/4 * (72 + 49) * 4
    /// = 6760 - 121 pi = 6379.867 mm³. Holds for a rib along the extrusion,
    /// which is what the stated inputs ask for.
    /// </summary>
    private static double FCameraPlateVolume(ScanBenchCameraPlateParams p)
    {
        double fX = (double)p.ProfileWidthMm + p.ReachMm + p.ArmEndMarginMm;
        double fFrameHole = p.FrameScrewDiameterMm + (2.0 * p.HoleClearanceMm);
        double fTripodHole = p.TripodScrewDiameterMm + (2.0 * p.HoleClearanceMm);
        double fPlate = fX * p.PlateLengthMm * p.PlateThicknessMm;
        double fRib = (double)p.RibWidthMm * p.PlateLengthMm * p.RibHeightMm;
        double fHoles = Math.PI / 4.0
            * ((2 * fFrameHole * fFrameHole) + (fTripodHole * fTripodHole)) * p.PlateThicknessMm;
        return fPlate + fRib - fHoles;
    }

    /// <summary>
    /// The plate's two faces and four edges, 3200 + 640. The rib's top stands
    /// in for the patch it covers, so it adds only its two long faces and two
    /// ends, 240 + 18. Each hole takes a disc off both faces and adds its wall.
    /// For the stated inputs: 3840 + 258 - 2 * pi/4 * 121 + pi * 19 * 4
    /// = 4098 + 15.5 pi = 4146.695 mm².
    /// </summary>
    private static double FCameraPlateArea(ScanBenchCameraPlateParams p)
    {
        double fX = (double)p.ProfileWidthMm + p.ReachMm + p.ArmEndMarginMm;
        double fL = p.PlateLengthMm;
        double fFrameHole = p.FrameScrewDiameterMm + (2.0 * p.HoleClearanceMm);
        double fTripodHole = p.TripodScrewDiameterMm + (2.0 * p.HoleClearanceMm);

        double fPlate = (2 * fX * fL) + (2 * (fX + fL) * p.PlateThicknessMm);
        double fRib = (2 * fL * p.RibHeightMm) + (2.0 * p.RibWidthMm * p.RibHeightMm);
        double fMouths = 2 * Math.PI / 4.0 * ((2 * fFrameHole * fFrameHole) + (fTripodHole * fTripodHole));
        double fHoleWalls = Math.PI * ((2 * fFrameHole) + fTripodHole) * p.PlateThicknessMm;
        return fPlate + fRib - fMouths + fHoleWalls;
    }

    // ── Pi plate ─────────────────────────────────────────────────────────────

    /// <summary>Stated test values. Not a board; measured on nothing.</summary>
    private static ScanBenchPiPlateParams OPiPlate() => new()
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

    /// <summary>
    /// The flange slab and the body on it, less two frame holes, four standoff
    /// holes and the cable slot, all through both.
    /// <code>
    /// V = (bw + 2f)*(bl + 2f)*ft  +  bw*bl*bd
    ///     - (ft + bd) * ( pi/4 * (2*frameHole² + 4*standoffHole²) + slotW*slotL )
    /// </code>
    /// For the stated inputs: 11808 + 21000 - 7 * (pi/4 * (72 + 64) + 120)
    /// = 31968 - 238 pi = 31220.301 mm³.
    /// </summary>
    private static double FPiPlateVolume(ScanBenchPiPlateParams p)
    {
        double fFlangeX = p.BodyWidthMm + (2.0 * p.FlangeWidthMm);
        double fFlangeY = p.BodyLengthMm + (2.0 * p.FlangeWidthMm);
        double fThrough = (double)p.FlangeThicknessMm + p.BodyDepthMm;
        double fFrameHole = p.FrameScrewDiameterMm + (2.0 * p.HoleClearanceMm);
        double fStandoffHole = p.StandoffScrewDiameterMm + (2.0 * p.HoleClearanceMm);

        double fFlange = fFlangeX * fFlangeY * p.FlangeThicknessMm;
        double fBody = (double)p.BodyWidthMm * p.BodyLengthMm * p.BodyDepthMm;
        double fOpenings = (Math.PI / 4.0
            * ((2 * fFrameHole * fFrameHole) + (4 * fStandoffHole * fStandoffHole)))
            + ((double)p.CableSlotWidthMm * p.CableSlotLengthMm);
        return fFlange + fBody - (fThrough * fOpenings);
    }

    /// <summary>
    /// The flange's underside 5904 and edge 616; the ring of its top the body
    /// leaves showing, 1704; the body's sides 1300 and top 4200. That is 13724.
    /// Every opening takes its outline off the underside and the body's top,
    /// and adds its wall through both.
    /// For the stated inputs: 13724 - 2*(34 pi + 120) + 7*(28 pi + 52)
    /// = 13848 + 128 pi = 14250.124 mm².
    /// </summary>
    private static double FPiPlateArea(ScanBenchPiPlateParams p)
    {
        double fBw = p.BodyWidthMm;
        double fBl = p.BodyLengthMm;
        double fFlangeX = fBw + (2.0 * p.FlangeWidthMm);
        double fFlangeY = fBl + (2.0 * p.FlangeWidthMm);
        double fThrough = (double)p.FlangeThicknessMm + p.BodyDepthMm;
        double fFrameHole = p.FrameScrewDiameterMm + (2.0 * p.HoleClearanceMm);
        double fStandoffHole = p.StandoffScrewDiameterMm + (2.0 * p.HoleClearanceMm);

        double fUnderside = fFlangeX * fFlangeY;
        double fFlangeEdge = 2 * (fFlangeX + fFlangeY) * p.FlangeThicknessMm;
        double fFlangeTopRing = (fFlangeX * fFlangeY) - (fBw * fBl);
        double fBodySides = 2 * (fBw + fBl) * p.BodyDepthMm;
        double fBodyTop = fBw * fBl;

        double fOutlines = (Math.PI / 4.0
            * ((2 * fFrameHole * fFrameHole) + (4 * fStandoffHole * fStandoffHole)))
            + ((double)p.CableSlotWidthMm * p.CableSlotLengthMm);
        double fOutlineLengths = (Math.PI * ((2 * fFrameHole) + (4 * fStandoffHole)))
            + (2 * ((double)p.CableSlotWidthMm + p.CableSlotLengthMm));

        return fUnderside + fFlangeEdge + fFlangeTopRing + fBodySides + fBodyTop
            - (2 * fOutlines) + (fThrough * fOutlineLengths);
    }

    // ── measurement ──────────────────────────────────────────────────────────

    private static double FMeasured(Func<Library, Voxels> fnBuild, float fVoxelSizeMm)
    {
        using OdcLibrary oLib = new(fVoxelSizeMm);
        fnBuild(oLib).CalculateProperties(out float fVolume, out BBox3 _);
        return fVolume;
    }

    /// <summary>
    /// The part, its closed forms, and how to build it at a voxel size. The
    /// four share one tolerance argument, so they share one assertion.
    /// </summary>
    private static (string strPart, double fExact, double fArea, Func<float, double> fnMeasured)[] ACases()
    {
        ScanBenchWasherParams oW = OWasher();
        ScanBenchFootParams oF = OFoot();
        ScanBenchCameraPlateParams oC = OCameraPlate();
        ScanBenchPiPlateParams oP = OPiPlate();
        return
        [
            ("washer", FWasherVolume(oW), FWasherArea(oW),
                v => FMeasured(oLib => ScanBenchWasherModel.VoxBuild(oLib, oW, v), v)),
            ("foot", FFootVolume(oF), FFootArea(oF),
                v => FMeasured(oLib => ScanBenchFootModel.VoxBuild(oLib, oF, v), v)),
            ("camera plate", FCameraPlateVolume(oC), FCameraPlateArea(oC),
                v => FMeasured(oLib => ScanBenchCameraPlateModel.VoxBuild(oLib, oC, v), v)),
            ("Pi plate", FPiPlateVolume(oP), FPiPlateArea(oP),
                v => FMeasured(oLib => ScanBenchPiPlateModel.VoxBuild(oLib, oP, v), v)),
        ];
    }

    [Fact]
    public void TheClosedFormsAreWhatTheirDocCommentsSay()
    {
        // The worked figures in the comments above are the reference a reader
        // checks by hand. If the code and a comment part ways, the comment is
        // the one a reviewer believed.
        Assert.Equal(182.0 * Math.PI, FWasherVolume(OWasher()), 6);
        Assert.Equal(234.0 * Math.PI, FWasherArea(OWasher()), 6);
        Assert.Equal(5664.0 - (72.0 * Math.PI), FFootVolume(OFoot()), 6);
        Assert.Equal(3696.0 + (12.0 * Math.PI), FFootArea(OFoot()), 6);
        Assert.Equal(6760.0 - (121.0 * Math.PI), FCameraPlateVolume(OCameraPlate()), 6);
        Assert.Equal(4098.0 + (15.5 * Math.PI), FCameraPlateArea(OCameraPlate()), 6);
        Assert.Equal(31968.0 - (238.0 * Math.PI), FPiPlateVolume(OPiPlate()), 6);
        Assert.Equal(13848.0 + (128.0 * Math.PI), FPiPlateArea(OPiPlate()), 6);

        // And the decimals the comments give.
        Assert.Equal(571.770, FWasherVolume(OWasher()), 3);
        Assert.Equal(5437.805, FFootVolume(OFoot()), 3);
        Assert.Equal(6379.867, FCameraPlateVolume(OCameraPlate()), 3);
        Assert.Equal(31220.301, FPiPlateVolume(OPiPlate()), 3);
    }

    /// <summary>
    /// The comparison at two voxel sizes, 0.5 mm (the floor for these inputs)
    /// and 0.25 mm. Both must sit inside their bound; the ratio of the two
    /// errors is reported and not asserted, for the reason
    /// <see cref="CameraMountVolumeTest"/> records.
    /// </summary>
    [Fact]
    public void VoxelVolumesMatchAnalyticVolumesWithinOneVoxelOfSurfaceAtBothResolutions()
    {
        const float fCoarseMm = 0.5f;
        const float fFineMm = 0.25f;

        foreach ((string strPart, double fExact, double fArea, Func<float, double> fnMeasured) in ACases())
        {
            double fCoarse = fnMeasured(fCoarseMm);
            double fFine = fnMeasured(fFineMm);
            double fErrCoarse = Math.Abs(fCoarse - fExact);
            double fErrFine = Math.Abs(fFine - fExact);

            // Same argument as EnclosureVolumeTest: a signed-distance field
            // places the interface within a band around the true surface, so
            // the worst the representation permits is being wrong by about one
            // voxel of material everywhere on that surface. Scales with two
            // declared inputs, so it is not an epsilon. A ceiling, not a claim
            // about PicoGK's accuracy.
            oOutput.WriteLine(
                $"{strPart}: analytic {fExact:F3} mm³ over {fArea:F1} mm²\n"
                + $"  voxel {fCoarseMm} mm -> {fCoarse:F3} mm³, error {fErrCoarse:F3} mm³ "
                + $"({fErrCoarse / fExact * 100:F3} %), bound {fArea * fCoarseMm:F3} mm³\n"
                + $"  voxel {fFineMm} mm -> {fFine:F3} mm³, error {fErrFine:F3} mm³ "
                + $"({fErrFine / fExact * 100:F3} %), bound {fArea * fFineMm:F3} mm³\n"
                + $"  signed: coarse {fCoarse - fExact:F3}, fine {fFine - fExact:F3}; "
                + $"error ratio coarse/fine {fErrCoarse / Math.Max(fErrFine, 1e-9):F3}");

            Assert.True(
                fErrCoarse <= fArea * fCoarseMm && fErrFine <= fArea * fFineMm,
                $"{strPart}: one of the two resolutions left the one-voxel band: {fErrCoarse:F3} vs "
                + $"{fArea * fCoarseMm:F3} mm³ at {fCoarseMm} mm, {fErrFine:F3} vs "
                + $"{fArea * fFineMm:F3} mm³ at {fFineMm} mm. That is not discretization — it is a "
                + "geometry or measurement defect.");
        }
    }
}
