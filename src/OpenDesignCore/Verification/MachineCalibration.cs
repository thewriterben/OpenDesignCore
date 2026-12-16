using System.Globalization;
using System.Text.Json;

namespace OpenDesignCore.Verification;

public sealed class MachineCalibrationException(string strMessage) : Exception(strMessage);

/// <summary>
/// How thoroughly a machine's axes have been verified against a known length.
/// </summary>
public enum MachineCalibrationState
{
    /// <summary>No axis has been verified. Not "bad" — unknown.</summary>
    Unknown,

    /// <summary>Some axes verified, others not. A part is measured on all three.</summary>
    Partial,

    /// <summary>X, Y and Z each verified, each with a recorded residual and method.</summary>
    Verified,
}

/// <summary>
/// A machine's axis-calibration record, read from an OpenBuildCore machine
/// registry.
///
/// <para>Why OpenDesignCore consults this at all: a printed part's dimensions
/// are the product of the design, the material, and the machine's idea of how
/// far a millimetre is. A measurement cannot tell those apart. If the machine
/// is out, the error lands in whatever the measurement is filed under — and
/// the thing it gets filed under is a material shrinkage figure that will
/// shape every future print in that material.</para>
///
/// <para>This was not hypothetical. The first real print through this loop
/// showed X at -0.25 % and Y at +0.83 %, which no material does; the Y axis
/// was mechanically short. Writing "PLA shrinks 0.29 %" from that average
/// would have baked a machine fault into a material record, permanently, with
/// a provenance hash making it look sourced.</para>
///
/// <para>OpenBuildCore owns machines; this type only reads its registry, the
/// mirror of OpenBuildCore reading this engine's provenance sidecars.</para>
///
/// <para>It reads the <c>x</c>, <c>y</c> and <c>z</c> records of
/// <c>axis_calibration</c>, which have the same shape in version 0 and
/// version 1 of OpenBuildCore's machine record (its ADR-0011). Version 1 adds
/// a <c>skew</c> record beside them; that one is allowed to be there and is
/// not read. Any other key is refused by name. The record's own
/// <c>schema_version</c> is not looked at.</para>
/// </summary>
public sealed record MachineCalibration
{
    public required string MachineId { get; init; }
    public required MachineCalibrationState State { get; init; }

    /// <summary>Axes with a complete calibration record, sorted.</summary>
    public required IReadOnlyList<string> VerifiedAxes { get; init; }

    /// <summary>
    /// The largest absolute residual across verified axes, or null when
    /// nothing is verified. Null is not zero and must never be read as zero.
    /// </summary>
    public required double? WorstResidualPct { get; init; }

    /// <summary>Human-readable statement of the state, for refusals and logs.</summary>
    public required string Reason { get; init; }

    /// <summary>The axes any part is measured on, and so the axes that must be verified.</summary>
    private static readonly string[] s_aRequiredAxes = ["x", "y", "z"];

    /// <summary>
    /// The one key of <c>axis_calibration</c> that is not an axis: the measured
    /// angle between axes, in version 1 of OpenBuildCore's machine record. Its
    /// value is never read here. This type answers whether each axis was
    /// checked against a known length, and an angle is not that.
    /// </summary>
    private const string c_strSkewKey = "skew";

    /// <summary>
    /// Read one machine's calibration from an OpenBuildCore machines.json.
    ///
    /// A missing file or an unknown id is an error, not an Unknown state:
    /// those mean the caller pointed at the wrong thing, and answering
    /// "uncalibrated" would disguise a typo as a finding.
    /// </summary>
    public static MachineCalibration ORead(string strMachinesPath, string strMachineId)
    {
        if (!File.Exists(strMachinesPath))
        {
            throw new MachineCalibrationException(
                $"No machine registry at {strMachinesPath}. Point --machines at an "
                + "OpenBuildCore machines.json; the calibration state of the machine that "
                + "printed the part is not something this tool can assume.");
        }

        using JsonDocument oDoc = JsonDocument.Parse(File.ReadAllBytes(strMachinesPath));
        if (!oDoc.RootElement.TryGetProperty("machines", out JsonElement oMachines))
        {
            throw new MachineCalibrationException(
                $"{strMachinesPath} has no 'machines' array — this does not look like an "
                + "OpenBuildCore machine registry.");
        }

        foreach (JsonElement oMachine in oMachines.EnumerateArray())
        {
            if (oMachine.TryGetProperty("machine_id", out JsonElement oId)
                && oId.GetString() == strMachineId)
            {
                return OFrom(strMachineId, oMachine);
            }
        }

        List<string> aKnown = [];
        foreach (JsonElement oMachine in oMachines.EnumerateArray())
        {
            if (oMachine.TryGetProperty("machine_id", out JsonElement oId))
                aKnown.Add(oId.GetString() ?? "");
        }

        throw new MachineCalibrationException(
            $"No machine '{strMachineId}' in {strMachinesPath}. Known: "
            + (aKnown.Count > 0 ? string.Join(", ", aKnown) : "none"));
    }

