using System.Security.Cryptography;
using System.Text.Json;

namespace OpenDesignCore.Data;

/// <summary>
/// Reads parts from an OpenPartsCore checkout (ADR-0016): consume the
/// platform's registry, don't fork it. Only entries carrying a cited
/// <c>envelope_mm</c> (OpenPartsCore ADR-0006) are offered; every other entry
/// is returned by id with the reason it is not, so "not offered" is visible
/// rather than silent.
///
/// The registry's own schema is validated upstream by its CI. This reader is
/// strict about the one object it consumes — the envelope — and deliberately
/// lenient about the rest of the entry, so a new upstream field never breaks
/// this engine (the reverse of <see cref="DataStore"/>'s policy for data this
/// repo owns).
/// </summary>
public static class PartsRegistry
{
    public const string StrEnvVar = "ODC_OPENPARTSCORE";
    public const string StrSiblingDirName = "OpenPartsCore";

    private static readonly string[] s_aNamespaces = ["boards", "electronic", "mechanical"];

    /// <summary>
    /// Where the registry is: <c>ODC_OPENPARTSCORE</c> if set, else the
    /// sibling checkout next to <paramref name="strRepoRoot"/>. The result may
    /// not exist; <see cref="Load"/> says so loudly.
    /// </summary>
    public static string StrResolveDir(string strRepoRoot)
        => Environment.GetEnvironmentVariable(StrEnvVar)
            ?? Path.GetFullPath(Path.Combine(strRepoRoot, "..", StrSiblingDirName));

    public sealed record Loaded
    {
        public required IReadOnlyList<PartEntry> Parts { get; init; }
        public required IReadOnlyList<UnofferedPart> Unoffered { get; init; }
        public required string Commit { get; init; }
    }

    public static Loaded Load(string strRegistryDir, List<string> aErrors)
    {
        string strDataDir = Path.Combine(strRegistryDir, "data");
        if (!Directory.Exists(strDataDir))
        {
            aErrors.Add(
                $"OpenPartsCore registry not found at {strRegistryDir} (no data/ directory). " +
                $"Check out github.com/thewriterben/OpenPartsCore beside this repo or set {StrEnvVar}.");
            return new Loaded { Parts = [], Unoffered = [], Commit = "unresolved" };
        }

        List<PartEntry> aParts = [];
        List<UnofferedPart> aUnoffered = [];

        foreach (string strNamespace in s_aNamespaces)
        {
            string strDir = Path.Combine(strDataDir, strNamespace);
            if (!Directory.Exists(strDir))
                continue;

            foreach (string strFile in Directory.EnumerateFiles(strDir, "*.json").Order(StringComparer.Ordinal))
            {
                string strRel = strNamespace + "/" + Path.GetFileName(strFile);
                byte[] abFile = File.ReadAllBytes(strFile);
                JsonDocument oDoc;
                try
                {
                    oDoc = JsonDocument.Parse(abFile);
                }
                catch (JsonException e)
                {
                    aErrors.Add($"{strRel}: {e.Message}");
                    continue;
                }

                using (oDoc)
                {
                    JsonElement oRoot = oDoc.RootElement;
                    if (!oRoot.TryGetProperty("id", out JsonElement oId) || oId.ValueKind != JsonValueKind.String)
                    {
                        aErrors.Add($"{strRel}: entry has no string 'id'");
                        continue;
                    }
                    string strId = oId.GetString()!;
                    if (!strId.StartsWith(strNamespace + "/", StringComparison.Ordinal))
                        aErrors.Add($"{strRel}: id '{strId}' does not start with '{strNamespace}/'");

                    if (!oRoot.TryGetProperty("envelope_mm", out JsonElement oEnv))
                    {
                        aUnoffered.Add(new UnofferedPart
                        {
                            Id = strId,
                            Reason = "no envelope_mm: the registry has no cited dimensions for it (absent means unknown)",
                        });
                        continue;
                    }

                    PartEntry? oPart = OParse(strId, strRel, oRoot, oEnv, abFile, aErrors);
                    if (oPart is not null)
                        aParts.Add(oPart);
                }
            }
        }

        return new Loaded
        {
            Parts = aParts,
            Unoffered = aUnoffered,
            Commit = GitHead.StrResolve(strRegistryDir) ?? "unresolved",
        };
    }

