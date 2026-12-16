using System.Text.Json;
using OpenDesignCore.Verification;
using Xunit;

namespace OpenDesignCore.Tests;

/// <summary>
/// Machine registries on disk, in the shape OpenBuildCore writes them.
///
/// Built as JSON text and read back through the real parser rather than
/// constructed directly, because the thing under test is agreement with
/// another repo's file format. A hand-built record would pass whatever this
/// code happens to expect.
/// </summary>
public static class TestMachines
{
    public static string StrWrite(string strDir, string strJson)
    {
        Directory.CreateDirectory(strDir);
        string strPath = Path.Combine(strDir, "machines.json");
        File.WriteAllText(strPath, strJson);
        return strPath;
    }

    public static string StrAxis(double fResidualPct)
        => $$"""
        {"verified_on":"2026-08-17","residual_pct":{{fResidualPct}},
         "how_measured":"calibration-block/0.2, caliper 0.02 mm"}
        """;

    private const string c_strHead =
        "{\"schema\":\"obc/machines/0.1\",\"machines\":[{\"machine_id\":\"";
    private const string c_strBody =
        "\",\"make\":\"m\",\"model\":\"n\",\"process\":\"fff\","
        + "\"envelope_mm\":{\"x\":220,\"y\":220,\"z\":250},\"materials\":[\"pla\"],"
        + "\"axis_calibration\":";

    private static string StrRegistry(string strId, string strCalibration)
        => c_strHead + strId + c_strBody + strCalibration + "}]}";

    /// <summary>All three axes verified — the only state that permits a proposal.</summary>
    public static MachineCalibration OCalibrated(string strDir, double fWorstPct = 0.04)
        => MachineCalibration.ORead(StrWrite(strDir, StrRegistry("bench",
            "{\"x\":" + StrAxis(fWorstPct)
            + ",\"y\":" + StrAxis(0.01)
            + ",\"z\":" + StrAxis(0.02) + "}")), "bench");

    /// <summary>Nobody has measured this machine. Benji's K2, as of the first real print.</summary>
    public static MachineCalibration OUncalibrated(string strDir)
        => MachineCalibration.ORead(StrWrite(strDir, """
        {"schema":"obc/machines/0.1","machines":[
          {"machine_id":"k2","make":"Creality","model":"K2 Plus","process":"fff",
           "envelope_mm":{"x":350,"y":350,"z":350},"materials":["pla"],
           "axis_calibration":null}]}
        """), "k2");

    /// <summary>One machine, "m", whose axis_calibration is the JSON given.</summary>
    public static MachineCalibration OWith(string strDir, string strCalibration)
        => MachineCalibration.ORead(StrWrite(strDir, StrRegistry("m", strCalibration)), "m");

    /// <summary>X and Z checked, Y skipped — which is where the fault actually was.</summary>
    public static MachineCalibration OPartial(string strDir)
        => MachineCalibration.ORead(StrWrite(strDir, StrRegistry("half",
            "{\"x\":" + StrAxis(0.03) + ",\"z\":" + StrAxis(0.02) + "}")), "half");
}

public sealed class MachineCalibrationTests : IDisposable
{
    private readonly string m_strDir = Path.Combine(
        Path.GetTempPath(), "odc-machinecal-" + Guid.NewGuid().ToString("N")[..8]);

    public void Dispose()
    {
        if (Directory.Exists(m_strDir)) Directory.Delete(m_strDir, recursive: true);
    }

    [Fact]
    public void AnExplicitNullMeansUnknownRatherThanZero()
    {
        MachineCalibration oCal = TestMachines.OUncalibrated(m_strDir);
        Assert.Equal(MachineCalibrationState.Unknown, oCal.State);
        // Null, emphatically not 0.0. A zero residual is a claim that the
        // machine was measured and found perfect; this machine was never
        // measured at all, and collapsing the two is the whole failure mode
        // this type exists to prevent.
        Assert.Null(oCal.WorstResidualPct);
        Assert.Empty(oCal.VerifiedAxes);
    }

