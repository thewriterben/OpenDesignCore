using System.Text.RegularExpressions;
using Xunit;

namespace OpenDesignCore.Tests;

/// <summary>
/// The words after a command (ADR-0030): a command reads the options it
/// declares, and refuses, with exit code 2 and before it does anything, an
/// option it does not have, an option given twice, an option with no value
/// and a word that is no option.
///
/// <para>
/// Measured at <c>a202f171</c>, before this rule, with
/// <c>run-calibration-block</c>: <c>--xmm 30</c> and a trailing <c>--x-mm</c>
/// each built the default 40 mm block and exited 0, <c>--x-mm 30 --x-mm 50</c>
/// built the 50 mm one, a trailing word was ignored, and
/// <c>--artifacts --ledger</c> wrote the artifact into a folder named
/// <c>--ledger</c>.
/// </para>
///
/// <para>
/// In the process-environment collection because the tests that go through
/// the entry point swap <see cref="Console.Out"/> and <see cref="Console.Error"/>.
/// </para>
/// </summary>
[Collection(ProcessEnvironmentCollection.StrName)]
public sealed partial class CommandOptionsTests : IDisposable
{
    private readonly string _strTempDir = Directory.CreateTempSubdirectory("odc-options-").FullName;

    public void Dispose() => Directory.Delete(_strTempDir, recursive: true);

    public static TheoryData<string> Commands => [.. CommandOptions.Commands];

    private static (bool bRead, CommandOptions? oRead, string strError) Read(params string[] aArgs)
    {
        using StringWriter oError = new();
        bool bRead = CommandOptions.BTryRead(aArgs, oError, out CommandOptions? oRead);
        return (bRead, oRead, oError.ToString().TrimEnd('\r', '\n'));
    }

    // ---- what is read ---------------------------------------------------

    [Fact]
    public void DeclaredOptions_AreReadByName_InAnyOrder()
    {
        (bool bRead, CommandOptions? oRead, string strError) = Read(
            "run-calibration-block", "--voxel-mm", "0.2", "--x-mm", "30", "--instrument-accuracy-mm", "0.02");

        Assert.True(bRead, strError);
        Assert.Equal("", strError);
        Assert.Equal(
            new Dictionary<string, string> { ["voxel-mm"] = "0.2", ["x-mm"] = "30", ["instrument-accuracy-mm"] = "0.02" },
            oRead!.Values);
        Assert.Null(oRead.LeadingFolder);
    }

    /// <summary>
    /// Only a word that begins with <c>--</c> is refused as a value. A
    /// negative number begins with one dash, and an empty word is a value the
    /// number rule then refuses in its own words.
    /// </summary>
    [Theory]
    [InlineData("-5")]
    [InlineData("-")]
    [InlineData("")]
    [InlineData("a b")]
    [InlineData("x--y")]
    public void AValueThatDoesNotBeginWithTwoDashes_IsTaken(string strValue)
    {
        (bool bRead, CommandOptions? oRead, string strError) = Read("run-calibration-block", "--x-mm", strValue);

        Assert.True(bRead, strError);
        Assert.Equal(strValue, oRead!.Values["x-mm"]);
    }

    [Fact]
    public void ACommandWithNoWordsAfterIt_ReadsNothing_AndIsNotRefused()
    {
        foreach (string strCommand in CommandOptions.Commands)
        {
            (bool bRead, CommandOptions? oRead, string strError) = Read(strCommand);

            Assert.True(bRead, strError);
            Assert.Empty(oRead!.Values);
        }
    }

    // ---- an option the command does not have -----------------------------

    /// <summary>
    /// Every command refuses a name it does not declare, through the entry
    /// point, in one line that lists what it does take.
    /// </summary>
    [Theory]
    [MemberData(nameof(Commands))]
    public void AnOptionTheCommandDoesNotHave_IsRefusedWithExitCode2_ByEveryCommand(string strCommand)
    {
        (int nExit, string strOut, string strError) = CommandLineRunner.Run(strCommand, "--no-such-option", "1");

        Assert.Equal(2, nExit);
        Assert.Equal("", strOut);
        string strLine = Assert.Single(strError.Split('\n', StringSplitOptions.RemoveEmptyEntries)).TrimEnd('\r');
        Assert.StartsWith($"{strCommand} has no option \"--no-such-option\". Its options are: --", strLine);
        foreach (string strOption in CommandOptions.OptionsOf(strCommand))
            Assert.Contains($"--{strOption}", strLine);
        Assert.EndsWith(
            "Nothing was run: an option the command does not read would be ignored, "
            + "and the command would use its default in place of the value given.",
            strLine);
    }

