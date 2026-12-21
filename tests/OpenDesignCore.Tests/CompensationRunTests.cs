using System.Numerics;
using System.Text.Json;
using OpenDesignCore.Data;
using OpenDesignCore.Provenance;
using OpenDesignCore.Runs;
using OpenDesignCore.Verification;
using PicoGK;
using Xunit;

namespace OpenDesignCore.Tests;

/// <summary>
/// The refusals are the feature. A compensation that is emitted whenever a
/// number exists would launder instrument noise and axis disagreement into a
/// slicer setting, where it would look like a measurement.
///
/// Each test drives a real `compare` run first, so the record being read is
/// one the system actually wrote rather than a fixture that could drift.
/// </summary>
public sealed class CompensationRunTests : IDisposable
{
    private readonly string _strTempDir =
        Directory.CreateTempSubdirectory("odc-compensate-tests").FullName;

    public void Dispose() => Directory.Delete(_strTempDir, recursive: true);

    private string StrArtifacts => Path.Combine(_strTempDir, "artifacts");
    private string StrLedger => Path.Combine(_strTempDir, "ledger.db");

    /// <summary>A comparison of a 20x30x10 box against a scaled copy.</summary>
    private string StrCompare(float fScaleX, float fScaleY, float fScaleZ, float fAccuracyMm)
    {
        string strDesign = Path.Combine(_strTempDir, $"d-{fScaleX}-{fScaleY}-{fScaleZ}.stl");
        string strScan = Path.Combine(_strTempDir, $"s-{fScaleX}-{fScaleY}-{fScaleZ}.stl");
        using (OdcLibrary oLib = new(0.2f))
        {
            Mesh mshDesign = Utils.mshCreateCube(oLib, new Vector3(20, 30, 10), Vector3.Zero);
            mshDesign.SaveToStlFile(strDesign, Mesh.EStlUnit.MM);
            mshDesign.mshCreateTransformed(Matrix4x4.CreateScale(fScaleX, fScaleY, fScaleZ))
                .SaveToStlFile(strScan, Mesh.EStlUnit.MM);
        }

        return CompareRun.Execute(
            strDesign, strScan, Mesh.EStlUnit.MM, 0.2f,
            StrArtifacts, StrLedger, "test-commit", "pla",
            OpenDesignCore.Import.EScanOrigin.MetrologyScan, null,
            fAccuracyMm).ReportSha256;
    }

    private CompensationRunResult OCompensate(string strComparison, double fMaxSpreadPct)
        => CompensationRun.Execute(
            StrArtifacts, StrLedger, strComparison, fMaxSpreadPct, "test-commit");

    [Fact]
    public void UniformShrinkageAboveScannerAccuracy_IsProposed()
    {
        // 0.7% on a 30 mm edge is 210 microns — far above a 0.05 mm scanner.
        string strComparison = StrCompare(0.993f, 0.993f, 0.993f, fAccuracyMm: 0.05f);
        CompensationRunResult oResult = OCompensate(strComparison, fMaxSpreadPct: 0.2);

        Assert.Equal(ECompensationVerdict.Proposed, oResult.Proposal.Verdict);
        Assert.True(oResult.Proposal.Actionable);
        // The pair handed on is the design and the scan, not a derived setting:
        // the arithmetic belongs to AdvancedStudio's calculators.
        Assert.True(oResult.Proposal.MeasuredXyMm < oResult.Proposal.NominalXyMm);
    }

    [Fact]
    public void DeviationInsideScannerAccuracy_IsRefusedAsNoise()
    {
        // 0.01% of 30 mm is 3 microns. A scanner good to 0.05 mm cannot see it,
        // so a compensation from it would be compensating for the instrument.
        string strComparison = StrCompare(0.9999f, 0.9999f, 0.9999f, fAccuracyMm: 0.05f);
        CompensationRunResult oResult = OCompensate(strComparison, fMaxSpreadPct: 0.2);

        Assert.Equal(ECompensationVerdict.WithinScannerNoise, oResult.Proposal.Verdict);
        Assert.False(oResult.Proposal.Actionable);
        Assert.Contains("compensating for the", oResult.Proposal.Reason);
    }

