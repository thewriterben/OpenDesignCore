using System.Reflection;

namespace OpenDesignCore.Tests;

/// <summary>
/// Calls the executable's own entry point, which top-level statements compile
/// to a method taking the argument array and returning the exit code.
/// </summary>
/// <remarks>
/// It swaps <see cref="Console.Out"/> and <see cref="Console.Error"/>, which
/// are process-global, so a test class that uses it belongs in
/// <see cref="ProcessEnvironmentCollection"/>.
/// </remarks>
internal static class CommandLineRunner
{
    public static (int nExit, string strOut, string strError) Run(params string[] aArgs)
    {
        MethodInfo oEntry = typeof(VoxelOption).Assembly.EntryPoint
            ?? throw new InvalidOperationException("The OpenDesignCore assembly has no entry point.");

        TextWriter oSavedOut = Console.Out;
        TextWriter oSavedError = Console.Error;
        using StringWriter oOut = new();
        using StringWriter oError = new();
        Console.SetOut(oOut);
        Console.SetError(oError);
        try
        {
            object? oExit = oEntry.Invoke(null, new object[] { aArgs });
            return ((int)oExit!, oOut.ToString(), oError.ToString());
        }
        finally
        {
            Console.SetOut(oSavedOut);
            Console.SetError(oSavedError);
        }
    }
}