    [Fact]
    public void AnAbsentFieldAndAnExplicitNullAgree()
    {
        string strPath = TestMachines.StrWrite(m_strDir, """
        {"schema":"obc/machines/0.1","machines":[
          {"machine_id":"quiet","make":"m","model":"n","process":"fff",
           "envelope_mm":{"x":1,"y":1,"z":1},"materials":["pla"]}]}
        """);
        Assert.Equal(MachineCalibrationState.Unknown,
            MachineCalibration.ORead(strPath, "quiet").State);
    }

    [Fact]
    public void TwoAxesOutOfThreeIsPartialNotVerified()
    {
        // Tempting to call this "mostly calibrated" and let it through. A
        // part is measured on all three axes, and the untested one is exactly
        // where a fault would hide — as it did.
        MachineCalibration oCal = TestMachines.OPartial(m_strDir);
        Assert.Equal(MachineCalibrationState.Partial, oCal.State);
        Assert.Equal(["x", "z"], oCal.VerifiedAxes);
        Assert.Contains("not y", oCal.Reason);
    }

    [Fact]
    public void AllThreeAxesVerifiedReportsTheWorstResidual()
    {
        MachineCalibration oCal = TestMachines.OCalibrated(m_strDir, fWorstPct: 0.06);
        Assert.Equal(MachineCalibrationState.Verified, oCal.State);
        Assert.Equal(["x", "y", "z"], oCal.VerifiedAxes);
        // Worst, not mean: a good X does not excuse a bad Y.
        Assert.Equal(0.06, oCal.WorstResidualPct!.Value, tolerance: 1e-9);
    }

    [Fact]
    public void ANegativeResidualCountsByMagnitude()
    {
        string strPath = TestMachines.StrWrite(m_strDir, """
        {"schema":"obc/machines/0.1","machines":[
          {"machine_id":"neg","make":"m","model":"n","process":"fff",
           "envelope_mm":{"x":1,"y":1,"z":1},"materials":["pla"],
           "axis_calibration":{
             "x":{"verified_on":"2026-08-17","residual_pct":-0.4,"how_measured":"caliper"},
             "y":{"verified_on":"2026-08-17","residual_pct":0.1,"how_measured":"caliper"},
             "z":{"verified_on":"2026-08-17","residual_pct":0.1,"how_measured":"caliper"}}}]}
        """);
        // An axis 0.4 % short is as wrong as one 0.4 % long. Signed
        // comparison would have called this the best axis of the three.
        Assert.Equal(0.4, MachineCalibration.ORead(strPath, "neg").WorstResidualPct!.Value,
            tolerance: 1e-9);
    }

    [Fact]
    public void AMissingRegistryIsAnErrorNotAnUnknownMachine()
    {
        // Answering "uncalibrated" to a wrong path would disguise a typo as a
        // finding, and the finding would be the one that blocks the user.
        MachineCalibrationException oEx = Assert.Throws<MachineCalibrationException>(
            () => MachineCalibration.ORead(Path.Combine(m_strDir, "nope.json"), "k2"));
        Assert.Contains("No machine registry", oEx.Message);
    }

    [Fact]
    public void AnUnknownMachineIdListsTheOnesThatExist()
    {
        TestMachines.OUncalibrated(m_strDir);
        MachineCalibrationException oEx = Assert.Throws<MachineCalibrationException>(
            () => MachineCalibration.ORead(Path.Combine(m_strDir, "machines.json"), "k3"));
        Assert.Contains("Known: k2", oEx.Message);
    }

    [Fact]
    public void ACalibrationClaimWithNoReadableResidualIsRefused()
    {
        // OpenBuildCore's validator refuses this shape, so it should never
        // arrive. If it does, the registry was hand-edited past the
        // validator, and guessing would be worse than stopping.
        string strPath = TestMachines.StrWrite(m_strDir, """
        {"schema":"obc/machines/0.1","machines":[
          {"machine_id":"bad","make":"m","model":"n","process":"fff",
           "envelope_mm":{"x":1,"y":1,"z":1},"materials":["pla"],
           "axis_calibration":{"x":{"verified_on":"2026-08-17","how_measured":"caliper"}}}]}
        """);
        MachineCalibrationException oEx = Assert.Throws<MachineCalibrationException>(
            () => MachineCalibration.ORead(strPath, "bad"));
        Assert.Contains("no readable residual_pct", oEx.Message);
    }