    [Fact]
    public void UndeclaredScannerAccuracy_IsRefusedAsUnknown()
    {
        // Unknown, never "small enough to ignore" — the same rule as units.
        string strComparison = StrCompare(0.993f, 0.993f, 0.993f, fAccuracyMm: 0f);
        CompensationRunResult oResult = OCompensate(strComparison, fMaxSpreadPct: 0.2);

        Assert.Equal(ECompensationVerdict.AccuracyUndeclared, oResult.Proposal.Verdict);
        Assert.Contains("--scan-accuracy-mm", oResult.Proposal.Reason);
    }

    [Fact]
    public void AxesThatDisagree_AreRefusedRatherThanAveraged()
    {
        // X shrank 0.5% (0.10 mm, 2x the accuracy) and Y 1.5% (0.45 mm, 9x).
        // BOTH are real measurements — the fixture originally used 0.2% on a
        // 20 mm edge, which is 0.04 mm against a 0.05 mm instrument, so the
        // test was demonstrating disagreement with an axis that had not
        // actually been measured. The same flaw the real print exposed in the
        // code, sitting in the test data.
        string strComparison = StrCompare(0.995f, 0.985f, 0.995f, fAccuracyMm: 0.05f);
        CompensationRunResult oResult = OCompensate(strComparison, fMaxSpreadPct: 0.2);

        Assert.Equal(ECompensationVerdict.AxesDisagree, oResult.Proposal.Verdict);
        Assert.True(oResult.Proposal.AxisSpreadPct > 0.9);
        Assert.Contains("wrong on both axes", oResult.Proposal.Reason);
    }

    [Fact]
    public void TheSpreadLimitIsTheCallersToDeclare()
    {
        // The same measurement, judged against two different declared limits.
        // A tolerance that decided this itself would be a hidden constant.
        // Both axes deliberately well clear of the instrument floor, so the
        // verdict turns on the declared limit and nothing else.
        string strComparison = StrCompare(0.995f, 0.985f, 0.995f, fAccuracyMm: 0.05f);

        Assert.Equal(ECompensationVerdict.AxesDisagree,
            OCompensate(strComparison, fMaxSpreadPct: 0.2).Proposal.Verdict);
        Assert.Equal(ECompensationVerdict.Proposed,
            OCompensate(strComparison, fMaxSpreadPct: 5.0).Proposal.Verdict);
    }

    /// <summary>
    /// Found on the first real print, not by reasoning about it.
    ///
    /// Benji measured 19.95 × 29.98 × 15.06 against a 20 × 30 × 15 block with
    /// 0.02 mm calipers. X was off by 0.050 mm — two and a half times the
    /// instrument accuracy, real. Y was off by 0.020 mm — exactly the
    /// accuracy, indistinguishable from zero. The tool averaged them and
    /// proposed a compensation.
    ///
    /// `WithinScanAccuracy` only ever tested the LARGEST deviation, so it
    /// passed as soon as one axis was real. Averaging a reading with a
    /// non-reading produces a number describing neither.
    /// </summary>
    [Fact]
    public void AnAxisInsideInstrumentAccuracyIsNotAveragedIn()
    {
        // 19.95 / 20 and 29.98 / 30, the real reading.
        string strComparison = StrCompare(0.9975f, 0.99933f, 1.004f, fAccuracyMm: 0.02f);
        CompensationRunResult oResult = OCompensate(strComparison, fMaxSpreadPct: 5.0);

        Assert.Equal(ECompensationVerdict.AxisNotSignificant, oResult.Proposal.Verdict);
        Assert.False(oResult.Proposal.Actionable);
        Assert.Contains("no measured deviation at all", oResult.Proposal.Reason);
        Assert.Contains("print a larger block", oResult.Proposal.Reason);
    }

