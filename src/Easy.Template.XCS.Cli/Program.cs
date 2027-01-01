using System.Text;
using Easy.Template.XCS.Cli;

// easytemplate <command> ...: the command line; see Cli.cs for the commands.
// All text goes out as UTF-8, whatever the console's code page: JSON piped into another program must survive
// characters such as ñ or € (Windows would otherwise write them in the OEM code page).
var stdin = Console.OpenStandardInput();
var stdout = Console.OpenStandardOutput();
var stderr = Console.OpenStandardError();

// An interactive Windows console shows bytes in its own code page: switch it to UTF-8 while we print.
var restoreEncoding = OperatingSystem.IsWindows() && !Console.IsOutputRedirected ? ConsoleEncoding.SwitchToUtf8() : null;
try
{
    return Cli.Run(args, new CliConsole(stdin, stdout, stderr));
}
finally
{
    restoreEncoding?.Invoke();
}

/// <summary>Switches an interactive console to UTF-8 output and back.</summary>
internal static class ConsoleEncoding
{
    public static Action? SwitchToUtf8()
    {
        try
        {
            var previous = Console.OutputEncoding;
            Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
            return () =>
            {
                try
                {
                    Console.OutputEncoding = previous;
                }
                catch (IOException)
                {
                    // The console went away; nothing to restore.
                }
            };
        }
        catch (IOException)
        {
            return null;
        }
    }
}