    /// <summary>
    /// The <c>features</c> block of one entry (OpenPartsCore ADR-0008), or null
    /// with the reason in <paramref name="aErrors"/>. Strict, like the
    /// envelope: this engine places geometry against these numbers, so an
    /// unknown key or a malformed item is an error rather than something to
    /// skip. An entry without <c>features</c> is an error too — the caller
    /// asked for a clearance check, and "nothing described" is not "clear".
    /// </summary>
    public static PartFeatures? OLoadFeatures(string strRegistryDir, string strId, List<string> aErrors)
    {
        int nSlash = strId.IndexOf('/');
        string strFile = nSlash < 0 ? "" : Path.Combine(
            strRegistryDir, "data", strId[..nSlash], strId[(nSlash + 1)..] + ".json");
        if (!File.Exists(strFile))
        {
            aErrors.Add($"{strId}: no registry file at {strFile}. Check out OpenPartsCore or set {StrEnvVar}.");
            return null;
        }
        byte[] abFile = File.ReadAllBytes(strFile);
        using JsonDocument? oDoc = ODocOrError(abFile, strFile, aErrors);
        if (oDoc is null)
            return null;
        JsonElement oRoot = oDoc.RootElement;
        if (oRoot.ValueKind != JsonValueKind.Object || !oRoot.TryGetProperty("id", out JsonElement oId)
            || oId.ValueKind != JsonValueKind.String || oId.GetString() != strId)
        {
            aErrors.Add($"{strFile}: id does not match '{strId}'");
            return null;
        }
        if (!oRoot.TryGetProperty("features", out JsonElement oFeat) || oFeat.ValueKind != JsonValueKind.Object)
        {
            aErrors.Add(
                $"{strId}: the registry has no features for this part (OpenPartsCore ADR-0008). "
                + "A clearance check against nothing would pass everything; refusing.");
            return null;
        }

        int nBefore = aErrors.Count;
        void Err(string s) => aErrors.Add($"{strId}: features{s}");

        foreach (JsonProperty o in oFeat.EnumerateObject())
            if (o.Name is not ("source" or "frame" or "not_modelled" or "items"))
                Err($" has unknown key '{o.Name}'");

        string StrOf(JsonElement o, string strKey, string strWhere)
        {
            if (o.TryGetProperty(strKey, out JsonElement v) && v.ValueKind == JsonValueKind.String
                && !string.IsNullOrWhiteSpace(v.GetString()))
                return v.GetString()!;
            Err($"{strWhere}.{strKey} missing or empty");
            return "";
        }

        string strCitation = "", strSha = "", strRevision = "";
        if (oFeat.TryGetProperty("source", out JsonElement oSrc) && oSrc.ValueKind == JsonValueKind.Object)
        {
            UnknownKeys(oSrc, ".source", Err, "citation", "model_sha256", "revision", "url", "retrieved", "note");
            strCitation = StrOf(oSrc, "citation", ".source");
            strSha = StrOf(oSrc, "model_sha256", ".source");
            strRevision = StrOf(oSrc, "revision", ".source");
            NoSiyuan(strCitation, ".source.citation", Err);
            NoSiyuan(StrOrNull(oSrc, "url"), ".source.url", Err);
        }
        else
        {
            Err(".source missing - features carry their own source");
        }
        string strFrame = StrOf(oFeat, "frame", "");

        List<string> aNotModelled = [];
        if (oFeat.TryGetProperty("not_modelled", out JsonElement oNm) && oNm.ValueKind == JsonValueKind.Array)
        {
            int n = 0;
            foreach (JsonElement o in oNm.EnumerateArray())
            {
                if (o.ValueKind == JsonValueKind.String)
                    aNotModelled.Add(o.GetString()!);
                else
                    Err($".not_modelled[{n}] must be a string");
                n++;
            }
        }
        else
        {
            Err(".not_modelled missing - say what the items leave out, even if nothing");
        }

        List<PartFeature> aItems = [];
        HashSet<string> oSeen = new(StringComparer.Ordinal);
        if (oFeat.TryGetProperty("items", out JsonElement oItems) && oItems.ValueKind == JsonValueKind.Array)
        {
            int i = 0;
            foreach (JsonElement oItem in oItems.EnumerateArray())
            {
                PartFeature? oF = OParseFeature(oItem, $".items[{i++}]", Err);
                if (oF is not null && !oSeen.Add(oF.Id))
                    Err($".items: duplicate id '{oF.Id}'");
                else if (oF is not null)
                    aItems.Add(oF);
            }
        }
        if (aItems.Count == 0)
            Err(".items missing or empty");

        if (aErrors.Count > nBefore)
            return null;

        return new PartFeatures
        {
            PartId = strId,
            Citation = strCitation,
            ModelSha256 = strSha,
            Revision = strRevision,
            Frame = strFrame,
            NotModelled = aNotModelled,
            Items = aItems,
            FileSha256 = Convert.ToHexStringLower(SHA256.HashData(abFile)),
            RegistryCommit = GitHead.StrResolve(strRegistryDir) ?? "unresolved",
        };
    }