    /// <summary>
    /// A declared name in another spelling is offered: <c>_</c>, <c>-</c> and
    /// case are ignored, as the MCP server does for an argument (ADR-0029).
    /// </summary>
    [Theory]
    [InlineData("run-calibration-block", "--xmm", "--x-mm")]
    [InlineData("run-calibration-block", "--X-MM", "--x-mm")]
    [InlineData("run-calibration-block", "--x_mm", "--x-mm")]
    [InlineData("run-enclosure", "--clearance_mm", "--clearance-mm")]
    [InlineData("run-enclosure", "--clearanceMm", "--clearance-mm")]
    [InlineData("handoff", "--Offline", "--offline")]
    public void ADeclaredNameInAnotherSpelling_IsOffered(string strCommand, string strGiven, string strMeant)
    {
        (bool bRead, _, string strError) = Read(strCommand, strGiven, "1");

        Assert.False(bRead);
        Assert.StartsWith($"{strCommand} has no option \"{strGiven}\" (did you mean {strMeant}?). Its options are: ", strError);
    }

    /// <summary>A name that is only near a declared one is refused with no guess.</summary>
    [Theory]
    [InlineData("run-calibration-block", "--x-m")]
    [InlineData("run-calibration-block", "--xy-mm")]
    [InlineData("run-enclosure", "--clearance")]
    [InlineData("run-enclosure", "--")]
    public void ANameThatIsOnlyNear_IsRefusedWithoutASuggestion(string strCommand, string strGiven)
    {
        (bool bRead, _, string strError) = Read(strCommand, strGiven, "1");

        Assert.False(bRead);
        Assert.StartsWith($"{strCommand} has no option \"{strGiven}\". Its options are: ", strError);
        Assert.DoesNotContain("did you mean", strError);
    }

    /// <summary>An option another command has is not this command's.</summary>
    [Fact]
    public void AnOptionOfAnotherCommand_IsRefused()
    {
        (bool bRead, _, string strError) = Read("render-thumbnail", "--run", "1", "--volume-tol-pct", "2");

        Assert.False(bRead);
        Assert.StartsWith("render-thumbnail has no option \"--volume-tol-pct\". ", strError);
    }

    [Fact]
    public void ANameAndValueJoinedByAnEqualsSign_IsRefused_AndToldToUseTwoWords()
    {
        (bool bRead, _, string strError) = Read("run-calibration-block", "--x-mm=30");

        Assert.False(bRead);
        Assert.StartsWith(
            "run-calibration-block has no option \"--x-mm=30\" "
            + "(write --x-mm and its value as two words, without =). Its options are: ",
            strError);
    }

    /// <summary>
    /// A flag has no value to write as a second word, so the two-word advice
    /// would send the caller to a second refusal.
    /// </summary>
    [Fact]
    public void AFlagJoinedToAValueByAnEqualsSign_IsRefused_AndToldTheFlagTakesNoValue()
    {
        (bool bRead, _, string strError) = Read("handoff", "--run", "1", "--stage", "s", "--offline=true");

        Assert.False(bRead);
        Assert.StartsWith(
            "handoff has no option \"--offline=true\" (--offline takes no value: write it alone). "
            + "Its options are: ",
            strError);
    }

    /// <summary>
    /// A word from the caller is shown as a JSON string and cut at
    /// <see cref="NameSpelling.NMaxShownLength"/>, so that a line break in it
    /// cannot start a second line and a very long one cannot fill the screen.
    /// </summary>
    [Fact]
    public void AGivenWord_IsShownEscapedAndCut()
    {
        (_, _, string strBreak) = Read("run-enclosure", "--a\nrun-enclosure has no option", "1");
        Assert.DoesNotContain('\n', strBreak);
        Assert.StartsWith("run-enclosure has no option \"--a\\nrun-enclosure has no option\". ", strBreak);

        string strLong = "--" + new string('x', 200);
        (_, _, string strCut) = Read("run-enclosure", strLong, "1");
        Assert.StartsWith(
            $"run-enclosure has no option \"{strLong[..NameSpelling.NMaxShownLength]}...\". ", strCut);
    }

    // ---- twice, no value, no option --------------------------------------

    [Fact]
    public void AnOptionGivenTwice_IsRefused_EvenWithTheSameValue()
    {
        (bool bDiffer, _, string strDiffer) = Read("run-calibration-block", "--x-mm", "30", "--y-mm", "50", "--x-mm", "50");
        (bool bSame, _, string strSame) = Read("run-calibration-block", "--x-mm", "30", "--x-mm", "30");
        (bool bFlag, _, string strFlag) = Read("handoff", "--offline", "--run", "1", "--offline");

        Assert.False(bDiffer);
        Assert.False(bSame);
        Assert.False(bFlag);
        Assert.Equal("--x-mm is given twice. Nothing was run: an option is given once.", strDiffer);
        Assert.Equal(strDiffer, strSame);
        Assert.Equal("--offline is given twice. Nothing was run: an option is given once.", strFlag);
    }

