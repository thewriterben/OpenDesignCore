using Xunit;

namespace OpenDesignCore.Tests;

/// <summary>
/// What the executable does with its first word: the usage text when there
/// is none or it asks for help, and a refusal when it is not a command.
///
/// <para>
/// In the process-environment collection because the tests swap
/// <see cref="Console.Out"/> and <see cref="Console.Error"/>.
/// </para>
/// </summary>
[Collection(ProcessEnvironmentCollection.StrName)]
public sealed class CommandDispatchTests
{
    private static readonly string[] s_aCommands =
    [
        "validate-data", "run-enclosure", "run-cradle", "run-calibration-block", "run-lens-gauge",
        "run-camera-mount", "run-sensor-node-enclosure", "run-module-plate", "compare", "compensate",
        "handoff", "verify-artifact", "render-thumbnail",
    ];

    /// <summary>
    /// The usage text names every command the executable dispatches. Until
    /// 2026-12-20 it left out <c>run-camera-mount</c> and
    /// <c>run-sensor-node-enclosure</c>.
    /// </summary>
    [Theory]
    [InlineData]
    [InlineData("help")]
    [InlineData("--help")]
    [InlineData("-h")]
    public void WithNoCommand_OrARequestForHelp_TheUsageTextNamesEveryCommand(params string[] aArgs)
    {
        (int nExit, string strOut, string strError) = CommandLineRunner.Run(aArgs);

        Assert.Equal(0, nExit);
        Assert.Equal("", strError);
        foreach (string strCommand in s_aCommands)
            Assert.Contains($"OpenDesignCore {strCommand} ", strOut);
    }

    /// <summary>
    /// Until 2026-12-20 a first word that is no command printed the usage
    /// text and returned 0, so a script that mistyped a command saw success.
    /// </summary>
    [Theory]
    [InlineData("run-enclosre", "--voxel-mm", "0.3")]
    [InlineData("Run-Enclosure", "--voxel-mm", "0.3")] // commands are matched exactly
    [InlineData("--voxel-mm", "0.3")]
    [InlineData("")]
    public void AFirstWordThatIsNotACommand_IsRefusedWithExitCode2(params string[] aArgs)
    {
        (int nExit, string strOut, string strError) = CommandLineRunner.Run(aArgs);

        Assert.Equal(2, nExit);
        Assert.Equal($"Unknown command '{aArgs[0]}'. The usage text lists the commands.", strError.TrimEnd());
        Assert.Contains("usage: OpenDesignCore validate-data", strOut);
    }

    /// <summary>
    /// Every name the usage text gives is a command: none of them reaches the
    /// refusal above. Each is called with no options, which every command
    /// answers before it runs anything.
    /// </summary>
    [Fact]
    public void EveryCommandInTheUsageText_IsDispatched()
    {
        foreach (string strCommand in s_aCommands)
        {
            // validate-data needs a folder to read; one that is not there is refused with exit 1.
            string[] aArgs = strCommand == "validate-data"
                ? [strCommand, Path.Combine(Path.GetTempPath(), "odc-no-such-data-folder")]
                : [strCommand];
            (_, _, string strError) = CommandLineRunner.Run(aArgs);

            Assert.DoesNotContain("Unknown command", strError);
            Assert.NotEqual("", strError);
        }
    }
}
