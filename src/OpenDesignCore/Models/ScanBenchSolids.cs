using System.Numerics;
using PicoGK;

namespace OpenDesignCore.Models;

/// <summary>
/// Solids and gates shared by the scan bench's four printed parts
/// (<see cref="ScanBenchCameraPlateModel"/>, <see cref="ScanBenchPiPlateModel"/>,
/// <see cref="ScanBenchFootModel"/>, <see cref="ScanBenchWasherModel"/>), and by
/// <see cref="ModulePlateModel"/>, which is the same kind of part.
///
/// <para>
/// All four are a bounding solid with holes cut through it, so they share two
/// gates. The envelope gate is the one every model here has. The open-hole gate
/// is there because the envelope cannot see a hole: <c>webcam-stand/0.1</c>
/// measured its notch 4 mm wide of nominal with the envelope gate still
/// passing, and these parts are held by nothing but screws through holes.
/// </para>
/// </summary>
internal static class ScanBenchSolids
{
    /// <summary>
    /// A hole is trusted only when it is at least this many voxels across. The
    /// open-hole probe is half the hole's width, so this leaves the probe four
    /// voxels wide and two voxels clear of the wall on each side.
    /// </summary>
    public const float FMinVoxelsAcrossAHole = 8f;

    /// <summary>How far a cut reaches past the face it opens, mm.</summary>
    public static float FOverMm(float fVoxelSizeMm) => 2 * fVoxelSizeMm + 1.0f;

    public static Voxels VoxBox(Library oLib, Vector3 vecMin, Vector3 vecMax)
        => new(Utils.mshCreateCube(oLib, vecMax - vecMin, (vecMin + vecMax) / 2f));

    /// <summary>
    /// A round bore from one face to the other, for cutting. A lattice beam's
    /// ends are hemispheres, so both ends are pulled past the faces by the
    /// radius plus the overshoot and the caps land in air.
    /// </summary>
    public static Voxels VoxBore(
        Library oLib, Vector3 vecFaceA, Vector3 vecFaceB, float fRadiusMm, float fOverMm)
    {
        Vector3 vecPull = Vector3.Normalize(vecFaceB - vecFaceA) * (fRadiusMm + fOverMm);
        return Voxels.voxLatticeBeam(
            oLib, vecFaceA - vecPull, fRadiusMm, vecFaceB + vecPull, fRadiusMm);
    }

    /// <summary>
    /// A flat-ended disc on the Z axis: a beam clipped to its span, as
    /// <c>sensor-node-enclosure</c> makes its bosses.
    /// </summary>
    public static Voxels VoxDiscZ(Library oLib, float fRadiusMm, float fZ0Mm, float fZ1Mm)
        => VoxDiscZAt(oLib, 0, 0, fRadiusMm, fZ0Mm, fZ1Mm);

    /// <summary>The same disc on a vertical axis through (x, y).</summary>
    public static Voxels VoxDiscZAt(
        Library oLib, float fXMm, float fYMm, float fRadiusMm, float fZ0Mm, float fZ1Mm)
    {
        Voxels voxBeam = Voxels.voxLatticeBeam(
            oLib, new Vector3(fXMm, fYMm, fZ0Mm - fRadiusMm), fRadiusMm,
            new Vector3(fXMm, fYMm, fZ1Mm + fRadiusMm), fRadiusMm);
        return voxBeam.voxBoolIntersect(VoxBox(
            oLib,
            new Vector3(fXMm - fRadiusMm - 1, fYMm - fRadiusMm - 1, fZ0Mm),
            new Vector3(fXMm + fRadiusMm + 1, fYMm + fRadiusMm + 1, fZ1Mm)));
    }

    /// <summary>
    /// Envelope gate: not empty, and the bounding box within two voxels of the
    /// analytic one, matching every other model here.
    /// </summary>
    public static void RequireEnvelope(
        string strModelId, Voxels voxResult,
        float fOuterXMm, float fOuterYMm, float fOuterZMm, float fVoxelSizeMm)
    {
        if (voxResult.bIsEmpty())
            throw new GeometryValidationException($"{strModelId}: result voxel field is empty.");

        Vector3 vecSize = voxResult.oCalculateBoundingBox().vecSize();
        float fTol = 2 * fVoxelSizeMm;

        if (Math.Abs(vecSize.X - fOuterXMm) > fTol
            || Math.Abs(vecSize.Y - fOuterYMm) > fTol
            || Math.Abs(vecSize.Z - fOuterZMm) > fTol)
        {
            throw new GeometryValidationException(
                $"{strModelId}: bounding box {vecSize.X:F2} x {vecSize.Y:F2} x {vecSize.Z:F2} mm "
                + $"deviates from expected {fOuterXMm:F2} x {fOuterYMm:F2} x {fOuterZMm:F2} mm "
                + $"by more than {fTol:F2} mm (2 voxels).");
        }
    }

    /// <summary>
    /// Open-hole gate: a probe half the hole's width, run down the hole's axis
    /// from face to face, must meet no material.
    /// </summary>
    public static void RequireOpenBore(
        string strModelId, Library oLib, Voxels voxResult,
        Vector3 vecFaceA, Vector3 vecFaceB, float fHoleRadiusMm, float fVoxelSizeMm, string strWhat)
    {
        // The probe is the first operand, so whichever way the kernel treats
        // its operands the part itself is left as it was.
        Voxels voxProbe = VoxBore(oLib, vecFaceA, vecFaceB, fHoleRadiusMm / 2f, FOverMm(fVoxelSizeMm));
        RequireNothingIn(strModelId, voxProbe.voxBoolIntersect(voxResult), strWhat);
    }

    /// <summary>The same gate for a rectangular opening: a box half its size, on its centre.</summary>
    public static void RequireOpenBox(
        string strModelId, Library oLib, Voxels voxResult,
        Vector3 vecMin, Vector3 vecMax, string strWhat)
    {
        Voxels voxProbe = VoxBox(oLib, vecMin, vecMax);
        RequireNothingIn(strModelId, voxProbe.voxBoolIntersect(voxResult), strWhat);
    }

    /// <summary>
    /// Presence gate, the open-hole gate's opposite: a box that should lie
    /// inside material must meet some. The envelope cannot see a post that
    /// stands in the wrong place, as long as the plate fills the same box.
    /// </summary>
    public static void RequireMaterialIn(
        string strModelId, Library oLib, Voxels voxResult,
        Vector3 vecMin, Vector3 vecMax, string strWhat)
    {
        if (VoxBox(oLib, vecMin, vecMax).voxBoolIntersect(voxResult).bIsEmpty())
        {
            throw new GeometryValidationException(
                $"{strModelId}: {strWhat} is missing. A probe inside where it should stand met no material.");
        }
    }

    private static void RequireNothingIn(string strModelId, Voxels voxOverlap, string strWhat)
    {
        if (!voxOverlap.bIsEmpty())
        {
            throw new GeometryValidationException(
                $"{strModelId}: {strWhat} is not open. A probe half its width, run through it "
                + "from face to face, met material. A screw or a cable would not pass.");
        }
    }
}