    [Fact]
    public void AnOptionThatIsTheLastWord_IsRefusedAsHavingNoValue()
    {
        (bool bRead, _, string strError) = Read("run-calibration-block", "--voxel-mm", "0.2", "--x-mm");

        Assert.False(bRead);
        Assert.Equal("--x-mm needs a value and is the last word. Nothing was run.", strError);
    }

    /// <summary>
    /// Until 2026-12-21 <c>--artifacts --ledger</c> took <c>--ledger</c> as
    /// the artifact folder's name and wrote there.
    /// </summary>
    [Fact]
    public void AnOptionFollowedByAnotherOption_IsRefusedAsHavingNoValue()
    {
        (bool bRead, _, string strError) = Read("run-calibration-block", "--artifacts", "--ledger", "l.db");

        Assert.False(bRead);
        Assert.Equal(
            "--artifacts needs a value, and the word after it is \"--ledger\": a value does not begin with --. "
            + "Nothing was run.",
            strError);
    }

    [Theory]
    [InlineData("stray")]
    [InlineData("-x")]
    [InlineData("")]
    public void AWordThatIsNoOption_IsRefused_WhereverItStands(string strWord)
    {
        string strExpected = $"Unexpected argument {NameSpelling.StrShown(strWord)}. "
            + "run-calibration-block takes options only: a name that begins with --, then its value. "
            + "Nothing was run.";

        (bool bFirst, _, string strFirst) = Read("run-calibration-block", strWord, "--x-mm", "30");
        (bool bLast, _, string strLast) = Read("run-calibration-block", "--x-mm", "30", strWord);

        Assert.False(bFirst);
        Assert.False(bLast);
        Assert.Equal(strExpected, strFirst);
        Assert.Equal(strExpected, strLast);
    }

    /// <summary>
    /// Each kind of refusal, through the entry point, leaves the artifact
    /// store and the ledger unmade: the command stopped before its run.
    /// </summary>
    [Theory]
    [InlineData("--xmm", "30")]
    [InlineData("--x-mm", "30", "--x-mm", "50")]
    [InlineData("--x-mm", "30", "stray")]
    [InlineData("--x-mm", "--y-mm", "30")]
    [InlineData("--x-mm")]
    public void ARefusedCommandLine_ExitsWith2_AndWritesNothing(params string[] aFault)
    {
        string strStore = Path.Combine(_strTempDir, "store");
        string[] aArgs =
        [
            "run-calibration-block", "--instrument-accuracy-mm", "0.02", "--voxel-mm", "0.2",
            "--artifacts", Path.Combine(strStore, "artifacts"), "--ledger", Path.Combine(strStore, "ledger.db"),
            .. aFault,
        ];

        (int nExit, string strOut, string strError) = CommandLineRunner.Run(aArgs);

        Assert.Equal(2, nExit);
        Assert.Equal("", strOut);
        Assert.Contains("Nothing was run", strError);
        Assert.False(Directory.Exists(strStore));
    }

    // ---- handoff's flag ---------------------------------------------------

    [Fact]
    public void Offline_IsAFlag_ReadWithNoValue_WhereverItStands()
    {
        (bool bLast, CommandOptions? oLast, string strLast) = Read("handoff", "--run", "1", "--stage", "s", "--offline");
        (bool bFirst, CommandOptions? oFirst, string strFirst) = Read("handoff", "--offline", "--run", "1", "--stage", "s");
        (bool bAbsent, CommandOptions? oAbsent, string strAbsent) = Read("handoff", "--run", "1", "--stage", "s");

        Assert.True(bLast, strLast);
        Assert.True(bFirst, strFirst);
        Assert.True(bAbsent, strAbsent);
        Assert.True(oLast!.BFlag("offline"));
        Assert.True(oFirst!.BFlag("offline"));
        Assert.False(oAbsent!.BFlag("offline"));
        Assert.Equal(oAbsent.Values, oFirst.Values);
        Assert.DoesNotContain("offline", oFirst.Values.Keys);
    }

    /// <summary>
    /// Until 2026-12-21 <c>handoff --offline yes</c> stored <c>yes</c> as the
    /// option's value, left offline off, and went on to contact the studio.
    /// Refused through the entry point, it contacts nothing.
    /// </summary>
    [Fact]
    public void Offline_GivenAValue_IsRefusedBeforeAnythingIsContacted()
    {
        (int nExit, string strOut, string strError) = CommandLineRunner.Run(
            "handoff", "--run", "1", "--stage", Path.Combine(_strTempDir, "stage"), "--offline", "yes");

        Assert.Equal(2, nExit);
        Assert.Equal("", strOut);
        Assert.Equal("Unexpected argument \"yes\". --offline takes no value. Nothing was run.", strError.TrimEnd());
        Assert.Empty(Directory.EnumerateFileSystemEntries(_strTempDir));
    }

