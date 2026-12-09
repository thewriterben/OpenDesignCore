using System.Text;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using OpenDesignCore.Mcp;
using OpenDesignCore.Provenance;
using OpenDesignCore.Runs;
using Xunit;

namespace OpenDesignCore.Tests;

/// <summary>
/// The printer filename is the one value a handoff's caller still names, now
/// that the address is the operator's (ADR-0025). A human approves it by
/// reading it and a printer host is then handed it, so it may neither hide
/// characters from that reader nor point outside the folder it is relative to.
/// It is refused before anything is staged or sent, and the reason reaches the
/// caller.
/// </summary>
[Collection(ProcessEnvironmentCollection.StrName)]
public sealed class PrinterFilenameTests : IDisposable
{
    private const string StrPrint = "The filename to print";
    private const string StrUpload = "The filename to upload";
    private const string StrAccepted =
        """{"confirmation_id":"abc123def456","will_run":"Start printing 'part.gcode'"}""";

    private readonly string? _strPrevRoot = Environment.GetEnvironmentVariable("ODC_ROOT");
    private readonly string? _strPrevStudio = Environment.GetEnvironmentVariable(StudioConfig.StrEnvStudioUrl);
    private readonly string _strRoot = Directory.CreateTempSubdirectory("odc-printer-filename").FullName;

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("ODC_ROOT", _strPrevRoot);
        Environment.SetEnvironmentVariable(StudioConfig.StrEnvStudioUrl, _strPrevStudio);
        Directory.Delete(_strRoot, recursive: true);
    }

    private string StrArtifactsDir => Path.Combine(_strRoot, "artifacts");
    private string StrLedgerPath => Path.Combine(_strRoot, "ledger.db");
    private string StrStageDir => Path.Combine(_strRoot, "stage");

    /// <summary>A run row with its artifact and sidecar, laid out as the MCP server reads them under ODC_ROOT.</summary>
    private long NSeedRun()
    {
        string strArtifact = ArtifactStore.StrStore(StrArtifactsDir, Encoding.ASCII.GetBytes("fake-stl-bytes"), ".stl");
        string strSidecar = ArtifactStore.StrStore(
            StrArtifactsDir, Encoding.ASCII.GetBytes("""{"schema":"odc/provenance/0.2"}"""), ".provenance.json");

        using Ledger oLedger = new(StrLedgerPath);
        return oLedger.NAppend(new RunRecord
        {
            CreatedUtc = "2026-12-09T00:00:00.0000000Z",
            Model = "enclosure-shell/0.1",
            VoxelSizeMm = "0.20",
            InputsJson = "{}",
            VersionsJson = "{}",
            ArtifactSha256 = strArtifact,
            ProvenanceSha256 = strSidecar,
            Passed = true,
        });
    }

    /// <summary>
    /// Names a printer host takes as meant: plain, in a subfolder, not ASCII,
    /// with spaces (one may open a folder's name, since only the whole name's
    /// start is stripped), with dots inside a name (which are not a ".."
    /// segment), with an apostrophe, close to a Windows device name without
    /// being one, or holding a character that folds (Unicode NFKC) into an
    /// ordinary name: 'ﬁ' into "fi", '½' into "1⁄2", whose U+2044 FRACTION
    /// SLASH is not '/'.
    /// </summary>
    [Theory]
    [InlineData("part.gcode")]
    [InlineData("jobs/part.gcode")]
    [InlineData("jobs/2026-12/part.v2.gcode")]
    [InlineData("Teil für Gehäuse.gcode")]
    [InlineData("jobs/ part.gcode")]
    [InlineData("part..gcode")]
    [InlineData("Ben's part.gcode")]
    [InlineData("null.gcode")]
    [InlineData("console/COM10.gcode")]
    [InlineData("ﬁle.gcode")]
    [InlineData("part ½.gcode")]
    public void AnOrdinaryNameIsAccepted(string strName)
    {
        PrinterFilename.Check(strName, StrPrint);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\u00A0")]
    public void ABlankNameIsRefused(string strName)
    {
        HandoffException oEx = Assert.Throws<HandoffException>(() => PrinterFilename.Check(strName, StrPrint));

        Assert.Contains("' is refused: it is blank.", oEx.Message);
    }

    /// <summary>
    /// A character the dashboard's reader cannot see as itself is refused, and
    /// the message shows it as &lt;U+XXXX&gt; rather than passing it on to the
    /// terminal or log that prints the message.
    /// </summary>
    [Theory]
    [InlineData("part.gcode\nFIRMWARE_RESTART", "part.gcode<U+000A>FIRMWARE_RESTART", "U+000A, a control character")]
    [InlineData("part.gcode\r", "part.gcode<U+000D>", "U+000D, a control character")]
    [InlineData("\u001B[2Jpart.gcode", "<U+001B>[2Jpart.gcode", "U+001B, a control character")]
    [InlineData("\u202Eedocg.efas", "<U+202E>edocg.efas", "U+202E, a format character")]
    [InlineData("part\u200B.gcode", "part<U+200B>.gcode", "U+200B, a format character")]
    [InlineData("part.gcode\U000E0041", "part.gcode<U+E0041>", "U+E0041, a format character")] // a tag character, beyond the BMP
    [InlineData("part\u2028.gcode", "part<U+2028>.gcode", "U+2028, a line break")]
    [InlineData("part\uE000.gcode", "part<U+E000>.gcode", "U+E000, a private-use character")]
    [InlineData("part\u0378.gcode", "part<U+0378>.gcode", "U+0378, a code point Unicode has not assigned")]
    [InlineData("part.gcode\u00a0", "part.gcode<U+00A0>", "U+00A0, a space other than U+0020, which looks like an ordinary space but is not one")]
    [InlineData("..\u00a0/printer.cfg", "..<U+00A0>/printer.cfg", "U+00A0, a space other than U+0020")]
    [InlineData("part\u2009.gcode", "part<U+2009>.gcode", "U+2009, a space other than U+0020")]
    [InlineData("part\u3000.gcode", "part<U+3000>.gcode", "U+3000, a space other than U+0020")]
    [InlineData("part\ufe0f.gcode", "part<U+FE0F>.gcode", "U+FE0F, a default-ignorable character, which shows as nothing on its own")]
    [InlineData("part\u3164.gcode", "part<U+3164>.gcode", "U+3164, a default-ignorable character")]
    [InlineData("part.gcode\U000E0100", "part.gcode<U+E0100>", "U+E0100, a default-ignorable character")]
    [InlineData("part\u2800.gcode", "part<U+2800>.gcode", "U+2800, a blank braille cell, which shows as empty space")]
    public void AHiddenCharacterIsRefusedAndShownByItsCodePoint(string strName, string strShown, string strWhy)
    {
        HandoffException oEx = Assert.Throws<HandoffException>(() => PrinterFilename.Check(strName, StrPrint));

        Assert.StartsWith($"{StrPrint} '{strShown}' is refused: it contains {strWhy}", oEx.Message);
    }

    /// <summary>
    /// Half a surrogate pair is no character at all, so the dashboard and the
    /// printer host need not make the same thing of it. Built at run time
    /// because theory data would have to serialize it.
    /// </summary>
    [Fact]
    public void AnUnpairedSurrogateIsRefusedAndShownByItsCodeUnit()
    {
        string strName = "part" + '\uD800' + ".gcode";

        HandoffException oEx = Assert.Throws<HandoffException>(() => PrinterFilename.Check(strName, StrUpload));

        Assert.StartsWith($"{StrUpload} 'part<U+D800>.gcode' is refused: it contains U+D800, half of a surrogate pair", oEx.Message);
    }

    /// <summary>
    /// Shapes that reach outside the folder the name is relative to, on the
    /// printer host or on a studio running on Windows: rooted, drive-qualified,
    /// drive-relative, UNC, or climbing out with "..", by either separator.
    /// </summary>
    [Theory]
    [InlineData("/etc/passwd")]
    [InlineData("..")]
    [InlineData("../../printer.cfg")]
    [InlineData("jobs/../../printer.cfg")]
    [InlineData("C:/Windows/part.gcode")]
    [InlineData("C:part.gcode")] // relative to drive C's current folder, not to the staging folder
    [InlineData(@"\\server\share\part.gcode")]
    [InlineData(@"jobs\..\..\printer.cfg")]
    public void AShapeThatLeavesItsFolderIsRefused(string strName)
    {
        HandoffException oEx = Assert.Throws<HandoffException>(() => PrinterFilename.Check(strName, StrPrint));

        Assert.StartsWith($"{StrPrint} '{strName}' is refused: ", oEx.Message);
    }

    /// <summary>
    /// Shapes that stay inside the folder but are not the path a reader takes
    /// them for: a separator or stream that only Windows sees, a redundant or
    /// empty segment, a folder in place of a file, a trailing dot or space
    /// that Windows drops, so that "part.gcode." would open "part.gcode", a
    /// character Windows does not allow in a name, a leading space Klipper's
    /// M23 strips, a run of spaces a web page shows as one, or a Windows device
    /// name, which no file can have.
    /// </summary>
    [Theory]
    [InlineData(@"jobs\part.gcode", "it contains '\\'")]
    [InlineData("part.gcode:x", "it contains ':'")]
    [InlineData("jobs//part.gcode", "it has an empty segment")]
    [InlineData("jobs/", "it has an empty segment")]
    [InlineData("./part.gcode", "it has a '.' segment")]
    [InlineData("jobs/./part.gcode", "it has a '.' segment")]
    [InlineData("part.gcode.", "its segment 'part.gcode.' ends in '.'")]
    [InlineData("part.gcode ", "its segment 'part.gcode ' ends in ' '")]
    [InlineData("jobs./part.gcode", "its segment 'jobs.' ends in '.'")]
    [InlineData(".../part.gcode", "its segment '...' ends in '.'")]
    [InlineData("part<1>.gcode", "it contains '<'")]
    [InlineData("part>.gcode", "it contains '>'")]
    [InlineData("part\".gcode", "it contains '\"'")]
    [InlineData("a|b.gcode", "it contains '|'")]
    [InlineData("part?.gcode", "it contains '?'")]
    [InlineData("part*.gcode", "it contains '*'")]
    [InlineData(" part.gcode", "it starts with a space")]
    [InlineData("part  1.gcode", "it has two spaces in a row")]
    [InlineData("nul", "its segment 'nul' names the Windows device NUL")]
    [InlineData("jobs/NUL.gcode", "its segment 'NUL.gcode' names the Windows device NUL")]
    [InlineData("aux.tar.gz", "its segment 'aux.tar.gz' names the Windows device AUX")]
    [InlineData("con/part.gcode", "its segment 'con' names the Windows device CON")]
    [InlineData("Prn.gcode", "its segment 'Prn.gcode' names the Windows device PRN")]
    [InlineData("jobs/Com1.gcode", "its segment 'Com1.gcode' names the Windows device COM1")]
    [InlineData("lpt9", "its segment 'lpt9' names the Windows device LPT9")]
    [InlineData("COM³.gcode", "its segment 'COM³.gcode' names the Windows device COM³")]
    [InlineData("nul .gcode", "its segment 'nul .gcode' names the Windows device NUL")]
    [InlineData("conin$", "its segment 'conin$' names the Windows device CONIN$")]
    [InlineData("jobs/CONOUT$.gcode", "its segment 'CONOUT$.gcode' names the Windows device CONOUT$")]
    public void AShapeThatIsNotThePathItReadsAsIsRefused(string strName, string strWhy)
    {
        HandoffException oEx = Assert.Throws<HandoffException>(() => PrinterFilename.Check(strName, StrPrint));

        Assert.StartsWith($"{StrPrint} '{strName}' is refused: {strWhy}", oEx.Message);
    }

    /// <summary>The reason names the shape, so the caller knows what to change.</summary>
    [Theory]
    [InlineData("/etc/passwd", "it starts at the root, '/', instead of inside its folder")]
    [InlineData("jobs/../../printer.cfg", "its '..' segment climbs out of its folder")]
    [InlineData("C:part.gcode", "it contains ':', which Windows reads as a drive or a hidden stream")]
    [InlineData("part?.gcode", "it contains '?', which Windows does not allow in a file name")]
    [InlineData(" part.gcode", "it starts with a space, which a web page can hide and Klipper's M23 strips")]
    [InlineData("part  1.gcode", "it has two spaces in a row, which a web page shows as one")]
    [InlineData("jobs/nul", "its segment 'nul' names the Windows device NUL, not a file")]
    [InlineData("．．／printer.cfg", "it reads as '../printer.cfg' once its compatibility characters are folded (Unicode NFKC), and its '..' segment climbs out of its folder")]
    public void AShapeRefusalSaysWhatIsWrong(string strName, string strWhy)
    {
        HandoffException oEx = Assert.Throws<HandoffException>(() => PrinterFilename.Check(strName, StrPrint));

        Assert.Equal(
            $"{StrPrint} '{strName}' is refused: {strWhy}. Give a relative path such as 'part.gcode' or 'jobs/part.gcode'.",
            oEx.Message);
    }

    /// <summary>
    /// A character that folds (Unicode NFKC) into one the shape check refuses:
    /// fullwidth or small forms of '/', '\', ':', '?' and '.', the two-dot
    /// leader '‥', a device name in fullwidth letters. A component that folds
    /// it on the way would use a path other than the one approved, and a reader
    /// may take it for the folded form anyway.
    /// </summary>
    [Theory]
    [InlineData("．．／printer.cfg", "../printer.cfg", "its '..' segment climbs out of its folder")]
    [InlineData("‥/printer.cfg", "../printer.cfg", "its '..' segment climbs out of its folder")]
    [InlineData("jobs／..／printer.cfg", "jobs/../printer.cfg", "its '..' segment climbs out of its folder")]
    [InlineData("／etc/passwd", "/etc/passwd", "it starts at the root")]
    [InlineData("jobs＼part.gcode", "jobs\\part.gcode", "it contains '\\'")]
    [InlineData("C：part.gcode", "C:part.gcode", "it contains ':'")]
    [InlineData("part？.gcode", "part?.gcode", "it contains '?'")]
    [InlineData("ＮＵＬ.gcode", "NUL.gcode", "its segment 'NUL.gcode' names the Windows device NUL")]
    [InlineData("𝐍𝐔𝐋.gcode", "NUL.gcode", "its segment 'NUL.gcode' names the Windows device NUL")]
    [InlineData("part.gcode﹒", "part.gcode.", "its segment 'part.gcode.' ends in '.'")]
    public void ACharacterThatFoldsIntoARefusedShapeIsRefused(string strName, string strFolded, string strWhy)
    {
        HandoffException oEx = Assert.Throws<HandoffException>(() => PrinterFilename.Check(strName, StrPrint));

        Assert.StartsWith(
            $"{StrPrint} '{strName}' is refused: it reads as '{strFolded}' once its compatibility characters are folded (Unicode NFKC), and {strWhy}",
            oEx.Message);
    }

    /// <summary>
    /// The default-ignorable code points that are letters or marks, not format
    /// characters, so their category alone would pass them: each end of each
    /// range. A combining grapheme joiner, Hangul fillers, Khmer inherent
    /// vowels, Mongolian free variation selectors, and variation selectors in
    /// and beyond the BMP.
    /// </summary>
    [Theory]
    [InlineData(0x034F)]
    [InlineData(0x115F)]
    [InlineData(0x1160)]
    [InlineData(0x17B4)]
    [InlineData(0x17B5)]
    [InlineData(0x180B)]
    [InlineData(0x180D)]
    [InlineData(0x180F)]
    [InlineData(0x3164)]
    [InlineData(0xFE00)]
    [InlineData(0xFE0F)]
    [InlineData(0xFFA0)]
    [InlineData(0xE0100)]
    [InlineData(0xE01EF)]
    public void ADefaultIgnorableLetterOrMarkIsRefused(int nCodePoint)
    {
        string strName = "part" + char.ConvertFromUtf32(nCodePoint) + ".gcode";

        HandoffException oEx = Assert.Throws<HandoffException>(() => PrinterFilename.Check(strName, StrPrint));

        Assert.Contains($"it contains U+{nCodePoint:X4}, a default-ignorable character", oEx.Message);
    }

    /// <summary>
    /// The visible letters and marks just outside those ranges pass, so the
    /// table is no wider than Unicode's.
    /// </summary>
    [Theory]
    [InlineData(0x115E)]
    [InlineData(0x1161)]
    [InlineData(0x17B3)]
    [InlineData(0x17B6)]
    [InlineData(0xFE10)]
    [InlineData(0xFFA1)]
    public void ANeighbourOfADefaultIgnorableRangeIsAccepted(int nCodePoint)
    {
        PrinterFilename.Check("part" + char.ConvertFromUtf32(nCodePoint) + ".gcode", StrPrint);
    }

    /// <summary>
    /// The check runs before the run is even looked up: a refused name leaves
    /// no staged files, no handoff row, and no request at the studio. This
    /// covers the CLI's --upload too, which MCP does not expose.
    /// </summary>
    [Theory]
    [InlineData("../../printer.cfg", null, StrPrint)]
    [InlineData("part.gcode\nFIRMWARE_RESTART", null, StrPrint)]
    [InlineData(null, "../escape.gcode", StrUpload)]
    [InlineData(null, "part​.gcode", StrUpload)]
    public void ARefusedNameStagesNothingRecordsNothingAndSendsNothing(string? strPrint, string? strUpload, string strRole)
    {
        long nRunId = NSeedRun();
        using StudioHandoffTests.StudioStub oStudio = new(StrAccepted, 200);
        string strUrl = oStudio.StrUrl;

        HandoffException oEx = Assert.Throws<HandoffException>(() => StudioHandoff.Execute(
            StrArtifactsDir, StrLedgerPath, nRunId, StrStageDir, strUrl,
            strGcodeFilename: strPrint, bOffline: false, strUploadFilename: strUpload));

        Assert.StartsWith(strRole + " '", oEx.Message);
        Assert.True(oStudio.ARequests.Count == 0, "The studio was contacted.\n" + oStudio.StrDiagnose());
        Assert.False(Directory.Exists(StrStageDir), "A refused handoff staged files.");
        using Ledger oLedger = new(StrLedgerPath);
        Assert.Empty(oLedger.AHandoffs());
    }

    /// <summary>
    /// Through the wire: the caller receives the reason, not the SDK's bare
    /// "An error occurred invoking", because a caller told only that something
    /// failed cannot correct its call.
    /// </summary>
    [Theory]
    [InlineData("../../printer.cfg")]
    [InlineData("‮edocg.efas")] // shows as "safe.gcode" where bidi controls are honoured
    public async Task ARefusedNameReachesTheCallerWithItsReason_AndNothingIsStagedOrProposed(string strName)
    {
        long nRunId = NSeedRun();
        using StudioHandoffTests.StudioStub oStudio = new(StrAccepted, 200);
        Environment.SetEnvironmentVariable("ODC_ROOT", _strRoot);
        Environment.SetEnvironmentVariable(StudioConfig.StrEnvStudioUrl, oStudio.StrUrl);

        (McpClient oClient, Task oServerTask, CancellationTokenSource oCts) =
            await McpProtocolTests.OConnectAsync(bVerify: false);
        CallToolResult oResult;
        try
        {
            oResult = await oClient.CallToolAsync("handoff_to_studio", new Dictionary<string, object?>
            {
                ["runId"] = nRunId,
                ["stageDir"] = "stage",
                ["gcodeFilename"] = strName,
            });
        }
        finally
        {
            await oClient.DisposeAsync();
            oCts.Cancel();
            try { await oServerTask; } catch (OperationCanceledException) { }
        }

        string strText = string.Join("\n", oResult.Content.OfType<TextContentBlock>().Select(c => c.Text));
        Assert.True(oResult.IsError == true, "Expected a refusal, got:\n" + strText);
        Assert.Contains(StrPrint + " '", strText);
        Assert.Contains("' is refused: ", strText);
        Assert.True(oStudio.ARequests.Count == 0, "The studio was contacted.\n" + oStudio.StrDiagnose());
        Assert.False(Directory.Exists(StrStageDir), "A refused handoff staged files.");
    }
}
