using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;

namespace OpenDesignCore.Verification;

public sealed class MachineFitException(string strMessage) : Exception(strMessage);

/// <summary>
/// What a run names a fit clearance by: the machine, the four parts of the
/// record's own key, the grade of fit wanted, and the day the run is made on.
///
/// <para>Nothing here has a default. A nozzle, a layer height or a plane that
/// was filled in for the caller is a key nobody chose, and the record answers
/// for one key only (ADR-0027).</para>
/// </summary>
public sealed record MachineFitRequest
{
    public required string MachineId { get; init; }

    /// <summary>The entry's material, as the record spells it, e.g. <c>pla</c>.</summary>
    public required string Material { get; init; }

    public required double NozzleDiameterMm { get; init; }

    public required double LayerHeightMm { get; init; }

    /// <summary>
    /// The plane the fitted cross-section is printed in: <c>xy</c>, <c>xz</c>
    /// or <c>yz</c>. Which one it is depends on how the part is laid on the
    /// bed, so it is the caller's to state.
    /// </summary>
    public required string Orientation { get; init; }

    /// <summary><c>press</c>, <c>snug</c>, <c>sliding</c> or <c>loose</c>.</summary>
    public required string Grade { get; init; }

    /// <summary>
    /// The day the measurement is judged against. An argument, never the
    /// clock: the same request on the same day has the same answer, which is
    /// the rule OpenBuildCore's own <c>fit_lookup</c> keeps.
    /// </summary>
    public required DateOnly AsOf { get; init; }
}

/// <summary>
/// One clearance read from the <c>fit</c> block of an OpenBuildCore machine
/// record, version 1 (its ADR-0011, <c>schema/machine.v1.schema.json</c>), and
/// everything needed to say afterwards where the number came from.
///
/// <para>The reader answers with a number or refuses. It has no third answer:
/// a clearance that was not measured, was measured for another key, or is past
/// its <c>valid_until</c> is not replaced by a nearby one or by a default
/// (ADR-0027). OpenBuildCore owns the record; this type only reads it.</para>
/// </summary>
public sealed record MachineFitClearance
{
    public required string MachineId { get; init; }

    /// <summary>The machine record's own <c>schema_version</c>. Only 1 holds a fit block.</summary>
    public required int MachineSchemaVersion { get; init; }

    /// <summary>
    /// SHA-256 of the machines file's bytes, lower-case hex. A real machines
    /// file is the user's own and is not in any repository, so its hash is the
    /// only identity it has.
    /// </summary>
    public required string MachinesFileSha256 { get; init; }

    public required string Material { get; init; }

    /// <summary>The entry's nozzle diameter, in the characters the record has it in.</summary>
    public required string NozzleDiameterMmAsWritten { get; init; }

    /// <summary>The entry's layer height, in the characters the record has it in.</summary>
    public required string LayerHeightMmAsWritten { get; init; }

    public required string Orientation { get; init; }

    public required string Grade { get; init; }

    /// <summary>The gap per side, mm. Negative is an interference.</summary>
    public required double ValueMm { get; init; }

    /// <summary><c>value_mm</c> in the characters the record has it in.</summary>
    public required string ValueMmAsWritten { get; init; }

    public required string HowMeasured { get; init; }

    public required string MeasuredOn { get; init; }

    public required string ValidUntil { get; init; }

    public required string AsOf { get; init; }

    public static readonly IReadOnlyList<string> Orientations = ["xy", "xz", "yz"];

    public static readonly IReadOnlyList<string> Grades = ["press", "snug", "sliding", "loose"];

    private const string c_strDateFormat = "yyyy-MM-dd";

    /// <summary>OpenBuildCore's own tolerance for a nozzle or a layer height (<c>fit_lookup</c>).</summary>
    private const double c_fSameNumber = 1e-9;

    private static readonly string[] s_aEntryKeys =
    [
        "material", "nozzle_diameter_mm", "layer_height_mm", "orientation",
        "outer_offset", "inner_offset", "clearance",
    ];

    private static readonly string[] s_aMeasurementKeys =
        ["value_mm", "how_measured", "measured_on", "valid_until"];