    // ---- validate-data's folder ------------------------------------------

    [Fact]
    public void ValidateData_TakesOneFolder_AsItsFirstWord()
    {
        (bool bBoth, CommandOptions? oBoth, string strBoth) = Read("validate-data", "some/data", "--parts", "some/parts");
        (bool bOption, CommandOptions? oOption, string strOption) = Read("validate-data", "--parts", "some/parts");

        Assert.True(bBoth, strBoth);
        Assert.True(bOption, strOption);
        Assert.Equal("some/data", oBoth!.LeadingFolder);
        Assert.Equal("some/parts", oBoth.Values["parts"]);
        Assert.Null(oOption!.LeadingFolder);
        Assert.Equal("some/parts", oOption.Values["parts"]);
    }

    /// <summary>
    /// Until 2026-12-21 <c>validate-data</c> ignored every word but its first
    /// and <c>--parts</c>, and a <c>--parts</c> with no value fell back to the
    /// default registry without a word: the check passed against a registry
    /// the caller had not named.
    /// </summary>
    [Theory]
    [InlineData("validate-data has no option \"--partz\". ", "--partz", "x")]
    [InlineData("--parts needs a value and is the last word. ", "data", "--parts")]
    [InlineData("Unexpected argument \"second\". validate-data takes one folder, as its first word, and then options. ", "data", "second")]
    [InlineData("Unexpected argument \"data\". validate-data takes one folder, as its first word, and then options. ", "--parts", "p", "data")]
    public void ValidateData_RefusesWhatItUsedToIgnore(string strStart, params string[] aWords)
    {
        (int nExit, string strOut, string strError) = CommandLineRunner.Run(["validate-data", .. aWords]);

        Assert.Equal(2, nExit);
        Assert.Equal("", strOut);
        Assert.StartsWith(strStart, strError);
        Assert.Contains("Nothing was run", strError);
    }

    /// <summary>Only the one command takes a folder: for the others a first word that is no option is refused.</summary>
    [Fact]
    public void OnlyValidateData_TakesALeadingFolder()
    {
        foreach (string strCommand in CommandOptions.Commands.Where(strCommand => strCommand != "validate-data"))
        {
            (bool bRead, _, string strError) = Read(strCommand, "data");

            Assert.False(bRead);
            Assert.StartsWith($"Unexpected argument \"data\". {strCommand} takes options only", strError);
        }
    }

    // ---- the declared names against the usage text and the code ------------

    /// <summary>
    /// The usage text and the reader give a command the same options. A name
    /// in the usage text that the reader lacks would be documented and
    /// refused; one the reader has and the usage text lacks would be read and
    /// undocumented, as <c>compare --scan-accuracy-mm</c> was until 2026-12-21.
    /// </summary>
    [Fact]
    public void TheUsageText_ListsForEachCommand_ExactlyTheOptionsItDeclares()
    {
        (_, string strUsage, _) = CommandLineRunner.Run();

        Dictionary<string, SortedSet<string>> oListed = [];
        string? strCommand = null;
        foreach (string strLine in strUsage.Split('\n').Select(strLine => strLine.TrimEnd('\r')))
        {
            Match oHead = UsageHead().Match(strLine);
            if (oHead.Success)
            {
                strCommand = oHead.Groups[1].Value;
                oListed[strCommand] = new(StringComparer.Ordinal);
            }
            else if (strCommand is not null && strLine.Length == 0)
            {
                break; // the notes under the commands are not any command's options
            }
            if (strCommand is not null)
            {
                foreach (Match oOption in OptionWord().Matches(strLine))
                    oListed[strCommand].Add(oOption.Groups[1].Value);
            }
        }

        Assert.Equal(CommandOptions.Commands.Order(StringComparer.Ordinal), oListed.Keys.Order(StringComparer.Ordinal));
        foreach (string strDeclaring in CommandOptions.Commands)
        {
            Assert.Equal(
                CommandOptions.OptionsOf(strDeclaring).Order(StringComparer.Ordinal),
                oListed[strDeclaring]);
        }
    }