    /// <summary>
    /// The one frame <c>attributes.mounting_holes</c> may be written in. The
    /// holes are absences in the Board item, not items, so they sit outside
    /// <c>features</c> in KiCad's frame; this is the only conversion to the
    /// features frame this engine knows. Any other wording is refused rather
    /// than guessed at.
    /// </summary>
    public const string StrKiCadHoleFrame =
        "KiCad board frame (y down from the top edge); features use the STEP frame, y negated";

    /// <summary>
    /// The mounting holes of the entry <paramref name="oFeatures"/> came from,
    /// converted to the features frame, or null with the reason in
    /// <paramref name="aErrors"/>. The file is read again and must hash to
    /// <see cref="PartFeatures.FileSha256"/>, so the holes come from the same
    /// bytes the sidecar pins. Each hole must lie inside the Board item.
    /// </summary>
    public static IReadOnlyList<MountingHole>? OLoadMountingHoles(
        string strRegistryDir, PartFeatures oFeatures, List<string> aErrors)
    {
        string strId = oFeatures.PartId;
        int nSlash = strId.IndexOf('/');
        string strFile = Path.Combine(strRegistryDir, "data", strId[..nSlash], strId[(nSlash + 1)..] + ".json");
        byte[] abFile = File.Exists(strFile) ? File.ReadAllBytes(strFile) : [];
        if (Convert.ToHexStringLower(SHA256.HashData(abFile)) != oFeatures.FileSha256)
        {
            aErrors.Add($"{strId}: {strFile} changed since its features were read; refusing to mix two versions.");
            return null;
        }
        using JsonDocument? oDoc = ODocOrError(abFile, strFile, aErrors);
        if (oDoc is null)
            return null;
        if (!oDoc.RootElement.TryGetProperty("attributes", out JsonElement oAttr)
            || oAttr.ValueKind != JsonValueKind.Object
            || !oAttr.TryGetProperty("mounting_holes", out JsonElement oHoles)
            || oHoles.ValueKind != JsonValueKind.Array || oHoles.GetArrayLength() == 0)
        {
            aErrors.Add($"{strId}: the registry lists no attributes.mounting_holes.");
            return null;
        }

        PartFeature? oBoard = oFeatures.Items.FirstOrDefault(i => i.Kind == "board");
        if (oBoard is null)
        {
            aErrors.Add($"{strId}: features have no board item to check the holes against.");
            return null;
        }
        (double[] aMin, double[] aMax) = oBoard.OBounds();

        int nBefore = aErrors.Count;
        List<MountingHole> aOut = [];
        int n = 0;
        foreach (JsonElement o in oHoles.EnumerateArray())
        {
            string strWhere = $"{strId}: attributes.mounting_holes[{n++}]";
            if (o.ValueKind != JsonValueKind.Object
                || !o.TryGetProperty("ref", out JsonElement oRef) || oRef.ValueKind != JsonValueKind.String
                || !o.TryGetProperty("x_mm", out JsonElement oX) || oX.ValueKind != JsonValueKind.Number
                || !o.TryGetProperty("y_mm", out JsonElement oY) || oY.ValueKind != JsonValueKind.Number)
            {
                aErrors.Add($"{strWhere} needs ref, x_mm and y_mm.");
                continue;
            }
            string? strFrame = o.TryGetProperty("frame", out JsonElement oFr) && oFr.ValueKind == JsonValueKind.String
                ? oFr.GetString() : null;
            if (strFrame != StrKiCadHoleFrame)
            {
                aErrors.Add($"{strWhere} is in frame '{strFrame ?? "(none)"}'; only '{StrKiCadHoleFrame}' is understood.");
                continue;
            }
            MountingHole h = new(oRef.GetString()!, oX.GetDouble(), -oY.GetDouble());
            if (!(h.XMm > aMin[0] && h.XMm < aMax[0] && h.YMm > aMin[1] && h.YMm < aMax[1]))
            {
                aErrors.Add($"{strWhere} ({h.Ref}) lands at ({h.XMm}, {h.YMm}) in the features frame, outside the board.");
                continue;
            }
            aOut.Add(h);
        }
        return aErrors.Count > nBefore ? null : aOut;
    }