    /// <summary>
    /// The shape version 1 of OpenBuildCore's machine record gives skew (its
    /// ADR-0011): one entry per measured plane, beside the axes.
    /// </summary>
    private static string StrSkew(string strAngleDeg)
        => "{\"xy\":{\"measured_on\":\"2026-08-25\",\"angle_deg\":" + strAngleDeg
           + ",\"how_measured\":\"diagonals of a printed square\","
           + "\"correction\":{\"firmware_profile\":\"k2_skew\",\"how_applied\":\"loaded at start\"}}}";

    private static readonly string s_strThreeAxes =
        "\"x\":" + TestMachines.StrAxis(0.06)
        + ",\"y\":" + TestMachines.StrAxis(-0.02)
        + ",\"z\":" + TestMachines.StrAxis(0.01);

    [Theory]
    [InlineData("0.34")]
    [InlineData("45")]
    public void ASkewRecordBesideTheAxesChangesNothing(string strAngleDeg)
    {
        // Version 1 of the machine record keeps a fourth key, skew, beside
        // x, y and z. It is not an axis and has no residual_pct, and the
        // reader that walked every key stopped on it: the one real printer's
        // record could not be read at all.
        MachineCalibration oWithout = TestMachines.OWith(m_strDir, "{" + s_strThreeAxes + "}");
        MachineCalibration oAfter = TestMachines.OWith(m_strDir,
            "{" + s_strThreeAxes + ",\"skew\":" + StrSkew(strAngleDeg) + "}");
        MachineCalibration oBefore = TestMachines.OWith(m_strDir,
            "{\"skew\":" + StrSkew(strAngleDeg) + "," + s_strThreeAxes + "}");

        Assert.Equal(MachineCalibrationState.Verified, oWithout.State);
        foreach (MachineCalibration oWith in new[] { oAfter, oBefore })
        {
            Assert.Equal(oWithout.State, oWith.State);
            Assert.Equal(["x", "y", "z"], oWith.VerifiedAxes);
            Assert.Equal(0.06, oWith.WorstResidualPct!.Value, tolerance: 1e-9);
            Assert.Equal(oWithout.WorstResidualPct, oWith.WorstResidualPct);
            // The angle is not read: 45 degrees says what 0.34 says.
            Assert.Equal(oWithout.Reason, oWith.Reason);
        }
    }

    [Fact]
    public void ASkewRecordAloneIsNotACalibratedAxis()
    {
        // Somebody measured the angle between two axes. Nobody checked how
        // far a millimetre is along any of them, which is the only thing
        // this type answers.
        MachineCalibration oCal = TestMachines.OWith(m_strDir, "{\"skew\":" + StrSkew("0.34") + "}");
        Assert.Equal(MachineCalibrationState.Unknown, oCal.State);
        Assert.Empty(oCal.VerifiedAxes);
        Assert.Null(oCal.WorstResidualPct);
        Assert.Contains("none of x, y, z", oCal.Reason);
    }

    [Fact]
    public void ASkewRecordDoesNotStandInForAMissingAxis()
    {
        // Three keys, two axes. Counting keys would call this complete.
        MachineCalibration oCal = TestMachines.OWith(m_strDir,
            "{\"x\":" + TestMachines.StrAxis(0.03) + ",\"y\":" + TestMachines.StrAxis(0.05)
            + ",\"skew\":" + StrSkew("0.34") + "}");
        Assert.Equal(MachineCalibrationState.Partial, oCal.State);
        Assert.Equal(["x", "y"], oCal.VerifiedAxes);
        Assert.Equal(0.05, oCal.WorstResidualPct!.Value, tolerance: 1e-9);
        Assert.Contains("not z", oCal.Reason);
    }

    [Theory]
    [InlineData("e")]
    [InlineData("X")]
    [InlineData("Skew")]
    [InlineData("xy")]
    public void AKeyThatIsNeitherAnAxisNorSkewIsRefusedByName(string strKey)
    {
        // Both of OpenBuildCore's schemas close this object, so a key outside
        // x, y, z and skew is a registry edited past the validator or a later
        // version of the record. Each of these carries a complete axis record,
        // so the reader that walked every key took it for a verified axis
        // ("X" as a second x).
        MachineCalibrationException oEx = Assert.Throws<MachineCalibrationException>(
            () => TestMachines.OWith(m_strDir,
                "{" + s_strThreeAxes + ",\"" + strKey + "\":" + TestMachines.StrAxis(0.01) + "}"));
        Assert.Contains($"key '{strKey}'", oEx.Message);
        Assert.Contains("x, y, z and skew", oEx.Message);

        // Alone, too: it is not passed over on the way to "nothing verified".
        Assert.Throws<MachineCalibrationException>(
            () => TestMachines.OWith(m_strDir, "{\"" + strKey + "\":" + TestMachines.StrAxis(0.01) + "}"));
    }