    /// <summary>
    /// A declared option the command never reads would be accepted and then
    /// ignored, which is the fault this rule exists to remove; a read of a
    /// name that is not declared could never be given. This reads
    /// <c>Program.cs</c> and checks both ways, command by command.
    /// </summary>
    /// <remarks>
    /// It shows that the name stands in the command's block as a whole string
    /// (<c>--voxel-mm</c> is read inside <see cref="VoxelOption"/>, so there it
    /// looks for the call). It does not show that the value reaches the model,
    /// nor that every path through the block reads the name: <c>compare</c>
    /// declares the options of both its forms, and each form reads its own.
    /// The cases found so far of an option given on a path that does not read
    /// it are refused by the command and tested below; ADR-0030 lists them.
    /// </remarks>
    [Fact]
    public void EveryDeclaredOption_IsReadByItsCommand_AndNothingElseIs()
    {
        string strProgram = File.ReadAllText(
            Path.Combine(TestRegistry.StrRepoRoot(), "src", "OpenDesignCore", "Program.cs"));
        MatchCollection aHeads = CommandBlockHead().Matches(strProgram);
        int nUsage = strProgram.IndexOf("Console.WriteLine(\"usage: OpenDesignCore", StringComparison.Ordinal);
        Assert.True(nUsage > 0);

        Assert.Equal(
            CommandOptions.Commands.Order(StringComparer.Ordinal),
            aHeads.Select(oHead => oHead.Groups[1].Value).Order(StringComparer.Ordinal));

        for (int i = 0; i < aHeads.Count; i++)
        {
            string strCommand = aHeads[i].Groups[1].Value;
            string strBlock = strProgram[aHeads[i].Index..(i + 1 < aHeads.Count ? aHeads[i + 1].Index : nUsage)];
            IReadOnlyList<string> aDeclared = CommandOptions.OptionsOf(strCommand);

            Assert.Contains("CommandOptions.BTryRead(args, Console.Error, out", strBlock);

            HashSet<string> oInBlock = [.. NameLiteral().Matches(strBlock).Select(oName => oName.Groups[1].Value)];
            if (strBlock.Contains("VoxelOption.BTryRead(", StringComparison.Ordinal))
                oInBlock.Add("voxel-mm");
            Assert.DoesNotContain(aDeclared, strName => !oInBlock.Contains(strName));

            IEnumerable<string> aRead = DirectRead().Matches(strBlock).Select(oRead => oRead.Groups[1].Value);
            Assert.DoesNotContain(aRead, strName => !aDeclared.Contains(strName));
        }
    }

    /// <summary>
    /// A scale reference that is refused is a fault in the command line, and
    /// `run-cradle` now answers it with 2 as `compare` does. Until 2026-12-21
    /// each of these returned 1, the code for a run that was made and failed
    /// (measured on the build before the change). The scan file named here
    /// does not exist and no refusal says so: each is made before the run
    /// looks for it.
    /// </summary>
    [Theory]
    [InlineData("photogrammetry", "nonsense", "5", "A scale reference is written")]
    [InlineData("photogrammetry", "abc:block", "5", "'abc' is not a length in mm.")]
    [InlineData("metrology-scan", "10: ", null, "its description is empty")]
    [InlineData("photogrammetry", null, null, "Photogrammetry is scale-free by construction")]
    [InlineData("photogrammetry", null, "5", "Photogrammetry is scale-free by construction")]
    [InlineData("photogrammetry", "10:gauge block", null, "must also say what it spans")]
    [InlineData("cad-export", "10:gauge block", "5", "A measured span is only meaningful for photogrammetry")]
    [InlineData("cad-export", "10:gauge block", null, "A CAD export's units are authoritative")]
    public void RunCradle_RefusesAScaleReference_WithExitCode2_BeforeTheRun(
        string strOrigin, string? strScaleRef, string? strSpan, string strExpected)
    {
        string[] aScaleRef = strScaleRef is null ? [] : ["--scale-ref", strScaleRef];
        string[] aSpan = strSpan is null ? [] : ["--scale-ref-span", strSpan];

        (int nExit, string strOut, string strError) = CommandLineRunner.Run(
            [.. ACradleWithNoScan(strOrigin), .. aScaleRef, .. aSpan]);

        Assert.True(nExit == 2, $"exit {nExit}, stderr: {strError}");
        Assert.Contains(strExpected, strError);
        Assert.DoesNotContain("Scan file not found", strError);
        Assert.Equal("", strOut);
        Assert.Empty(Directory.EnumerateFileSystemEntries(_strTempDir));
    }

    /// <summary>
    /// The other side of the line: a command line with nothing wrong in it,
    /// whose run then fails, still returns 1.
    /// </summary>
    [Fact]
    public void RunCradle_WithAScanFileThatIsNotThere_StillReturns1()
    {
        (int nExit, _, string strError) = CommandLineRunner.Run(ACradleWithNoScan("metrology-scan"));

        Assert.True(nExit == 1, $"exit {nExit}, stderr: {strError}");
        Assert.Contains("Scan file not found", strError);
    }