    [Fact]
    public void ASlackSpreadLimitCannotRescueANonSignificantAxis()
    {
        // The refusal must not be defeatable by widening the threshold: the
        // problem is the measurement, not the tolerance.
        string strComparison = StrCompare(0.9975f, 0.99933f, 1.004f, fAccuracyMm: 0.02f);
        foreach (double fLimit in new[] { 0.05, 0.15, 0.25, 10.0 })
        {
            Assert.Equal(ECompensationVerdict.AxisNotSignificant,
                OCompensate(strComparison, fLimit).Proposal.Verdict);
        }
    }

    [Fact]
    public void BothAxesRealAndAgreeing_StillProposes()
    {
        // The significance check must not swallow the case it was built
        // around: both axes well clear of the noise floor, and agreeing.
        string strComparison = StrCompare(0.993f, 0.993f, 0.993f, fAccuracyMm: 0.02f);
        Assert.Equal(ECompensationVerdict.Proposed,
            OCompensate(strComparison, fMaxSpreadPct: 0.2).Proposal.Verdict);
    }

    /// <summary>
    /// Benji's second print, run deliberately before calibrating the machine
    /// to prove the platform needed this: PLA, X −0.25% (textbook), Z +0.10%
    /// (clean), Y +0.83% (growing).
    ///
    /// A cooling polymer cannot make a part larger than its design, and no
    /// material or flow effect moves the two in-plane axes in opposite
    /// directions. So this is geometry, and the axis that grew is the suspect.
    /// </summary>
    [Fact]
    public void OppositeSignedInPlaneAxesAreDiagnosedAsAMachineFault()
    {
        // 39.9/40 and 60.5/60 — one shrinking, one growing.
        string strComparison = StrCompare(0.9975f, 1.00833f, 1.001f, fAccuracyMm: 0.02f);
        CompensationRunResult oResult = OCompensate(strComparison, fMaxSpreadPct: 0.15);

        Assert.Equal(ECompensationVerdict.MachineScaleError, oResult.Proposal.Verdict);
        Assert.False(oResult.Proposal.Actionable);
        Assert.Contains("opposite directions", oResult.Proposal.Reason);
        Assert.Contains(" Y ", oResult.Proposal.Reason);
        Assert.Contains("rotation_distance", oResult.Proposal.Reason);
    }

    [Fact]
    public void AMachineFaultIsNeverProposedToAProfile()
    {
        string strComparison = StrCompare(0.9975f, 1.00833f, 1.001f, fAccuracyMm: 0.02f);
        CompensationRunResult oResult = OCompensate(strComparison, fMaxSpreadPct: 0.15);

        CompensationException oEx = Assert.Throws<CompensationException>(
            () => CompensationRun.StrPropose(
                oResult, "http://127.0.0.1:1", "pla", TestMachines.OCalibrated(StrArtifacts)));
        Assert.Contains("MachineScaleError", oEx.Message);
    }

    [Fact]
    public void BothAxesShrinkingUnevenlyIsStillJustAxesDisagree()
    {
        // Same sign, different magnitude. That has several possible causes,
        // and naming an axis would send someone to adjust a belt that was
        // never the problem.
        string strComparison = StrCompare(0.995f, 0.985f, 0.995f, fAccuracyMm: 0.05f);
        Assert.Equal(ECompensationVerdict.AxesDisagree,
            OCompensate(strComparison, fMaxSpreadPct: 0.2).Proposal.Verdict);
    }

    [Fact]
    public void ASignFlipInsideInstrumentNoiseIsNotAMachineFault()
    {
        // An axis sitting a micron either side of nominal has a sign, and it
        // means nothing. Diagnosing a belt problem from instrument noise
        // would be worse than saying nothing.
        string strComparison = StrCompare(0.99995f, 1.00005f, 1.0f, fAccuracyMm: 0.05f);
        Assert.NotEqual(ECompensationVerdict.MachineScaleError,
            OCompensate(strComparison, fMaxSpreadPct: 0.001).Proposal.Verdict);
    }