    /// <summary>
    /// The one frame <c>attributes.pcb_outline</c> may be written in, word for
    /// word as the OpenPartsCore records state it. Any other wording is refused
    /// rather than guessed at: a plate drawn in the wrong frame is a mirror image
    /// of the right one, and its posts miss the board's holes.
    /// </summary>
    public const string StrPcbOutlineFrame =
        "Origin at the minimum x and y corner of the outline's bounding box, seen from the top side as "
        + "the board file draws it; x and y along the file's axes.";

    /// <summary>
    /// The <c>attributes.pcb_outline</c> block of one entry, or null with the
    /// reasons in <paramref name="aErrors"/>. Strict, like the features: a plate
    /// is drilled against these numbers, so an unknown key, a hole outside the
    /// outline or two holes that overlap is an error rather than something to skip.
    ///
    /// <para>
    /// The frame's wording says "along the file's axes" and not which way y
    /// points. Eagle draws y upward, which is the plate's +Y seen from above, so
    /// only a record cited to an Eagle <c>.brd</c> file is read. A board file that
    /// draws y downward, as KiCad's does, would give a mirrored plate in the same
    /// words; such a record is refused until its frame says so.
    /// </para>
    /// </summary>
    public static PcbOutline? OLoadPcbOutline(string strRegistryDir, string strId, List<string> aErrors)
    {
        // The schema's id pattern (OpenPartsCore part.schema.json), checked here
        // because an MCP caller names the id: a name that cannot start with a dot
        // or hold a separator cannot leave the data folder. `\z`, not `$`, which
        // would let a trailing newline through.
        if (!System.Text.RegularExpressions.Regex.IsMatch(
                strId, @"^(boards|electronic|mechanical|material)/[a-z0-9][a-z0-9._-]*\z"))
        {
            aErrors.Add($"'{strId}' is not a registry part id (namespace/name, lower case).");
            return null;
        }
        int nSlash = strId.IndexOf('/');
        string strFile = Path.Combine(strRegistryDir, "data", strId[..nSlash], strId[(nSlash + 1)..] + ".json");
        if (!File.Exists(strFile))
        {
            aErrors.Add($"{strId}: no registry file at {strFile}. Check out OpenPartsCore or set {StrEnvVar}.");
            return null;
        }
        byte[] abFile = File.ReadAllBytes(strFile);
        using JsonDocument? oDoc = ODocOrError(abFile, strFile, aErrors);
        if (oDoc is null)
            return null;
        JsonElement oRoot = oDoc.RootElement;
        if (oRoot.ValueKind != JsonValueKind.Object || !oRoot.TryGetProperty("id", out JsonElement oId)
            || oId.ValueKind != JsonValueKind.String || oId.GetString() != strId)
        {
            aErrors.Add($"{strFile}: id does not match '{strId}'");
            return null;
        }
        if (!oRoot.TryGetProperty("attributes", out JsonElement oAttr) || oAttr.ValueKind != JsonValueKind.Object
            || !oAttr.TryGetProperty("pcb_outline", out JsonElement oPcb) || oPcb.ValueKind != JsonValueKind.Object)
        {
            aErrors.Add(
                $"{strId}: the registry has no attributes.pcb_outline for this part. "
                + "A plate drilled against nothing would hold nothing; refusing.");
            return null;
        }

        int nBefore = aErrors.Count;
        void Err(string s) => aErrors.Add($"{strId}: attributes.pcb_outline{s}");

        UnknownKeys(oPcb, "", Err, "frame", "holes", "source", "x_mm", "y_mm");

        string? strFrame = StrOrNull(oPcb, "frame");
        if (strFrame != StrPcbOutlineFrame)
            Err($".frame is '{strFrame ?? "(none)"}'; only '{StrPcbOutlineFrame}' is understood.");

        double FNumber(JsonElement o, string strKey, string strWhere)
        {
            if (o.TryGetProperty(strKey, out JsonElement v) && v.ValueKind == JsonValueKind.Number
                && double.IsFinite(v.GetDouble()))
                return v.GetDouble();
            Err($"{strWhere}.{strKey} missing or not a number");
            return double.NaN;
        }

        double fX = FNumber(oPcb, "x_mm", ""), fY = FNumber(oPcb, "y_mm", "");
        if (!(fX > 0) || !(fY > 0))
            Err($" outline is {fX} x {fY} mm; both sides must be above 0.");

        List<PcbHole> aHoles = [];
        if (!oPcb.TryGetProperty("holes", out JsonElement oHoles)
            || oHoles.ValueKind != JsonValueKind.Array || oHoles.GetArrayLength() == 0)
        {
            Err(".holes missing or empty: a plate with no posts holds nothing.");
        }
        else
        {
            int n = 0;
            foreach (JsonElement o in oHoles.EnumerateArray())
            {
                string strWhere = $".holes[{n++}]";
                if (o.ValueKind != JsonValueKind.Object)
                {
                    Err($"{strWhere} is not an object");
                    continue;
                }
                UnknownKeys(o, strWhere, Err, "x_mm", "y_mm", "drill_mm", "plated");
                double fHx = FNumber(o, "x_mm", strWhere), fHy = FNumber(o, "y_mm", strWhere);
                double fDrill = FNumber(o, "drill_mm", strWhere);
                bool bPlatedOk = o.TryGetProperty("plated", out JsonElement oPlated)
                    && oPlated.ValueKind is JsonValueKind.True or JsonValueKind.False;
                if (!bPlatedOk)
                    Err($"{strWhere}.plated missing or not true or false");
                if (double.IsNaN(fHx) || double.IsNaN(fHy) || double.IsNaN(fDrill) || !bPlatedOk)
                    continue;
                if (!(fDrill > 0))
                {
                    Err($"{strWhere}.drill_mm is {fDrill}; it must be above 0.");
                    continue;
                }
                double fR = fDrill / 2;
                if (fHx - fR < 0 || fHy - fR < 0 || fHx + fR > fX || fHy + fR > fY)
                {
                    Err($"{strWhere} at ({fHx}, {fHy}) with a {fDrill} mm drill is not inside the "
                        + $"{fX} x {fY} mm outline.");
                    continue;
                }
                aHoles.Add(new PcbHole(fHx, fHy, fDrill, oPlated.GetBoolean()));
            }
            for (int i = 0; i < aHoles.Count; i++)
                for (int j = i + 1; j < aHoles.Count; j++)
                {
                    PcbHole a = aHoles[i], b = aHoles[j];
                    double fGap = Math.Sqrt(((a.XMm - b.XMm) * (a.XMm - b.XMm)) + ((a.YMm - b.YMm) * (a.YMm - b.YMm)));
                    if (fGap < (a.DrillMm + b.DrillMm) / 2)
                        Err($".holes at ({a.XMm}, {a.YMm}) and ({b.XMm}, {b.YMm}) overlap.");
                }
        }

        string strCitation = "";
        string? strUrl = null, strRetrieved = null, strNote = null;
        if (oPcb.TryGetProperty("source", out JsonElement oSrc) && oSrc.ValueKind == JsonValueKind.Object)
        {
            UnknownKeys(oSrc, ".source", Err, "citation", "url", "retrieved", "note");
            strCitation = StrOrNull(oSrc, "citation") ?? "";
            strUrl = StrOrNull(oSrc, "url");
            strRetrieved = StrOrNull(oSrc, "retrieved");
            strNote = StrOrNull(oSrc, "note");
            if (string.IsNullOrWhiteSpace(strCitation))
                Err(".source.citation missing or empty");
            else if (!strCitation.EndsWith(".brd", StringComparison.Ordinal))
                Err($".source.citation '{strCitation}' does not name an Eagle .brd file. The frame does not "
                    + "say which way y points, and only Eagle's, upward, is known; refusing a possible mirror.");
            NoSiyuan(strCitation, ".source.citation", Err);
            NoSiyuan(strUrl, ".source.url", Err);
        }
        else
        {
            Err(".source missing: an outline nobody cited is not a measurement.");
        }

        if (aErrors.Count > nBefore)
            return null;
        return new PcbOutline
        {
            PartId = strId,
            XMm = fX,
            YMm = fY,
            Holes = aHoles,
            Citation = strCitation,
            Url = strUrl,
            Retrieved = strRetrieved,
            Note = strNote,
            FileSha256 = Convert.ToHexStringLower(SHA256.HashData(abFile)),
            RegistryCommit = GitHead.StrResolve(strRegistryDir) ?? "unresolved",
        };
    }