    /// <summary>
    /// The clearance takes no default (ADR-0031). Until 2026-12-21 this line
    /// ran at 0.30 mm while the MCP tool ran the same scan at 0.40 mm.
    /// </summary>
    [Fact]
    public void RunCradle_WithNoClearance_IsRefused_WithExitCode2_AndWritesNothing()
    {
        string[] aWhole = ACradleWithNoScan("metrology-scan");
        int nClearance = Array.IndexOf(aWhole, "--clearance-mm");
        Assert.True(nClearance >= 0);
        string[] aLine = [.. aWhole[..nClearance], .. aWhole[(nClearance + 2)..]];

        (int nExit, string strOut, string strError) = CommandLineRunner.Run(aLine);

        Assert.True(nExit == 2, $"exit {nExit}, stderr: {strError}");
        Assert.StartsWith("--clearance-mm is required", strError);
        Assert.Equal("", strOut);
        Assert.Empty(Directory.EnumerateFileSystemEntries(_strTempDir));
    }

    /// <summary>
    /// `--scale` given for photogrammetry is refused before the reference is
    /// read, so a line with both faults is answered with the `--scale` one.
    /// </summary>
    [Fact]
    public void RunCradle_WithAScaleForPhotogrammetry_RefusesTheScaleBeforeItReadsTheReference()
    {
        (int nExit, _, string strError) = CommandLineRunner.Run(
            [.. ACradleWithNoScan("photogrammetry"), "--scale", "2", "--scale-ref", "nonsense", "--scale-ref-span", "5"]);

        Assert.True(nExit == 2, $"exit {nExit}, stderr: {strError}");
        Assert.Contains("--scale is refused for photogrammetry", strError);
        Assert.DoesNotContain("A scale reference is written", strError);
        Assert.Empty(Directory.EnumerateFileSystemEntries(_strTempDir));
    }

    /// <summary>
    /// `compare` is two forms under one name, and an option of the other form
    /// is refused. Until 2026-12-21 each of these was accepted and the report
    /// was the same with the option as without it (measured on the build
    /// before the change, with a real design file). The design file named
    /// here does not exist and no refusal says so: each is made before the
    /// run looks for it.
    /// </summary>
    [Theory]
    [InlineData("measured", "--scan-origin", "metrology-scan", "--scan-origin is given with --measured, which does not use it")]
    [InlineData("measured", "--scale-ref", "10:gauge block", "--scale-ref is given with --measured, which does not use it")]
    [InlineData("measured", "--scale-ref-span", "5", "--scale-ref-span is given with --measured, which does not use it")]
    [InlineData("scan", "--nominal-step-z-mm", "4", "--nominal-step-z-mm is given with --scan, which does not use it")]
    public void Compare_RefusesAnOptionOfItsOtherForm(string strForm, string strOption, string strValue, string strExpected)
    {
        (int nExit, string strOut, string strError) = CommandLineRunner.Run(
            [.. ACompareWithNoDesign(strForm), strOption, strValue]);

        Assert.True(nExit == 2, $"exit {nExit}, stderr: {strError}");
        Assert.StartsWith(strExpected, strError);
        Assert.Contains("Nothing was run: an option the command would not use is refused, not ignored.", strError);
        Assert.Equal("", strOut);
        Assert.Empty(Directory.EnumerateFileSystemEntries(_strTempDir));
    }

    /// <summary>
    /// The span is carried by the reference, so a span with no reference went
    /// nowhere: until 2026-12-21 the cradle and the report were the same with
    /// it as without it (measured). Both commands that read a scan refuse it.
    /// </summary>
    [Theory]
    [InlineData("run-cradle", "metrology-scan")]
    [InlineData("run-cradle", "cad-export")]
    [InlineData("compare", "metrology-scan")]
    [InlineData("compare", "cad-export")]
    public void ASpanWithNoReference_IsRefused(string strCommand, string strOrigin)
    {
        string[] aLine = strCommand == "run-cradle" ? ACradleWithNoScan(strOrigin) : ACompareWithNoDesign("scan", strOrigin);

        (int nExit, string strOut, string strError) = CommandLineRunner.Run([.. aLine, "--scale-ref-span", "5"]);

        Assert.True(nExit == 2, $"exit {nExit}, stderr: {strError}");
        Assert.StartsWith("--scale-ref-span is given without --scale-ref, so it would not be used", strError);
        Assert.Equal("", strOut);
        Assert.Empty(Directory.EnumerateFileSystemEntries(_strTempDir));
    }

    /// <summary>
    /// Photogrammetry with no reference has an older and more exact refusal,
    /// and a span beside it does not change the answer: the span is asked
    /// about after the scale reference's own check. The same case for
    /// <c>run-cradle</c> is a line of the theory further down.
    /// </summary>
    [Fact]
    public void Compare_PhotogrammetryWithASpanAndNoReference_KeepsItsOlderRefusal()
    {
        (int nExit, string strOut, string strError) = CommandLineRunner.Run(
            [.. ACompareWithNoDesign("scan", "photogrammetry"), "--scale-ref-span", "5"]);

        Assert.True(nExit == 2, $"exit {nExit}, stderr: {strError}");
        Assert.StartsWith("Photogrammetry is scale-free by construction", strError);
        Assert.DoesNotContain("--scale-ref-span is given without --scale-ref", strError);
        Assert.Equal("", strOut);
        Assert.Empty(Directory.EnumerateFileSystemEntries(_strTempDir));
    }

