using System.Text.Json;
using System.Text.RegularExpressions;
using OpenDesignCore.Data;
using OpenDesignCore.Mcp;
using OpenDesignCore.Provenance;
using PicoGK;
using Xunit;

namespace OpenDesignCore.Tests;

/// <summary>
/// The <c>commit</c> a provenance sidecar records is the commit the build was
/// made from, on both routes (ADR-0032).
/// </summary>
/// <remarks>
/// Until 2026-12-21 the command line recorded <c>git rev-parse HEAD</c> of the
/// folder it was started in (another repository's commit when started there,
/// <c>unknown</c> outside any), and the MCP server recorded the word
/// <c>mcp</c>.
/// </remarks>
[Collection(ProcessEnvironmentCollection.StrName)]
public sealed class BuildCommitTests : IDisposable
{
    private const string StrSha = "0123456789abcdef0123456789abcdef01234567";

    private readonly string _strPrevDir = Environment.CurrentDirectory;
    private readonly string _strPrevRoot = Environment.GetEnvironmentVariable("ODC_ROOT") ?? "";
    private readonly string _strPrevRegistry = Environment.GetEnvironmentVariable(PartsRegistry.StrEnvVar) ?? "";
    private readonly string _strTempDir =
        Directory.CreateTempSubdirectory("odc-build-commit-tests").FullName;

    public void Dispose()
    {
        // First: a process cannot delete the folder it is in.
        Environment.CurrentDirectory = _strPrevDir;
        Environment.SetEnvironmentVariable("ODC_ROOT", _strPrevRoot.Length > 0 ? _strPrevRoot : null);
        Environment.SetEnvironmentVariable(
            PartsRegistry.StrEnvVar, _strPrevRegistry.Length > 0 ? _strPrevRegistry : null);
        Directory.Delete(_strTempDir, recursive: true);
    }

    [Theory]
    [InlineData("0.1.0+" + StrSha, StrSha)]
    [InlineData("0.1.0+0123456789ABCDEF0123456789ABCDEF01234567", StrSha)] // recorded in lowercase
    [InlineData("0.1.0", BuildCommit.StrUnknown)] // a build from a tree with no .git
    [InlineData(null, BuildCommit.StrUnknown)]
    [InlineData("", BuildCommit.StrUnknown)]
    [InlineData("0.1.0+", BuildCommit.StrUnknown)]
    [InlineData("0.1.0+01234567", BuildCommit.StrUnknown)] // a short hash is not a commit
    [InlineData("0.1.0+" + StrSha + "0", BuildCommit.StrUnknown)]
    [InlineData("0.1.0+g123456789abcdef0123456789abcdef01234567", BuildCommit.StrUnknown)]
    [InlineData("0.1.0+local." + StrSha, BuildCommit.StrUnknown)]
    [InlineData("0.1.0+" + StrSha + "+dirty", BuildCommit.StrUnknown)]
    [InlineData(StrSha, BuildCommit.StrUnknown)] // no version in front of it
    [InlineData("0.1.0-rc.1+" + StrSha, StrSha)] // a pre-release version
    [InlineData("0.1.0+" + StrSha + "0123456789abcdef01234567", BuildCommit.StrUnknown)] // 64 characters
    public void TheCommit_IsTheFortyHexCharactersAfterThePlus_OrUnknown(string? strVersion, string strExpected)
    {
        Assert.Equal(strExpected, BuildCommit.StrFromInformationalVersion(strVersion));
    }

    /// <summary>
    /// Nothing in this repository asks the SDK to stamp the commit: it does so
    /// by default. If that default is lost, every sidecar would say
    /// <c>unknown</c> and nothing else would fail, so this test does. A build
    /// from a tree with no <c>.git</c> is the one case where <c>unknown</c>
    /// is right.
    /// </summary>
    [Fact]
    public void ThisBuild_CarriesTheCommitOfTheCheckoutItWasBuiltIn()
    {
        string strHead = GitHead.StrResolve(TestRegistry.StrRepoRoot()) ?? BuildCommit.StrUnknown;

        Assert.True(
            strHead == BuildCommit.StrCurrent,
            $"The build is stamped '{BuildCommit.StrCurrent}' and the checkout's HEAD is '{strHead}'. " +
            "Build again if HEAD moved since the last build.");
    }