    [Fact]
    public void AMissingOrZeroSpreadLimit_IsRefused()
    {
        string strComparison = StrCompare(0.993f, 0.993f, 0.993f, fAccuracyMm: 0.05f);
        ArgumentException oEx = Assert.Throws<ArgumentException>(
            () => OCompensate(strComparison, fMaxSpreadPct: 0));
        Assert.Contains("no defensible default", oEx.Message);
    }

    [Fact]
    public void ZIsReportedButNeverFoldedIntoTheXyFigure()
    {
        // Z shrank five times as much as X and Y. If Z leaked into the XY
        // figure it would drag the pair; it must not, because Orca's
        // Shrinkage (XY) does not apply to Z at all.
        string strComparison = StrCompare(0.997f, 0.997f, 0.985f, fAccuracyMm: 0.05f);
        CompensationRunResult oResult = OCompensate(strComparison, fMaxSpreadPct: 0.2);

        Assert.Equal(ECompensationVerdict.Proposed, oResult.Proposal.Verdict);
        Assert.NotNull(oResult.Proposal.ZDeviationPct);
        Assert.True(oResult.Proposal.ZDeviationPct < -1.0, "z should show its own large shrink");

        // The XY pair is the mean of x and y only: 20 and 30 nominal -> 25.
        Assert.Equal(25.0, oResult.Proposal.NominalXyMm, tolerance: 0.01);
    }

    [Fact]
    public void TheRecordIsHashChainedToTheComparisonItRead()
    {
        string strComparison = StrCompare(0.993f, 0.993f, 0.993f, fAccuracyMm: 0.05f);
        CompensationRunResult oResult = OCompensate(strComparison, fMaxSpreadPct: 0.2);

        string strRecord = File.ReadAllText(ArtifactStore.StrPathFor(
            StrArtifacts, oResult.RecordSha256, ".compensation.json"));
        Assert.Contains($"\"comparison_sha256\":\"{strComparison}\"", strRecord);
        Assert.Contains("\"max_axis_spread_pct\":\"0.200\"", strRecord);
        // Caveats travel with the numbers, not in documentation nobody opens.
        Assert.Contains("does not compute the slicer setting", strRecord);
    }

    [Fact]
    public void ARefusalIsRecordedAndDoesNotCountAsAPass()
    {
        string strComparison = StrCompare(0.9999f, 0.9999f, 0.9999f, fAccuracyMm: 0.05f);
        CompensationRunResult oResult = OCompensate(strComparison, fMaxSpreadPct: 0.2);

        using Ledger oLedger = new(StrLedger);
        RunRecord oRun = oLedger.ARuns().Single(r => r.Model == CompensationRun.StrModelId);
        Assert.False(oRun.Passed, "no proposal was produced, so nothing passed");
        Assert.Equal(oResult.RecordSha256, oRun.ArtifactSha256);

        using JsonDocument oDoc = JsonDocument.Parse(File.ReadAllBytes(
            ArtifactStore.StrPathFor(StrArtifacts, oResult.RecordSha256, ".compensation.json")));
        Assert.False(oDoc.RootElement.GetProperty("actionable").GetBoolean());
    }

    [Fact]
    public void ARefusalIsNeverProposedToTheStudio()
    {
        // The gate that matters for the seam: a refusal must not become a
        // profile change. A studio that received one would store a
        // compensation this engine had just declined to make.
        string strComparison = StrCompare(0.9999f, 0.9999f, 0.9999f, fAccuracyMm: 0.05f);
        CompensationRunResult oResult = OCompensate(strComparison, fMaxSpreadPct: 0.2);

        CompensationException oEx = Assert.Throws<CompensationException>(
            () => CompensationRun.StrPropose(
                oResult, "http://127.0.0.1:1", "petg", TestMachines.OCalibrated(StrArtifacts)));
        Assert.Contains("Refusing to propose", oEx.Message);
        Assert.Contains("WithinScannerNoise", oEx.Message);
    }