    /// <summary>
    /// The other side of the line: each form with its own options and nothing
    /// of the other's is not refused here. It gets as far as the design file,
    /// which is not there, and that is a failed run (1), not a refused line.
    /// </summary>
    [Theory]
    [InlineData("measured")]
    [InlineData("scan")]
    public void Compare_WithOnlyItsOwnFormsOptions_IsNotRefused(string strForm)
    {
        string[] aOwn = strForm == "measured"
            ? ["--nominal-step-z-mm", "4"]
            : ["--scale-ref", "10:gauge block"];

        (int nExit, _, string strError) = CommandLineRunner.Run([.. ACompareWithNoDesign(strForm), .. aOwn]);

        Assert.True(nExit == 1, $"exit {nExit}, stderr: {strError}");
        Assert.DoesNotContain("Nothing was run", strError);
    }

    /// <summary>
    /// A comparison records one accuracy. Until 2026-12-21 the instrument's was
    /// used whenever it was given and the scan's was dropped, on either form
    /// (measured), so a caller could read a verdict made with the other figure.
    /// </summary>
    [Theory]
    [InlineData("measured")]
    [InlineData("scan")]
    public void Compare_RefusesASecondAccuracy(string strForm)
    {
        string[] aLine = [.. ACompareWithNoDesign(strForm), "--scan-accuracy-mm", "0.5"];
        if (strForm == "scan")
            aLine = [.. aLine, "--instrument-accuracy-mm", "0.02"];

        AssertRefusedAsUnused("--scan-accuracy-mm is given with --instrument-accuracy-mm", aLine);
    }

    /// <summary>
    /// Either accuracy alone is read, whichever form the line takes, so
    /// neither is refused: the line fails on the design that is not there.
    /// </summary>
    [Theory]
    [InlineData("measured", "--instrument-accuracy-mm")]
    [InlineData("measured", "--scan-accuracy-mm")]
    [InlineData("scan", "--instrument-accuracy-mm")]
    [InlineData("scan", "--scan-accuracy-mm")]
    public void Compare_WithOneAccuracy_IsNotRefused(string strForm, string strAccuracy)
    {
        string[] aLine = strForm == "measured"
            ? [.. AMeasuredWithNoDesign("39.86x59.79x25.10"), strAccuracy, "0.5"]
            : [.. ACompareWithNoDesign("scan"), strAccuracy, "0.5"];

        (int nExit, _, string strError) = CommandLineRunner.Run(aLine);

        Assert.True(nExit == 1, $"exit {nExit}, stderr: {strError}");
        Assert.Contains("no-such-design.stl", strError);
    }

    /// <summary>
    /// The shelf's nominal height separates the two Z readings of a stepped
    /// block. With three dimensions there is one Z reading and nothing to
    /// separate: until 2026-12-21 the height was dropped (measured). Zero is a
    /// value given like any other.
    /// </summary>
    [Theory]
    [InlineData("4")]
    [InlineData("0")]
    public void Compare_RefusesAShelfHeight_WithThreeDimensions(string strHeight) =>
        AssertRefusedAsUnused(
            "--nominal-step-z-mm is given with three measured dimensions, which do not use it",
            [.. AMeasuredWithNoDesign("39.86x59.79x25.10"), "--nominal-step-z-mm", strHeight]);

    /// <summary>
    /// The count of dimensions decides, not the count of readings: a dimension
    /// may hold several, and three dimensions of two readings each are three.
    /// </summary>
    [Fact]
    public void Compare_CountsDimensions_NotReadings() =>
        AssertRefusedAsUnused(
            "--nominal-step-z-mm is given with three measured dimensions, which do not use it",
            [.. AMeasuredWithNoDesign("39.86,39.88x59.79,59.80x25.10,25.11"), "--nominal-step-z-mm", "4"]);

    /// <summary>
    /// Everything the proposal reads and the calculation does not. Until
    /// 2026-12-21 a line with one of these and no profile recorded its
    /// compensation, sent nothing and did not say so (measured).
    /// </summary>
    [Theory]
    [InlineData("--machines", "machines.json")]
    [InlineData("--machine-id", "k2-plus")]
    [InlineData("--gcode", "part.gcode")]
    [InlineData("--studio", "http://localhost:1")]
    public void Compensate_RefusesAProposalsOption_WithNoProfile(string strOption, string strValue) =>
        AssertRefusedAsUnused(
            $"{strOption} is given without --propose-to-profile, so it would not be used",
            [.. ACompensateWithNoComparison(), strOption, strValue]);