    private static JsonDocument? ODocOrError(byte[] ab, string strFile, List<string> aErrors)
    {
        try
        {
            return JsonDocument.Parse(ab);
        }
        catch (JsonException e)
        {
            aErrors.Add($"{strFile}: not valid JSON ({e.Message})");
            return null;
        }
    }

    /// <summary>The string at <paramref name="strKey"/>, or null when absent or not a string.</summary>
    private static string? StrOrNull(JsonElement o, string strKey)
        => o.ValueKind == JsonValueKind.Object && o.TryGetProperty(strKey, out JsonElement v)
           && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static void UnknownKeys(JsonElement o, string strWhere, Action<string> Err, params string[] aAllowed)
    {
        foreach (JsonProperty p in o.EnumerateObject())
            if (!aAllowed.Contains(p.Name))
                Err($"{strWhere} has unknown key '{p.Name}'");
    }

    /// <summary>The same gate DataStore applies to citations (main, PR #42): a SiYuan
    /// block id, URL, kernel address or .sy path is a projection, never a source.</summary>
    private static void NoSiyuan(string? strText, string strWhere, Action<string> Err)
    {
        if (DataStore.StrSiyuanReference(strText) is { } strLabel)
            Err($"{strWhere} references SiYuan ({strLabel}): a projection is never a source (OpenKnowledgeCore ADR-0001)");
    }