    /// <summary>
    /// The block a run writes under its inputs, so the sidecar and the ledger
    /// row both say where the clearance came from. Numbers are text, as
    /// everywhere in a sidecar, and are the record's own characters.
    /// </summary>
    public Dictionary<string, object?> ORecorded() => new()
    {
        ["machine_id"] = MachineId,
        ["machine_schema_version"] = MachineSchemaVersion,
        ["machines_file_sha256"] = MachinesFileSha256,
        ["material"] = Material,
        ["nozzle_diameter_mm"] = NozzleDiameterMmAsWritten,
        ["layer_height_mm"] = LayerHeightMmAsWritten,
        ["orientation"] = Orientation,
        ["grade"] = Grade,
        ["value_mm"] = ValueMmAsWritten,
        ["how_measured"] = HowMeasured,
        ["measured_on"] = MeasuredOn,
        ["valid_until"] = ValidUntil,
        ["as_of"] = AsOf,
    };

    /// <summary>
    /// Read one clearance from an OpenBuildCore machines file.
    /// Every way of not finding a usable number is a
    /// <see cref="MachineFitException"/> that says which way it was.
    /// </summary>
    public static MachineFitClearance ORead(string strMachinesPath, MachineFitRequest oRequest)
    {
        CheckRequest(oRequest);

        if (!File.Exists(strMachinesPath))
        {
            throw new MachineFitException(
                $"No machine registry at {strMachinesPath}. A fit clearance is read from an "
                + "OpenBuildCore machines.json; without one there is no measurement to read.");
        }

        byte[] abFile = File.ReadAllBytes(strMachinesPath);
        JsonDocument oDoc;
        try
        {
            oDoc = JsonDocument.Parse(abFile);
        }
        catch (JsonException e)
        {
            throw new MachineFitException(
                $"{strMachinesPath} is not readable JSON ({e.Message}). Run OpenBuildCore's "
                + "validator over it.");
        }

        using (oDoc)
        {
            JsonElement oMachine = OFindMachine(oDoc.RootElement, strMachinesPath, oRequest.MachineId);
            int nVersion = NSchemaVersion(oMachine, oRequest.MachineId);
            JsonElement oEntry = OFindEntry(oMachine, oRequest);
            JsonElement oMeasurement = OFindMeasurement(oEntry, oRequest);

            return OFrom(
                oRequest, nVersion, Convert.ToHexStringLower(SHA256.HashData(abFile)),
                oEntry, oMeasurement);
        }
    }

    private static void CheckRequest(MachineFitRequest r)
    {
        if (string.IsNullOrWhiteSpace(r.MachineId))
            throw new MachineFitException("The machine id is blank. A fit belongs to one machine.");
        if (string.IsNullOrWhiteSpace(r.Material))
            throw new MachineFitException("The material is blank. A fit entry is kept by material.");
        if (!(r.NozzleDiameterMm > 0) || !double.IsFinite(r.NozzleDiameterMm))
        {
            throw new MachineFitException(
                $"The nozzle diameter is {StrNum(r.NozzleDiameterMm)} mm. It must be above zero: "
                + "a fit entry is kept by nozzle diameter.");
        }
        if (!(r.LayerHeightMm > 0) || !double.IsFinite(r.LayerHeightMm))
        {
            throw new MachineFitException(
                $"The layer height is {StrNum(r.LayerHeightMm)} mm. It must be above zero: "
                + "a fit entry is kept by layer height.");
        }
        if (!Orientations.Contains(r.Orientation))
        {
            throw new MachineFitException(
                $"'{r.Orientation}' is not an orientation. A fit entry is kept by the plane the "
                + $"fitted cross-section is printed in: {string.Join(", ", Orientations)}, "
                + "in lower case.");
        }
        if (!Grades.Contains(r.Grade))
        {
            throw new MachineFitException(
                $"'{r.Grade}' is not a grade of fit. The record holds a clearance for each of "
                + $"{string.Join(", ", Grades)}, in lower case.");
        }
    }

    private static JsonElement OFindMachine(JsonElement oRoot, string strPath, string strMachineId)
    {
        if (oRoot.ValueKind != JsonValueKind.Object
            || !oRoot.TryGetProperty("machines", out JsonElement oMachines)
            || oMachines.ValueKind != JsonValueKind.Array)
        {
            throw new MachineFitException(
                $"{strPath} has no 'machines' array, so it does not look like an OpenBuildCore "
                + "machine registry.");
        }

        List<JsonElement> aFound = [];
        List<string> aKnown = [];
        foreach (JsonElement oMachine in oMachines.EnumerateArray())
        {
            if (oMachine.ValueKind != JsonValueKind.Object
                || !oMachine.TryGetProperty("machine_id", out JsonElement oId)
                || oId.ValueKind != JsonValueKind.String)
            {
                continue;
            }
            aKnown.Add(oId.GetString()!);
            if (oId.GetString() == strMachineId) aFound.Add(oMachine);
        }

        if (aFound.Count == 0)
        {
            throw new MachineFitException(
                $"No machine '{strMachineId}' in {strPath}. Known: "
                + (aKnown.Count > 0 ? string.Join(", ", aKnown) : "none"));
        }
        if (aFound.Count > 1)
        {
            throw new MachineFitException(
                $"{strPath} holds {aFound.Count} machines with the id '{strMachineId}'. Which "
                + "one's fit is meant is not this reader's to choose. Run OpenBuildCore's "
                + "validator over the file.");
        }
        return aFound[0];
    }