    [Fact]
    public void AnUnreachableStudioFailsLoudlyAndSaysTheRecordSurvived()
    {
        string strComparison = StrCompare(0.993f, 0.993f, 0.993f, fAccuracyMm: 0.05f);
        CompensationRunResult oResult = OCompensate(strComparison, fMaxSpreadPct: 0.2);

        // Profile key matches the fixture's material, so the material gate
        // passes and the failure is the one under test. It fires first by
        // design: there is no point reaching for a printer to file a number
        // under the wrong material.
        CompensationException oEx = Assert.Throws<CompensationException>(
            () => CompensationRun.StrPropose(
                oResult, "http://127.0.0.1:1", "pla", TestMachines.OCalibrated(StrArtifacts)));
        Assert.Contains("unreachable", oEx.Message);
        Assert.Contains("record is written", oEx.Message);
    }

    /// <summary>
    /// The command line passes <c>--studio</c> on as typed. HttpClient refuses
    /// an address it cannot use with an exception the unreachable catch does
    /// not see, so the address is read before the client is made, and the
    /// refusal says the record stands, as the unreachable one does.
    /// </summary>
    [Theory]
    [InlineData("localhost:8770")]
    [InlineData("ftp://localhost:8770")]
    [InlineData("studio.lan")]
    public void AStudioAddressThatIsNotHttpIsRefusedAndSaysTheRecordSurvived(string strStudioUrl)
    {
        string strComparison = StrCompare(0.993f, 0.993f, 0.993f, fAccuracyMm: 0.05f);
        CompensationRunResult oResult = OCompensate(strComparison, fMaxSpreadPct: 0.2);

        CompensationException oEx = Assert.Throws<CompensationException>(
            () => CompensationRun.StrPropose(
                oResult, strStudioUrl, "pla", TestMachines.OCalibrated(StrArtifacts)));
        Assert.Equal(
            $"The studio address '{strStudioUrl}' is not an absolute http or https address. "
            + "The compensation record is written; only the proposal did not reach the studio.",
            oEx.Message);
        Assert.True(File.Exists(ArtifactStore.StrPathFor(
            StrArtifacts, oResult.RecordSha256, ".compensation.json")));
    }

    /// <summary>
    /// The address is read after the three gates, so a proposal they refuse
    /// is refused for that reason whatever the address. Moving the address
    /// check above them is meant to break this test.
    /// </summary>
    [Fact]
    public void TheGatesRefuseForTheirOwnReasonBeforeTheAddressIsRead()
    {
        const string strBad = "localhost:8770";
        string strProposed = StrCompare(0.993f, 0.993f, 0.993f, fAccuracyMm: 0.05f);
        CompensationRunResult oProposed = OCompensate(strProposed, fMaxSpreadPct: 0.2);
        string strNoise = StrCompare(0.9999f, 0.9999f, 0.9999f, fAccuracyMm: 0.05f);
        CompensationRunResult oNoise = OCompensate(strNoise, fMaxSpreadPct: 0.2);

        CompensationException oVerdict = Assert.Throws<CompensationException>(
            () => CompensationRun.StrPropose(oNoise, strBad, "pla", TestMachines.OCalibrated(StrArtifacts)));
        Assert.Contains("WithinScannerNoise", oVerdict.Message);

        CompensationException oMachine = Assert.Throws<CompensationException>(
            () => CompensationRun.StrPropose(oProposed, strBad, "pla", TestMachines.OUncalibrated(StrArtifacts)));
        Assert.Contains("Calibrate the axes", oMachine.Message);

        CompensationException oMaterial = Assert.Throws<CompensationException>(
            () => CompensationRun.StrPropose(oProposed, strBad, "petg", TestMachines.OCalibrated(StrArtifacts)));
        Assert.Contains("measured in 'pla'", oMaterial.Message);

        foreach (CompensationException oEx in new[] { oVerdict, oMachine, oMaterial })
            Assert.DoesNotContain("studio address", oEx.Message);
    }