    private static readonly string[] s_aAccessKinds = ["connector", "switch", "card_slot", "antenna", "optic"];
    private static readonly string[] s_aKinds = ["board", "connector", "switch", "card_slot", "antenna", "optic", "component"];

    private static PartFeature? OParseFeature(JsonElement o, string strWhere, Action<string> Err)
    {
        if (o.ValueKind != JsonValueKind.Object)
        {
            Err($"{strWhere} must be an object");
            return null;
        }
        foreach (JsonProperty p in o.EnumerateObject())
            if (p.Name is not ("id" or "kind" or "box_mm" or "cylinder_mm" or "source" or "access"))
                Err($"{strWhere} has unknown key '{p.Name}'");

        string? strId = StrOrNull(o, "id");
        string? strKind = StrOrNull(o, "kind");
        string? strSource = StrOrNull(o, "source");
        if (string.IsNullOrWhiteSpace(strId) || strKind is null || !s_aKinds.Contains(strKind)
            || string.IsNullOrWhiteSpace(strSource))
        {
            Err($"{strWhere}: id, a known kind and a source are all required");
            return null;
        }
        strWhere += $" '{strId}'";
        NoSiyuan(strSource, $"{strWhere}.source", Err);

        static double[]? AVec3(JsonElement parent, string strKey)
        {
            if (!parent.TryGetProperty(strKey, out JsonElement v) || v.ValueKind != JsonValueKind.Array
                || v.GetArrayLength() != 3 || v.EnumerateArray().Any(e => e.ValueKind != JsonValueKind.Number))
                return null;
            return [.. v.EnumerateArray().Select(e => e.GetDouble())];
        }

        double[]? aMin = null, aMax = null;
        FeatureCylinder? oCyl = null;
        bool bBox = o.TryGetProperty("box_mm", out JsonElement oBox);
        bool bCyl = o.TryGetProperty("cylinder_mm", out JsonElement oC);
        if (bBox == bCyl)
        {
            Err($"{strWhere}: exactly one of box_mm or cylinder_mm");
            return null;
        }
        if ((bBox ? oBox : oC).ValueKind != JsonValueKind.Object)
        {
            Err($"{strWhere}: {(bBox ? "box_mm" : "cylinder_mm")} must be an object");
            return null;
        }
        if (bBox)
        {
            UnknownKeys(oBox, $"{strWhere}.box_mm", Err, "min_mm", "max_mm");
            aMin = AVec3(oBox, "min_mm");
            aMax = AVec3(oBox, "max_mm");
            if (aMin is null || aMax is null || Enumerable.Range(0, 3).Any(k => aMin[k] >= aMax[k]))
            {
                Err($"{strWhere}: box_mm needs min_mm below max_mm on every axis");
                return null;
            }
        }
        else
        {
            UnknownKeys(oC, $"{strWhere}.cylinder_mm", Err, "axis", "base_mm", "length_mm", "diameter_mm");
            Axis? eAxis = AxisExt.OParse(StrOrNull(oC, "axis"));
            double[]? aBase = AVec3(oC, "base_mm");
            double fLen = oC.TryGetProperty("length_mm", out JsonElement oL) && oL.ValueKind == JsonValueKind.Number ? oL.GetDouble() : 0;
            double fDia = oC.TryGetProperty("diameter_mm", out JsonElement oD) && oD.ValueKind == JsonValueKind.Number ? oD.GetDouble() : 0;
            if (eAxis is null || aBase is null || fLen <= 0 || fDia <= 0)
            {
                Err($"{strWhere}: cylinder_mm needs an axis, base_mm, and positive length_mm and diameter_mm");
                return null;
            }
            oCyl = new FeatureCylinder { Axis = eAxis.Value, BaseMm = aBase, LengthMm = fLen, DiameterMm = fDia };
        }

        FeatureAccess? oAccess = null;
        if (o.TryGetProperty("access", out JsonElement oAcc) && oAcc.ValueKind == JsonValueKind.Object)
        {
            UnknownKeys(oAcc, $"{strWhere}.access", Err, "direction", "depth_mm", "section_mm", "source");
            Axis? eDir = null;
            if (oAcc.TryGetProperty("direction", out JsonElement oDir) && oDir.ValueKind != JsonValueKind.Null)
            {
                eDir = AxisExt.OParse(StrOrNull(oAcc, "direction"));
                if (eDir is null)
                    Err($"{strWhere}: access.direction must be ±x/±y/±z or null");
            }
            double? fDepth = null;
            if (oAcc.TryGetProperty("depth_mm", out JsonElement oDep) && oDep.ValueKind != JsonValueKind.Null)
            {
                if (oDep.ValueKind != JsonValueKind.Number || oDep.GetDouble() <= 0)
                    Err($"{strWhere}: access.depth_mm must be positive or null");
                else
                    fDepth = oDep.GetDouble();
            }
            double[]? aSection = null;
            if (oAcc.TryGetProperty("section_mm", out JsonElement oSec))
            {
                if (oSec.ValueKind != JsonValueKind.Array || oSec.GetArrayLength() != 2
                    || oSec.EnumerateArray().Any(e => e.ValueKind != JsonValueKind.Number || e.GetDouble() <= 0))
                    Err($"{strWhere}: access.section_mm must be two positive numbers");
                else
                    aSection = [.. oSec.EnumerateArray().Select(e => e.GetDouble())];
            }
            string strAccSource = StrOrNull(oAcc, "source") ?? "";
            if (string.IsNullOrWhiteSpace(strAccSource))
                Err($"{strWhere}: access has no source");
            NoSiyuan(strAccSource, $"{strWhere}.access.source", Err);
            oAccess = new FeatureAccess { Direction = eDir, DepthMm = fDepth, SectionMm = aSection, Source = strAccSource };
        }
        else if (s_aAccessKinds.Contains(strKind))
        {
            Err($"{strWhere}: a {strKind} must declare access (null direction/depth = unknown)");
        }

        return new PartFeature
        {
            Id = strId,
            Kind = strKind,
            MinMm = aMin,
            MaxMm = aMax,
            Cylinder = oCyl,
            Source = strSource,
            Access = oAccess,
        };
    }

