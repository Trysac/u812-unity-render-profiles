namespace Trysac.UnityRenderProfiles.Command;

/// <summary>Entry point of the command-line tool.</summary>
internal static class Program
{
    /// <summary>Runs the command and returns its exit code.</summary>
    /// <param name="args">Arguments given on the command line.</param>
    /// <returns>The exit code documented in the README.</returns>
    private static int Main(string[] args)
    {
        // A redirected Windows console would otherwise use its own code page and break the JSON output.
        Console.OutputEncoding = new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        return Cli.Run(args, Console.Out, Console.Error);
    }
}