    /// <summary>
    /// With a profile named, and with none of the four, the line is not
    /// refused: it fails on the comparison that is not in the store.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Compensate_WithTheOptionsItsLineUses_IsNotRefused(bool bPropose)
    {
        string[] aPropose =
        [
            "--propose-to-profile", "pla", "--machines", "machines.json", "--machine-id", "k2-plus",
            "--gcode", "part.gcode", "--studio", "http://localhost:1",
        ];

        (int nExit, _, string strError) = CommandLineRunner.Run(
            [.. ACompensateWithNoComparison(), .. bPropose ? aPropose : []]);

        Assert.True(nExit == 1, $"exit {nExit}, stderr: {strError}");
        Assert.StartsWith("No comparison record 000000000000", strError);
    }

    /// <summary>
    /// An offline handoff contacts no studio, so an address beside
    /// <c>--offline</c> named one the handoff never reached: until 2026-12-21
    /// it was dropped (measured). Refused before the stage folder is made.
    /// </summary>
    [Fact]
    public void Handoff_Offline_RefusesAStudio() =>
        AssertRefusedAsUnused(
            "--studio is given with --offline, which does not use it",
            [
                "handoff", "--run", "1", "--stage", Path.Combine(_strTempDir, "stage"),
                "--offline", "--studio", "http://localhost:1",
                "--artifacts", Path.Combine(_strTempDir, "artifacts"), "--ledger", Path.Combine(_strTempDir, "ledger.db"),
            ]);

    private void AssertRefusedAsUnused(string strExpected, string[] aLine)
    {
        (int nExit, string strOut, string strError) = CommandLineRunner.Run(aLine);

        Assert.True(nExit == 2, $"exit {nExit}, stderr: {strError}");
        Assert.StartsWith(strExpected, strError);
        Assert.EndsWith("Nothing was run: an option the command would not use is refused, not ignored.", strError.TrimEnd());
        Assert.Equal("", strOut);
        Assert.Empty(Directory.EnumerateFileSystemEntries(_strTempDir));
    }

    private string[] AMeasuredWithNoDesign(string strMeasured) =>
    [
        "compare", "--design", Path.Combine(_strTempDir, "no-such-design.stl"), "--units", "mm",
        "--voxel-mm", "0.2", "--material", "pla", "--measured", strMeasured,
        "--artifacts", Path.Combine(_strTempDir, "artifacts"), "--ledger", Path.Combine(_strTempDir, "ledger.db"),
    ];

    private string[] ACompensateWithNoComparison() =>
    [
        "compensate", "--comparison", new string('0', 64), "--max-axis-spread-pct", "0.15",
        "--artifacts", Path.Combine(_strTempDir, "artifacts"), "--ledger", Path.Combine(_strTempDir, "ledger.db"),
    ];

    private string[] ACompareWithNoDesign(string strForm, string strOrigin = "metrology-scan") =>
    [
        "compare", "--design", Path.Combine(_strTempDir, "no-such-design.stl"), "--units", "mm",
        "--voxel-mm", "0.2", "--material", "pla",
        .. strForm == "measured"
            ? (string[])["--measured", "39.86x59.79x4.05x25.10", "--instrument-accuracy-mm", "0.02"]
            : ["--scan", Path.Combine(_strTempDir, "no-such-scan.stl"), "--scan-origin", strOrigin],
        "--artifacts", Path.Combine(_strTempDir, "artifacts"), "--ledger", Path.Combine(_strTempDir, "ledger.db"),
    ];

    private string[] ACradleWithNoScan(string strOrigin) =>
    [
        "run-cradle", "--stl", Path.Combine(_strTempDir, "no-such-scan.stl"), "--units", "mm",
        "--voxel-mm", "0.3", "--clearance-mm", "0.3", "--scan-origin", strOrigin,
        "--artifacts", Path.Combine(_strTempDir, "artifacts"), "--ledger", Path.Combine(_strTempDir, "ledger.db"),
    ];

    [GeneratedRegex(@"^(?:usage:|      ) OpenDesignCore ([a-z-]+) ")]
    private static partial Regex UsageHead();

    [GeneratedRegex(@"--([a-z][a-z0-9-]*)")]
    private static partial Regex OptionWord();

    [GeneratedRegex(@"^if \(args is \[""([a-z-]+)"", \.\.\]\)", RegexOptions.Multiline)]
    private static partial Regex CommandBlockHead();

    [GeneratedRegex(@"""([a-z][a-z0-9-]*)""")]
    private static partial Regex NameLiteral();

    [GeneratedRegex(@"(?:TryGetValue|GetValueOrDefault|ContainsKey|BFlag|oNumbers\.\w+)\(\s*""([a-z][a-z0-9-]*)""")]
    private static partial Regex DirectRead();
}