    private static PartEntry? OParse(
        string strId, string strRel, JsonElement oRoot, JsonElement oEnv, byte[] abFile, List<string> aErrors)
    {
        int nBefore = aErrors.Count;

        if (oEnv.ValueKind != JsonValueKind.Object)
        {
            aErrors.Add($"{strId}: envelope_mm must be an object");
            return null;
        }

        foreach (JsonProperty oProp in oEnv.EnumerateObject())
        {
            if (oProp.Name is not ("x" or "y" or "z" or "tolerance_mm" or "source"))
                aErrors.Add($"{strId}: envelope_mm has unknown key '{oProp.Name}'");
        }

        double FAxis(string strAxis)
        {
            if (!oEnv.TryGetProperty(strAxis, out JsonElement o) || o.ValueKind != JsonValueKind.Number)
            {
                aErrors.Add($"{strId}: envelope_mm.{strAxis} missing or not a number — absent means unknown, never zero");
                return double.NaN;
            }
            double f = o.GetDouble();
            if (f <= 0)
                aErrors.Add($"{strId}: envelope_mm.{strAxis} must be positive");
            return f;
        }

        double fX = FAxis("x"), fY = FAxis("y"), fZ = FAxis("z");

        double? fTolerance = null;
        if (oEnv.TryGetProperty("tolerance_mm", out JsonElement oTol))
        {
            if (oTol.ValueKind != JsonValueKind.Number || oTol.GetDouble() <= 0)
                aErrors.Add($"{strId}: envelope_mm.tolerance_mm must be a positive number when present");
            else
                fTolerance = oTol.GetDouble();
        }

        string strCitation = "";
        string? strUrl = null, strRetrieved = null;
        if (oEnv.TryGetProperty("source", out JsonElement oSource) && oSource.ValueKind == JsonValueKind.Object)
        {
            strCitation = oSource.TryGetProperty("citation", out JsonElement oCit) && oCit.ValueKind == JsonValueKind.String
                ? oCit.GetString()! : "";
            strUrl = oSource.TryGetProperty("url", out JsonElement oUrl) && oUrl.ValueKind == JsonValueKind.String
                ? oUrl.GetString() : null;
            strRetrieved = oSource.TryGetProperty("retrieved", out JsonElement oRet) && oRet.ValueKind == JsonValueKind.String
                ? oRet.GetString() : null;
        }
        if (string.IsNullOrWhiteSpace(strCitation))
        {
            aErrors.Add(
                $"{strId}: envelope_mm has no citation of its own — the entry-level source does not cover it " +
                "(OpenPartsCore ADR-0006; uncited values are invalid, ADR-0006)");
        }
        else if ((DataStore.StrSiyuanReference(strCitation) ?? DataStore.StrSiyuanReference(strUrl)) is { } strSiyuan)
        {
            aErrors.Add($"{strId}: envelope_mm citation references SiYuan ({strSiyuan}): a projection is never a source (OpenKnowledgeCore ADR-0001)");
        }

        if (aErrors.Count > nBefore)
            return null;

        string strName = oRoot.TryGetProperty("name", out JsonElement oName) && oName.ValueKind == JsonValueKind.String
            ? oName.GetString()! : strId;
        string? strDescription = oRoot.TryGetProperty("description", out JsonElement oDesc) && oDesc.ValueKind == JsonValueKind.String
            ? oDesc.GetString() : null;

        return new PartEntry
        {
            Id = strId,
            Name = strName,
            Description = strDescription,
            EnvelopeMm = new EnvelopeMm { X = fX, Y = fY, Z = fZ },
            ToleranceMm = fTolerance,
            Source = new SourceCitation { Citation = strCitation, Url = strUrl, Retrieved = strRetrieved },
            FileSha256 = Convert.ToHexStringLower(SHA256.HashData(abFile)),
        };
    }
}

