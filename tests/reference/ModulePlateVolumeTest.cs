using OpenDesignCore.Data;
using OpenDesignCore.Models;
using PicoGK;
using Xunit;
using Xunit.Abstractions;

namespace OpenDesignCore.Tests.Reference;

/// <summary>
/// Reference case: the module plate's voxel volume against its closed-form
/// volume (ADR-0028).
///
/// <para>
/// A plate, round posts and round bores, so the part has an exact volume. The
/// model unions posts onto a box and cuts beams through them; this adds the
/// solids up and takes the bores off as cylinders, in doubles and from the
/// parameters and the board's figures alone. It calls none of the model's own
/// derived figures (bore diameter, outer sizes, post centres), so the two share
/// no arithmetic. See <c>README.md</c> for the entry.
/// </para>
///
/// <para>
/// <b>The inputs are stated test values.</b> The board is not a registry
/// record: 30 by 20 with three holes, round figures chosen for the test that
/// describe no board. The model keeps no default set, because a board's figures
/// are a measurement and the clearance is a printer's fit record.
/// </para>
/// </summary>
public sealed class ModulePlateVolumeTest(ITestOutputHelper oOutput)
{
    /// <summary>
    /// Stated test values. Bore 3 + 2 * 0.5 = 4, wall (8 - 4) / 2 = 2, which
    /// puts the resolution floor at min(0.5, min(3, 5, 2) / 2, 4 / 8) = 0.5 mm.
    /// </summary>
    private static ModulePlateParams OPlate() => new()
    {
        Board = new PcbOutline
        {
            PartId = "electronic/test-board",
            XMm = 30,
            YMm = 20,
            Holes = [new PcbHole(3, 3, 3.2, false), new PcbHole(27, 3, 3.2, false), new PcbHole(3, 17, 3.5, true)],
            Citation = "test:no-repo@0:test-board.brd",
            Url = null,
            Retrieved = null,
            Note = "test values, not a board",
            FileSha256 = "",
            RegistryCommit = "unresolved",
        },
        PlateThicknessMm = 3f,
        MarginMm = 2f,
        PostHeightMm = 5f,
        PostDiameterMm = 8f,
        ScrewDiameterMm = 3f,
        HoleClearanceMm = 0.5f,
    };

    /// <summary>
    /// The closed forms below hold only while no two posts touch and every
    /// post stands wholly on the plate. Checked here from the inputs, so a
    /// later change of test values cannot quietly break the sums.
    /// </summary>
    private static void RequireSeparatePostsOnThePlate(ModulePlateParams p)
    {
        double fR = p.PostDiameterMm / 2.0;
        double fOuterX = p.Board.XMm + (2.0 * p.MarginMm);
        double fOuterY = p.Board.YMm + (2.0 * p.MarginMm);
        foreach (PcbHole h in p.Board.Holes)
        {
            double fX = h.XMm + p.MarginMm, fY = h.YMm + p.MarginMm;
            Assert.True(fX - fR >= 0 && fX + fR <= fOuterX && fY - fR >= 0 && fY + fR <= fOuterY);
            foreach (PcbHole o in p.Board.Holes)
                Assert.True(ReferenceEquals(h, o) || Math.Sqrt(Math.Pow(h.XMm - o.XMm, 2) + Math.Pow(h.YMm - o.YMm, 2)) >= 2 * fR);
        }
    }

    /// <summary>
    /// <code>
    /// V = (X + 2m)(Y + 2m)·t + n·π·R²·h − n·π·r²·(t + h),  R = post/2, r = (screw + 2c)/2
    /// </code>
    /// For the stated inputs, n = 3: 34 · 24 · 3 + 3π · 16 · 5 − 3π · 4 · 8
    /// = 2448 + 240π − 96π = 2448 + 144π = 2900.389 mm³.
    /// </summary>
    private static double FVolume(ModulePlateParams p)
    {
        RequireSeparatePostsOnThePlate(p);
        int n = p.Board.Holes.Count;
        double fR = p.PostDiameterMm / 2.0;
        double fr = (p.ScrewDiameterMm + (2.0 * p.HoleClearanceMm)) / 2.0;
        return ((p.Board.XMm + (2.0 * p.MarginMm)) * (p.Board.YMm + (2.0 * p.MarginMm)) * p.PlateThicknessMm)
            + (n * Math.PI * fR * fR * p.PostHeightMm)
            - (n * Math.PI * fr * fr * ((double)p.PlateThicknessMm + p.PostHeightMm));
    }