    [Fact]
    public void AnUncalibratedMachineBlocksTheProposalButNotTheMeasurement()
    {
        // The whole shape of the gate in one test. Benji deliberately printed
        // the first calibration block on an unverified K2 to prove this case
        // needed handling: the machine's Y axis was 0.83 % short, and averaged
        // into an XY figure it would have been stored as a property of PLA.
        string strComparison = StrCompare(0.993f, 0.993f, 0.993f, fAccuracyMm: 0.05f);
        CompensationRunResult oResult = OCompensate(strComparison, fMaxSpreadPct: 0.2);

        // Measuring succeeded. It must: measuring is how you find out.
        Assert.Equal(ECompensationVerdict.Proposed, oResult.Proposal.Verdict);
        Assert.True(File.Exists(ArtifactStore.StrPathFor(
            StrArtifacts, oResult.RecordSha256, ".compensation.json")));

        CompensationException oEx = Assert.Throws<CompensationException>(
            () => CompensationRun.StrPropose(
                oResult, "http://127.0.0.1:1", "pla", TestMachines.OUncalibrated(StrArtifacts)));
        Assert.Contains("no recorded axis calibration", oEx.Message);
        Assert.Contains("Calibrate the axes", oEx.Message);
    }

    [Fact]
    public void APartiallyCalibratedMachineIsRefusedTooAndSaysWhichAxis()
    {
        string strComparison = StrCompare(0.993f, 0.993f, 0.993f, fAccuracyMm: 0.05f);
        CompensationRunResult oResult = OCompensate(strComparison, fMaxSpreadPct: 0.2);

        CompensationException oEx = Assert.Throws<CompensationException>(
            () => CompensationRun.StrPropose(
                oResult, "http://127.0.0.1:1", "pla", TestMachines.OPartial(StrArtifacts)));
        Assert.Contains("not y", oEx.Message);
    }

    [Fact]
    public void TheCalibrationGateFiresBeforeTheStudioIsContacted()
    {
        // Ordering is load-bearing. If the network attempt came first, an
        // uncalibrated machine on a working studio would reach the dashboard
        // and be approved by a human who cannot see the axes. The studio
        // address here is a closed port; the calibration refusal is what must
        // come back, not "unreachable".
        string strComparison = StrCompare(0.993f, 0.993f, 0.993f, fAccuracyMm: 0.05f);
        CompensationRunResult oResult = OCompensate(strComparison, fMaxSpreadPct: 0.2);

        CompensationException oEx = Assert.Throws<CompensationException>(
            () => CompensationRun.StrPropose(
                oResult, "http://127.0.0.1:1", "pla", TestMachines.OUncalibrated(StrArtifacts)));
        Assert.DoesNotContain("unreachable", oEx.Message);
    }