    private static int NSchemaVersion(JsonElement oMachine, string strMachineId)
    {
        if (!oMachine.TryGetProperty("schema_version", out JsonElement oVersion)
            || oVersion.ValueKind != JsonValueKind.Number
            || !oVersion.TryGetInt32(out int nVersion))
        {
            throw new MachineFitException(
                $"Machine '{strMachineId}' has no integer schema_version, so the shape of its "
                + "record is not known and nothing is read from it.");
        }
        if (nVersion == 0)
        {
            throw new MachineFitException(
                $"Machine '{strMachineId}' is a version 0 record, and version 0 has no fit "
                + "block: no fit has been recorded for this machine. The fit block is version "
                + "1's (OpenBuildCore ADR-0011).");
        }
        if (nVersion != 1)
        {
            throw new MachineFitException(
                $"Machine '{strMachineId}' is a version {nVersion} record. This reader knows "
                + "the fit block of version 1 only and does not read another version on a guess.");
        }
        return nVersion;
    }

    private static JsonElement OFindEntry(JsonElement oMachine, MachineFitRequest r)
    {
        if (!oMachine.TryGetProperty("fit", out JsonElement oFit))
        {
            throw new MachineFitException(
                $"Machine '{r.MachineId}' is a version 1 record with no 'fit' field. Version 1 "
                + "writes every field out, null where nothing is known. Run OpenBuildCore's "
                + "validator over the file.");
        }
        if (oFit.ValueKind == JsonValueKind.Null)
        {
            throw new MachineFitException(
                $"Machine '{r.MachineId}' has no fit measured: its 'fit' is null. Print and read "
                + "printer-fit-gauge/0.1 (examples/printer-fit-gauge/README.md) and write the "
                + "entry, or give the clearance as a typed number.");
        }
        if (oFit.ValueKind != JsonValueKind.Array)
        {
            throw new MachineFitException(
                $"Machine '{r.MachineId}' has a 'fit' that is neither a list nor null. Run "
                + "OpenBuildCore's validator over the file.");
        }

        List<JsonElement> aFound = [];
        List<string> aHeld = [];
        List<string> aOtherPlanes = [];
        int nIndex = 0;
        foreach (JsonElement oEntry in oFit.EnumerateArray())
        {
            if (oEntry.ValueKind != JsonValueKind.Object
                || !oEntry.TryGetProperty("material", out JsonElement oMaterial)
                || oMaterial.ValueKind != JsonValueKind.String
                || !oEntry.TryGetProperty("orientation", out JsonElement oOrientation)
                || oOrientation.ValueKind != JsonValueKind.String
                || !BNumber(oEntry, "nozzle_diameter_mm", out double fNozzle)
                || !BNumber(oEntry, "layer_height_mm", out double fLayer))
            {
                throw new MachineFitException(
                    $"Machine '{r.MachineId}' fit entry {nIndex} has no readable key (material, "
                    + "nozzle_diameter_mm, layer_height_mm, orientation). Run OpenBuildCore's "
                    + "validator over the file.");
            }

            string strMaterial = oMaterial.GetString()!;
            string strOrientation = oOrientation.GetString()!;
            aHeld.Add(StrKey(strMaterial, fNozzle, fLayer, strOrientation));

            bool bSameBut = strMaterial == r.Material
                && Math.Abs(fNozzle - r.NozzleDiameterMm) <= c_fSameNumber
                && Math.Abs(fLayer - r.LayerHeightMm) <= c_fSameNumber;
            if (bSameBut && strOrientation == r.Orientation) aFound.Add(oEntry);
            else if (bSameBut) aOtherPlanes.Add(strOrientation);
            nIndex++;
        }

        string strWanted = StrKey(r.Material, r.NozzleDiameterMm, r.LayerHeightMm, r.Orientation);
        if (aFound.Count == 0)
        {
            string strOther = aOtherPlanes.Count == 0
                ? ""
                : $" It holds that material, nozzle and layer height printed in "
                  + $"{string.Join(" and ", aOtherPlanes)}. A fit measured in one plane is not "
                  + "used for another: the layers lie differently across the feature.";
            throw new MachineFitException(
                $"Machine '{r.MachineId}' holds no fit entry for {strWanted}.{strOther} It "
                + $"holds: {(aHeld.Count > 0 ? string.Join("; ", aHeld) : "none")}. Print and "
                + "read printer-fit-gauge/0.1 for that key "
                + "(examples/printer-fit-gauge/README.md), or give the clearance as a typed "
                + "number.");
        }
        if (aFound.Count > 1)
        {
            throw new MachineFitException(
                $"Machine '{r.MachineId}' holds {aFound.Count} fit entries for {strWanted}. One "
                + "key holds one entry; which of them is meant is not this reader's to choose. "
                + "Run OpenBuildCore's validator over the file.");
        }

        RefuseUnknownKeys(aFound[0], s_aEntryKeys, r.MachineId, $"fit entry for {strWanted}");
        return aFound[0];
    }