    private static MachineCalibration OFrom(string strMachineId, JsonElement oMachine)
    {
        // Absent and explicit null mean the same thing and both mean unknown.
        // OpenBuildCore's schema allows null precisely so a machine can carry
        // a note about *why* it is uncalibrated without claiming it is.
        if (!oMachine.TryGetProperty("axis_calibration", out JsonElement oCal)
            || oCal.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return new MachineCalibration
            {
                MachineId = strMachineId,
                State = MachineCalibrationState.Unknown,
                VerifiedAxes = [],
                WorstResidualPct = null,
                Reason = $"machine '{strMachineId}' has no recorded axis calibration",
            };
        }

        // Both versions of OpenBuildCore's machine schema close this object:
        // x, y and z in version 0, and skew beside them in version 1. A key
        // outside those four is a registry edited past the validator, or a
        // later version of the record. It is refused, not passed over: what
        // it means for the axes beside it is not something to guess at when
        // the answer decides whether a figure goes into a material profile.
        foreach (JsonProperty oEntry in oCal.EnumerateObject())
        {
            if (oEntry.Name != c_strSkewKey && !s_aRequiredAxes.Contains(oEntry.Name))
            {
                throw new MachineCalibrationException(
                    $"Machine '{strMachineId}' has an axis_calibration key '{oEntry.Name}' that "
                    + "this reader does not know. It knows x, y, z and skew (which it does not "
                    + "read). Another key may change what those mean, so it stops rather than "
                    + "guess. Run OpenBuildCore's validator over this registry; if the machine "
                    + "record has gained a key, this reader has to be taught it.");
            }
        }

        // The axes are read by name. Walking every key took whatever was
        // there for an axis, and stopped on skew for want of a residual_pct.
        List<string> aVerified = [];
        double fWorst = 0;
        foreach (string strAxis in s_aRequiredAxes)
        {
            if (!oCal.TryGetProperty(strAxis, out JsonElement oAxis)) continue;
            aVerified.Add(strAxis);
            // OpenBuildCore's validator has already refused a half-made claim
            // — a date without a residual, a residual without a method — so a
            // record that is present here is a record that is complete.
            double fResidual = Math.Abs(FResidual(oAxis, strMachineId, strAxis));
            if (fResidual > fWorst) fWorst = fResidual;
        }

        if (aVerified.Count == 0)
        {
            // A record with a skew measurement and no axis, which version 1
            // allows: each key is there only when it was measured. Nothing
            // about any axis is known, and null is how that is said.
            return new MachineCalibration
            {
                MachineId = strMachineId,
                State = MachineCalibrationState.Unknown,
                VerifiedAxes = [],
                WorstResidualPct = null,
                Reason = $"machine '{strMachineId}' has an axis calibration record with none of "
                         + "x, y, z in it",
            };
        }

        List<string> aMissing = [.. s_aRequiredAxes.Where(a => !aVerified.Contains(a))];
        if (aMissing.Count > 0)
        {
            return new MachineCalibration
            {
                MachineId = strMachineId,
                State = MachineCalibrationState.Partial,
                VerifiedAxes = aVerified,
                WorstResidualPct = fWorst,
                Reason = $"machine '{strMachineId}' has {string.Join(", ", aVerified)} verified "
                         + $"but not {string.Join(", ", aMissing)}",
            };
        }

        return new MachineCalibration
        {
            MachineId = strMachineId,
            State = MachineCalibrationState.Verified,
            VerifiedAxes = aVerified,
            WorstResidualPct = fWorst,
            Reason = $"machine '{strMachineId}' has x, y and z verified, worst residual "
                     + fWorst.ToString("F3", CultureInfo.InvariantCulture) + " %",
        };
    }

    private static double FResidual(JsonElement oAxis, string strMachineId, string strAxisName)
    {
        if (!oAxis.TryGetProperty("residual_pct", out JsonElement oResidual)
            || !oResidual.TryGetDouble(out double fResidual))
        {
            throw new MachineCalibrationException(
                $"Machine '{strMachineId}' axis '{strAxisName}' claims a calibration with no "
                + "readable residual_pct. Claiming a calibration is claiming a measurement "
                + "happened, and a measurement has a result. Run OpenBuildCore's validator "
                + "over this registry.");
        }
        return fResidual;
    }
}