    /// <summary>
    /// AdvancedStudio ADR-0004: a shrinkage is refused unless it was measured
    /// at the profile's calibrated flow, and the studio can only check a flow
    /// it is told. The figure comes from the G-code the part was printed from.
    /// </summary>
    [Fact]
    public void TheFlowFromTheGcodeTravelsAsPrintedFlowRatio()
    {
        string strComparison = StrCompare(0.993f, 0.993f, 0.993f, fAccuracyMm: 0.05f);
        CompensationRunResult oResult = OCompensate(strComparison, fMaxSpreadPct: 0.2);

        string strGcode = Path.Combine(_strTempDir, "part.gcode");
        File.WriteAllLines(strGcode,
        [
            "; HEADER_BLOCK_START", "; HEADER_BLOCK_END", "G28", "G1 X10 Y10 E1",
            "; CONFIG_BLOCK_START",
            "; bottom_solid_infill_flow_ratio = 1",
            "; filament_flow_ratio = 0.95",
            "; first_layer_flow_ratio = 1",
            "; CONFIG_BLOCK_END",
        ]);
        double fFlow = GcodeFlowRatio.FRead(strGcode);

        using StudioHandoffTests.StudioStub oStub = new(
            """{"confirmation_id":"cfm123","action":"profile_update"}""", 200);
        string strConfirmation = CompensationRun.StrPropose(
            oResult, oStub.StrUrl, "pla", TestMachines.OCalibrated(StrArtifacts), fFlow);

        Assert.Equal("cfm123", strConfirmation);
        string strRequest = Assert.Single(oStub.ARequests, r => r.StartsWith("POST /api/propose", StringComparison.Ordinal));
        using JsonDocument oDoc = JsonDocument.Parse(strRequest[(strRequest.IndexOf('{'))..]);
        JsonElement oParams = oDoc.RootElement.GetProperty("params");
        // A JSON number, which is what the studio's float() check expects.
        Assert.Equal(JsonValueKind.Number, oParams.GetProperty("printed_flow_ratio").ValueKind);
        Assert.Equal(0.95, oParams.GetProperty("printed_flow_ratio").GetDouble(), tolerance: 1e-9);
    }

    [Fact]
    public void WithoutAGcodeTheFieldIsOmittedNotSentAsNull()
    {
        // The studio's "not declared" path keys on the field being absent; a
        // null would read the same today, but absent is the contract.
        string strComparison = StrCompare(0.993f, 0.993f, 0.993f, fAccuracyMm: 0.05f);
        CompensationRunResult oResult = OCompensate(strComparison, fMaxSpreadPct: 0.2);

        using StudioHandoffTests.StudioStub oStub = new("""{"confirmation_id":"cfm456"}""", 200);
        CompensationRun.StrPropose(oResult, oStub.StrUrl, "pla", TestMachines.OCalibrated(StrArtifacts));

        string strRequest = Assert.Single(oStub.ARequests, r => r.StartsWith("POST /api/propose", StringComparison.Ordinal));
        Assert.DoesNotContain("printed_flow_ratio", strRequest);
    }

    [Fact]
    public void AStudioFlowMismatchRefusalReachesTheUser()
    {
        // What the studio says when the part was sliced before the flow
        // calibration. It must surface verbatim, not as a generic failure.
        string strComparison = StrCompare(0.993f, 0.993f, 0.993f, fAccuracyMm: 0.05f);
        CompensationRunResult oResult = OCompensate(strComparison, fMaxSpreadPct: 0.2);

        using StudioHandoffTests.StudioStub oStub = new(
            """{"detail":"the measured part was printed at flow 1.000, but PLA's calibrated flow is 0.950. Re-slice with the calibrated flow and print it again."}""",
            409);
        CompensationException oEx = Assert.Throws<CompensationException>(
            () => CompensationRun.StrPropose(
                oResult, oStub.StrUrl, "pla", TestMachines.OCalibrated(StrArtifacts), 1.0));
        Assert.Contains("409", oEx.Message);
        Assert.Contains("Re-slice", oEx.Message);
    }

    [Fact]
    public void AnUnknownComparisonHashIsRefusedByName()
    {
        CompensationException oEx = Assert.Throws<CompensationException>(
            () => OCompensate(new string('a', 64), fMaxSpreadPct: 0.2));
        Assert.Contains("Run `compare` first", oEx.Message);
    }

    [Fact]
    public void ARecordThatIsNotAComparisonIsRefused()
    {
        // A provenance sidecar is a valid ODC record and the wrong one.
        byte[] abNotAComparison = System.Text.Encoding.ASCII.GetBytes(
            """{"schema":"odc/provenance/0.2"}""");
        string strHash = ArtifactStore.StrStore(StrArtifacts, abNotAComparison, ".comparison.json");

        CompensationException oEx = Assert.Throws<CompensationException>(
            () => OCompensate(strHash, fMaxSpreadPct: 0.2));
        Assert.Contains("not a comparison record", oEx.Message);
    }