    private static JsonElement OFindMeasurement(JsonElement oEntry, MachineFitRequest r)
    {
        string strWanted = StrKey(r.Material, r.NozzleDiameterMm, r.LayerHeightMm, r.Orientation);
        if (!oEntry.TryGetProperty("clearance", out JsonElement oClearance)
            || oClearance.ValueKind != JsonValueKind.Object)
        {
            throw new MachineFitException(
                $"Machine '{r.MachineId}' fit entry for {strWanted} has no 'clearance' object. "
                + "Run OpenBuildCore's validator over the file.");
        }
        RefuseUnknownKeys(
            oClearance, [.. Grades], r.MachineId, $"clearance of the fit entry for {strWanted}");

        if (!oClearance.TryGetProperty(r.Grade, out JsonElement oMeasurement))
        {
            throw new MachineFitException(
                $"Machine '{r.MachineId}' fit entry for {strWanted} has no '{r.Grade}' field "
                + "in its clearance. Version 1 writes all four grades out, null where one was "
                + "not measured. Run OpenBuildCore's validator over the file.");
        }
        if (oMeasurement.ValueKind == JsonValueKind.Null)
        {
            List<string> aMeasured = [];
            foreach (string strGrade in Grades)
            {
                if (oClearance.TryGetProperty(strGrade, out JsonElement oOther)
                    && oOther.ValueKind == JsonValueKind.Object)
                {
                    aMeasured.Add(strGrade);
                }
            }
            throw new MachineFitException(
                $"Machine '{r.MachineId}' has no '{r.Grade}' clearance measured for {strWanted}: "
                + "it is null, which says nobody measured it and does not say zero. Measured "
                + $"in that entry: {(aMeasured.Count > 0 ? string.Join(", ", aMeasured) : "none")}. "
                + "Another grade's clearance is not used in its place.");
        }
        if (oMeasurement.ValueKind != JsonValueKind.Object)
        {
            throw new MachineFitException(
                $"Machine '{r.MachineId}' clearance '{r.Grade}' for {strWanted} is neither a "
                + "measurement nor null. Run OpenBuildCore's validator over the file.");
        }
        RefuseUnknownKeys(
            oMeasurement, s_aMeasurementKeys, r.MachineId,
            $"clearance '{r.Grade}' of the fit entry for {strWanted}");
        return oMeasurement;
    }

