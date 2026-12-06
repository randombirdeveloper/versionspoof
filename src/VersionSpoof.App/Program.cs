using System.Text;
using VersionSpoof.App.Cli;
using VersionSpoof.App.Composition;
using VersionSpoof.App.Services;

namespace VersionSpoof.App;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length == 2 && args[0] == ElevatedGlobalController.RelayArgument)
        {
            return ElevatedGlobalController.RunRelayAsync(args[1]).GetAwaiter().GetResult();
        }
        if (args.Length == 2 && args[0] == ElevatedCleanupController.RelayArgument)
        {
            return ElevatedCleanupController.RunRelayAsync(args[1]).GetAwaiter().GetResult();
        }
        var bootstrapper = new AppBootstrapper();

        if (args.Length > 0)
        {
            using var consoleBridge = new ConsoleBridge();
            consoleBridge.EnsureAttached();
            try
            {
                Console.OutputEncoding = new UTF8Encoding(false);
            }
            catch
            {
            }

            var exitCode = bootstrapper.CliRunner.Run(args);
            Console.Out.Flush();
            Console.Error.Flush();
            return exitCode;
        }

        var app = new App(bootstrapper);
        return app.Run();
    }
}