    // ---- Filament identity (ADR-0013) ----

    private const string StrSpool =
        "open-filament-database:dataset-v2026.07.10:"
        + "brands/prusament/materials/PLA/filaments/prusament-pla/variants/galaxy-black";

    [Fact]
    public void ADeclaredSpool_TravelsFromComparisonIntoTheCompensation()
    {
        // The point of the whole change: the compensation record can name the
        // spool, not just the material. Without this the identity is declared
        // at the command line and lost one hop later.
        string strDesign = Path.Combine(_strTempDir, "spool-d.stl");
        string strScan = Path.Combine(_strTempDir, "spool-s.stl");
        using (OdcLibrary oLib = new(0.2f))
        {
            Mesh mshDesign = Utils.mshCreateCube(oLib, new Vector3(20, 30, 10), Vector3.Zero);
            mshDesign.SaveToStlFile(strDesign, Mesh.EStlUnit.MM);
            mshDesign.mshCreateTransformed(Matrix4x4.CreateScale(0.993f, 0.993f, 0.993f))
                .SaveToStlFile(strScan, Mesh.EStlUnit.MM);
        }

        string strComparison = CompareRun.Execute(
            strDesign, strScan, Mesh.EStlUnit.MM, 0.2f,
            StrArtifacts, StrLedger, "test-commit", "pla",
            OpenDesignCore.Import.EScanOrigin.MetrologyScan, null,
            0.05f,
            FilamentRef.OParse(StrSpool)).ReportSha256;

        CompensationRunResult oResult = OCompensate(strComparison, fMaxSpreadPct: 0.2);
        Assert.Equal(StrSpool, oResult.FilamentRef);
    }

    [Fact]
    public void AnUndeclaredSpool_DoesNotRefuseTheCompensation()
    {
        // The asymmetry with --material, pinned so nobody "tidies" it into a
        // matching refusal later. A missing material makes the compensation
        // unfileable; a missing spool only makes it less precise, and refusing
        // it would block every uncatalogued filament for no gain in truth.
        string strComparison = StrCompare(0.993f, 0.993f, 0.993f, fAccuracyMm: 0.05f);
        CompensationRunResult oResult = OCompensate(strComparison, fMaxSpreadPct: 0.2);

        Assert.Equal("undeclared", oResult.FilamentRef);
        Assert.Equal(ECompensationVerdict.Proposed, oResult.Proposal.Verdict);
    }

    [Fact]
    public void AComparisonRecordedBeforeTheFieldExisted_StillCompensates()
    {
        // Schema odc/comparison/0.1 has no filament_ref at all. Records already
        // in artifact stores must keep working — a schema bump that silently
        // invalidates history is worse than the gap it closed.
        byte[] abLegacy = System.Text.Encoding.ASCII.GetBytes(
            """
            {"axes":[{"axis":"x","design_mm":"20.000","scan_mm":"19.860"},
            {"axis":"y","design_mm":"30.000","scan_mm":"29.790"},
            {"axis":"z","design_mm":"10.000","scan_mm":"9.930"}],
            "inputs":{"declared_scan_accuracy_mm":"0.050","material":"pla"},
            "schema":"odc/comparison/0.1",
            "summary":{"design_volume_cubic_mm":"6000.000","scan_volume_cubic_mm":"5874.000"},
            "voxel_size_mm":"0.200"}
            """.Replace("\r", "").Replace("\n", ""));
        string strHash = ArtifactStore.StrStore(StrArtifacts, abLegacy, ".comparison.json");

        CompensationRunResult oResult = OCompensate(strHash, fMaxSpreadPct: 0.2);

        Assert.Equal("pla", oResult.Material);
        Assert.Equal("undeclared", oResult.FilamentRef);
    }
}