    [Fact]
    public void TheMachineRecordsOpenBuildCoreShipsAreRead()
    {
        // The three machines of OpenBuildCore's example/machines.json at
        // 8bbbb8a, with the calibration records as they are there and the
        // long texts left out: two version 1 records and one version 0, in
        // one file. The test below reads the real file, but only where the
        // sibling checkout exists, and it did not exist where this broke.
        string strPath = TestMachines.StrWrite(m_strDir, """
        {"schema_version":0,"machines":[
          {"schema_version":1,"machine_id":"k2-plus",
           "axis_calibration":{
             "x":{"verified_on":"2026-08-24","residual_pct":0,"how_measured":"left out","rotation_distance":null},
             "y":{"verified_on":"2026-08-24","residual_pct":0,"how_measured":"left out","rotation_distance":null},
             "z":{"verified_on":"2026-08-25","residual_pct":0,"how_measured":"left out","rotation_distance":null},
             "skew":{"xy":{"measured_on":"2026-08-25","angle_deg":0.34,"how_measured":"left out",
                           "correction":{"firmware_profile":"k2_skew","how_applied":"left out"}}}}},
          {"schema_version":0,"machine_id":"example-bench-fdm",
           "axis_calibration":{
             "x":{"verified_on":"2026-08-15","residual_pct":0.04,"how_measured":"left out","rotation_distance":40.012},
             "y":{"verified_on":"2026-08-15","residual_pct":-0.03,"how_measured":"left out","rotation_distance":39.988},
             "z":{"verified_on":"2026-08-15","residual_pct":0.02,"how_measured":"left out"}}},
          {"schema_version":1,"machine_id":"example-small-fdm","axis_calibration":null}]}
        """);

        MachineCalibration oK2 = MachineCalibration.ORead(strPath, "k2-plus");
        Assert.Equal(MachineCalibrationState.Verified, oK2.State);
        Assert.Equal(["x", "y", "z"], oK2.VerifiedAxes);
        // The record says 0 on each axis. That is a measurement's result,
        // read as one; it is not the null of a machine nobody measured.
        Assert.Equal(0.0, oK2.WorstResidualPct!.Value, tolerance: 1e-12);

        MachineCalibration oBench = MachineCalibration.ORead(strPath, "example-bench-fdm");
        Assert.Equal(MachineCalibrationState.Verified, oBench.State);
        Assert.Equal(0.04, oBench.WorstResidualPct!.Value, tolerance: 1e-9);

        MachineCalibration oSmall = MachineCalibration.ORead(strPath, "example-small-fdm");
        Assert.Equal(MachineCalibrationState.Unknown, oSmall.State);
        Assert.Null(oSmall.WorstResidualPct);
    }

    [Fact]
    public void TheShippedOpenBuildCoreRegistryStillParses()
    {
        // Cross-repo agreement is the only thing this type is for, so it is
        // read against the real neighbouring file rather than fixtures alone.
        // Skipped rather than failed when the sibling checkout is absent:
        // CI for this repo does not clone it.
        string strPath = Path.Combine(
            AppContext.BaseDirectory, "..", "..", "..", "..", "..", "..",
            "OpenBuildCore", "example", "machines.json");
        if (!File.Exists(strPath)) return;

        using JsonDocument oDoc = JsonDocument.Parse(File.ReadAllBytes(strPath));
        foreach (JsonElement oMachine in oDoc.RootElement.GetProperty("machines").EnumerateArray())
        {
            string strId = oMachine.GetProperty("machine_id").GetString()!;
            MachineCalibration oCal = MachineCalibration.ORead(strPath, strId);
            Assert.Equal(strId, oCal.MachineId);
            Assert.NotEmpty(oCal.Reason);
        }
    }
}