    /// <summary>
    /// The underside less the bores' outlines; the top less the posts'
    /// footprints; the plate's four edges; each post's wall and its top ring;
    /// each bore's wall, plate and post together.
    /// For the stated inputs: (816 − 12π) + (816 − 48π) + 348 + 120π + 36π + 96π
    /// = 1980 + 192π = 2583.186 mm².
    /// </summary>
    private static double FArea(ModulePlateParams p)
    {
        RequireSeparatePostsOnThePlate(p);
        int n = p.Board.Holes.Count;
        double fR = p.PostDiameterMm / 2.0;
        double fr = (p.ScrewDiameterMm + (2.0 * p.HoleClearanceMm)) / 2.0;
        double fX = p.Board.XMm + (2.0 * p.MarginMm), fY = p.Board.YMm + (2.0 * p.MarginMm);
        double fUnderside = (fX * fY) - (n * Math.PI * fr * fr);
        double fTop = (fX * fY) - (n * Math.PI * fR * fR);
        double fEdges = 2.0 * (fX + fY) * p.PlateThicknessMm;
        double fPostWalls = n * 2.0 * Math.PI * fR * p.PostHeightMm;
        double fPostTops = n * Math.PI * ((fR * fR) - (fr * fr));
        double fBoreWalls = n * 2.0 * Math.PI * fr * ((double)p.PlateThicknessMm + p.PostHeightMm);
        return fUnderside + fTop + fEdges + fPostWalls + fPostTops + fBoreWalls;
    }

    private static double FMeasured(ModulePlateParams p, float fVoxelSizeMm)
    {
        using OdcLibrary oLib = new(fVoxelSizeMm);
        ModulePlateModel.VoxBuild(oLib, p, fVoxelSizeMm).CalculateProperties(out float fVolume, out BBox3 _);
        return fVolume;
    }

    [Fact]
    public void TheClosedFormsAreWhatTheirDocCommentsSay()
    {
        // The worked figures in the comments above are the reference a reader
        // checks by hand. If the code and a comment part ways, the comment is
        // the one a reviewer believed.
        Assert.Equal(2448.0 + (144.0 * Math.PI), FVolume(OPlate()), 6);
        Assert.Equal(1980.0 + (192.0 * Math.PI), FArea(OPlate()), 6);
        Assert.Equal(2900.389, FVolume(OPlate()), 3);
        Assert.Equal(2583.186, FArea(OPlate()), 3);
    }

    /// <summary>
    /// The comparison at two voxel sizes, 0.5 mm (the floor for these inputs)
    /// and 0.25 mm, with the bound and the reasoning of
    /// <see cref="ScanBenchVolumeTest"/>. The ratio of the two errors is
    /// reported and not asserted, for the reason
    /// <see cref="CameraMountVolumeTest"/> records.
    /// </summary>
    [Fact]
    public void VoxelVolumeMatchesTheAnalyticVolumeWithinOneVoxelOfSurfaceAtBothResolutions()
    {
        const float fCoarseMm = 0.5f;
        const float fFineMm = 0.25f;
        ModulePlateParams p = OPlate();
        Assert.Equal(fCoarseMm, ModulePlateModel.FResolutionFloorMm(p));

        double fExact = FVolume(p);
        double fArea = FArea(p);
        double fCoarse = FMeasured(p, fCoarseMm);
        double fFine = FMeasured(p, fFineMm);
        double fErrCoarse = Math.Abs(fCoarse - fExact);
        double fErrFine = Math.Abs(fFine - fExact);

        oOutput.WriteLine(
            $"module plate: analytic {fExact:F3} mm³ over {fArea:F1} mm²\n"
            + $"  voxel {fCoarseMm} mm -> {fCoarse:F3} mm³, error {fErrCoarse:F3} mm³ "
            + $"({fErrCoarse / fExact * 100:F3} %), bound {fArea * fCoarseMm:F3} mm³\n"
            + $"  voxel {fFineMm} mm -> {fFine:F3} mm³, error {fErrFine:F3} mm³ "
            + $"({fErrFine / fExact * 100:F3} %), bound {fArea * fFineMm:F3} mm³\n"
            + $"  signed: coarse {fCoarse - fExact:F3}, fine {fFine - fExact:F3}; "
            + $"error ratio coarse/fine {fErrCoarse / Math.Max(fErrFine, 1e-9):F3}");

        Assert.True(
            fErrCoarse <= fArea * fCoarseMm && fErrFine <= fArea * fFineMm,
            $"module plate: one of the two resolutions left the one-voxel band: {fErrCoarse:F3} vs "
            + $"{fArea * fCoarseMm:F3} mm³ at {fCoarseMm} mm, {fErrFine:F3} vs "
            + $"{fArea * fFineMm:F3} mm³ at {fFineMm} mm. That is not discretization — it is a "
            + "geometry or measurement defect.");
    }
}