    private static MachineFitClearance OFrom(
        MachineFitRequest r, int nVersion, string strFileHash,
        JsonElement oEntry, JsonElement oMeasurement)
    {
        string strWhat = $"Machine '{r.MachineId}' clearance '{r.Grade}' for "
            + StrKey(r.Material, r.NozzleDiameterMm, r.LayerHeightMm, r.Orientation);

        if (!BNumber(oMeasurement, "value_mm", out double fValue) || !double.IsFinite(fValue))
        {
            throw new MachineFitException(
                $"{strWhat} has no readable value_mm. A measurement has a result. Run "
                + "OpenBuildCore's validator over the file.");
        }
        if (!oMeasurement.TryGetProperty("how_measured", out JsonElement oHow)
            || oHow.ValueKind != JsonValueKind.String
            || string.IsNullOrWhiteSpace(oHow.GetString()))
        {
            throw new MachineFitException(
                $"{strWhat} does not say how it was measured. A number with no account of "
                + "where it came from is not used. Run OpenBuildCore's validator over the file.");
        }
        DateOnly oMeasuredOn = ODate(oMeasurement, "measured_on", strWhat);
        DateOnly oValidUntil = ODate(oMeasurement, "valid_until", strWhat);

        if (oValidUntil < oMeasuredOn)
        {
            throw new MachineFitException(
                $"{strWhat} is valid until {StrDate(oValidUntil)}, before the day it was "
                + $"measured on, {StrDate(oMeasuredOn)}. Run OpenBuildCore's validator over "
                + "the file.");
        }
        // Benji's choice, 2026-12-16 (ADR-0027). OpenBuildCore's fit_lookup
        // compares the day with valid_until only and would call this valid.
        if (r.AsOf < oMeasuredOn)
        {
            throw new MachineFitException(
                $"{strWhat} was measured on {StrDate(oMeasuredOn)}, after the day this run is "
                + $"stated to be made on, {StrDate(r.AsOf)}. A run cannot use a measurement "
                + "that had not been made yet; state the day the run is made on.");
        }
        // valid_until is the last valid day (OpenBuildCore ADR-0011).
        if (r.AsOf > oValidUntil)
        {
            throw new MachineFitException(
                $"{strWhat} expired: it was measured on {StrDate(oMeasuredOn)} and is valid "
                + $"until {StrDate(oValidUntil)}, and this run is made on {StrDate(r.AsOf)}. An "
                + "expired measurement is a true record and not a usable number. Print and "
                + "read the gauge again, or give the clearance as a typed number.");
        }

        return new MachineFitClearance
        {
            MachineId = r.MachineId,
            MachineSchemaVersion = nVersion,
            MachinesFileSha256 = strFileHash,
            Material = r.Material,
            NozzleDiameterMmAsWritten = oEntry.GetProperty("nozzle_diameter_mm").GetRawText(),
            LayerHeightMmAsWritten = oEntry.GetProperty("layer_height_mm").GetRawText(),
            Orientation = r.Orientation,
            Grade = r.Grade,
            ValueMm = fValue,
            ValueMmAsWritten = oMeasurement.GetProperty("value_mm").GetRawText(),
            HowMeasured = oHow.GetString()!,
            MeasuredOn = StrDate(oMeasuredOn),
            ValidUntil = StrDate(oValidUntil),
            AsOf = StrDate(r.AsOf),
        };
    }

    /// <summary>
    /// The schema closes these objects. A key outside them is a file edited
    /// past the validator or a later version of the record, and what it means
    /// for the number beside it is not guessed at: the rule the calibration
    /// reader keeps (ADR-0012's amendment).
    /// </summary>
    private static void RefuseUnknownKeys(
        JsonElement oObject, string[] aKnown, string strMachineId, string strWhere)
    {
        foreach (JsonProperty oProperty in oObject.EnumerateObject())
        {
            if (!aKnown.Contains(oProperty.Name))
            {
                throw new MachineFitException(
                    $"Machine '{strMachineId}' has a key '{oProperty.Name}' in the {strWhere} "
                    + $"that this reader does not know. It knows {string.Join(", ", aKnown)}. "
                    + "Another key may change what those mean, so it stops rather than guess. "
                    + "Run OpenBuildCore's validator over the file; if the record has gained a "
                    + "key, this reader has to be taught it.");
            }
        }
    }

    private static bool BNumber(JsonElement oObject, string strName, out double fValue)
    {
        fValue = 0;
        return oObject.TryGetProperty(strName, out JsonElement oValue)
            && oValue.ValueKind == JsonValueKind.Number
            && oValue.TryGetDouble(out fValue);
    }

    private static DateOnly ODate(JsonElement oMeasurement, string strName, string strWhat)
    {
        if (!oMeasurement.TryGetProperty(strName, out JsonElement oValue)
            || oValue.ValueKind != JsonValueKind.String
            || !DateOnly.TryParseExact(
                oValue.GetString(), c_strDateFormat, CultureInfo.InvariantCulture,
                DateTimeStyles.None, out DateOnly oDate))
        {
            throw new MachineFitException(
                $"{strWhat} has no readable {strName} (a day written {c_strDateFormat}). Run "
                + "OpenBuildCore's validator over the file.");
        }
        return oDate;
    }

    private static string StrKey(string strMaterial, double fNozzle, double fLayer, string strOrientation)
        => $"{strMaterial}, {StrNum(fNozzle)} mm nozzle, {StrNum(fLayer)} mm layers, printed in "
           + strOrientation;

    private static string StrNum(double f) => f.ToString("R", CultureInfo.InvariantCulture);

    private static string StrDate(DateOnly o) => o.ToString(c_strDateFormat, CultureInfo.InvariantCulture);
}