    [Fact]
    public void TheSameEnclosureRun_WritesTheSameProvenanceOverMcpAndOnTheCommandLine()
    {
        string strRegistry = TestRegistry.StrWrite(Path.Combine(_strTempDir, "OpenPartsCore"));
        string strMcpRoot = Path.Combine(_strTempDir, "mcp");
        string strDataDir = Path.Combine(strMcpRoot, "data");
        CopyDirectory(Path.Combine(TestRegistry.StrRepoRoot(), "data"), strDataDir);
        Environment.SetEnvironmentVariable("ODC_ROOT", strMcpRoot);
        Environment.SetEnvironmentVariable(PartsRegistry.StrEnvVar, strRegistry);

        using JsonDocument oMcpRun = JsonDocument.Parse(
            OdcTools.RunEnclosure(TestRegistry.StrFixtureId, voxelMm: 0.5));

        AssertTheCommandLineWritesTheSameSidecar(
            oMcpRun,
            "run-enclosure", "--voxel-mm", "0.5", "--part", TestRegistry.StrFixtureId,
            "--data", strDataDir, "--parts", strRegistry);
    }

    [Fact]
    public void TheSameCradleRun_WritesTheSameProvenanceOverMcpAndOnTheCommandLine()
    {
        string strMcpRoot = Path.Combine(_strTempDir, "mcp");
        Directory.CreateDirectory(strMcpRoot);
        string strScan = Path.Combine(strMcpRoot, "scan.stl");
        // The scan CradleRunTests uses: an 8 mm sphere, meshed by PicoGK.
        using (OdcLibrary oLib = new(0.4f))
        {
            Voxels voxSphere = Voxels.voxSphere(oLib, new System.Numerics.Vector3(0, 0, 0), 8.0f);
            voxSphere.mshAsMesh().SaveToStlFile(strScan, Mesh.EStlUnit.MM);
        }
        Environment.SetEnvironmentVariable("ODC_ROOT", strMcpRoot);

        using JsonDocument oMcpRun = JsonDocument.Parse(OdcTools.RunCradle(
            "scan.stl", units: "mm", voxelMm: 0.4, clearanceMm: 0.4, scanOrigin: "metrology-scan"));

        AssertTheCommandLineWritesTheSameSidecar(
            oMcpRun,
            "run-cradle", "--stl", strScan, "--units", "mm", "--voxel-mm", "0.4",
            "--clearance-mm", "0.4", "--scan-origin", "metrology-scan");
    }

    /// <summary>
    /// Runs the command line from a temp folder and compares its sidecar with
    /// the one the MCP run wrote. The folder matters: this suite runs inside
    /// the checkout, where a command line that asked git again would get the
    /// build's own commit and pass. From a folder outside the checkout it
    /// would record <c>unknown</c> or another repository's commit.
    /// </summary>
    private void AssertTheCommandLineWritesTheSameSidecar(JsonDocument oMcpRun, params string[] aArgs)
    {
        string strMcpSidecar = OdcTools.GetProvenance(oMcpRun.RootElement.GetProperty("run_id").GetInt64());

        string strCliDir = Path.Combine(_strTempDir, "cli");
        Directory.CreateDirectory(strCliDir);
        string strCliArtifacts = Path.Combine(strCliDir, "artifacts");
        Environment.CurrentDirectory = strCliDir;
        (int nExit, string strOut, string strError) = CommandLineRunner.Run(
            [.. aArgs, "--artifacts", strCliArtifacts, "--ledger", Path.Combine(strCliDir, "ledger.db")]);
        Assert.True(nExit == 0, strError);
        Match oCliHash = Regex.Match(strOut, "provenance sha256:([0-9a-f]{64})");
        Assert.True(oCliHash.Success, strOut);
        string strCliSidecar = File.ReadAllText(
            ArtifactStore.StrPathFor(strCliArtifacts, oCliHash.Groups[1].Value, ".provenance.json"));

        using JsonDocument oSidecar = JsonDocument.Parse(strMcpSidecar);
        Assert.Equal(BuildCommit.StrCurrent, oSidecar.RootElement.GetProperty("commit").GetString());
        Assert.Equal(strMcpSidecar, strCliSidecar);
        Assert.Equal(
            oMcpRun.RootElement.GetProperty("provenance_sha256").GetString(), oCliHash.Groups[1].Value);
    }

    private static void CopyDirectory(string strFrom, string strTo)
    {
        Directory.CreateDirectory(strTo);
        foreach (string strFile in Directory.GetFiles(strFrom))
            File.Copy(strFile, Path.Combine(strTo, Path.GetFileName(strFile)));
        foreach (string strDir in Directory.GetDirectories(strFrom))
            CopyDirectory(strDir, Path.Combine(strTo, Path.GetFileName(strDir)));
    }
}