/// <summary>
/// Resolves a checkout's HEAD commit by reading <c>.git</c> directly, so
/// provenance does not depend on a git executable being on PATH. Handles a
/// detached HEAD, a symbolic ref under <c>refs/</c>, packed refs, and a
/// worktree's <c>.git</c> file. Returns null when none of those apply.
/// </summary>
public static class GitHead
{
    public static string? StrResolve(string strRepoDir)
    {
        try
        {
            string strGit = Path.Combine(strRepoDir, ".git");
            if (File.Exists(strGit))
            {
                // Worktree or submodule: ".git" is a file pointing at the real dir.
                string strLine = File.ReadAllText(strGit).Trim();
                const string strPrefix = "gitdir: ";
                if (!strLine.StartsWith(strPrefix, StringComparison.Ordinal))
                    return null;
                strGit = Path.GetFullPath(Path.Combine(strRepoDir, strLine[strPrefix.Length..]));
            }
            if (!Directory.Exists(strGit))
                return null;

            string strHead = File.ReadAllText(Path.Combine(strGit, "HEAD")).Trim();
            if (!strHead.StartsWith("ref: ", StringComparison.Ordinal))
                return StrIfSha(strHead);

            string strRef = strHead[5..];
            // A worktree's HEAD lives in its own gitdir but refs live in the common dir.
            string strCommon = strGit;
            string strCommonFile = Path.Combine(strGit, "commondir");
            if (File.Exists(strCommonFile))
                strCommon = Path.GetFullPath(Path.Combine(strGit, File.ReadAllText(strCommonFile).Trim()));

            string strLoose = Path.Combine(strCommon, strRef.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(strLoose))
                return StrIfSha(File.ReadAllText(strLoose).Trim());

            string strPacked = Path.Combine(strCommon, "packed-refs");
            if (File.Exists(strPacked))
            {
                foreach (string strLine in File.ReadLines(strPacked))
                {
                    if (strLine.Length > 41 && strLine[40] == ' ' && strLine[41..].Trim() == strRef)
                        return StrIfSha(strLine[..40]);
                }
            }
            return null;
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    internal static string? StrIfSha(string s)
        => s.Length == 40 && s.All(Uri.IsHexDigit) ? s.ToLowerInvariant() : null;
}
