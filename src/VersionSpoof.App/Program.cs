using System.Text;
using VersionSpoof.App.Cli;
using VersionSpoof.App.Composition;

namespace VersionSpoof.App;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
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
