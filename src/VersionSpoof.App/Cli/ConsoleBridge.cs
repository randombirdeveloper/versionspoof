using System.Runtime.InteropServices;

namespace VersionSpoof.App.Cli;

internal sealed partial class ConsoleBridge : IDisposable
{
    private const uint AttachParentProcess = 0xFFFFFFFF;
    private bool _allocated;

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AttachConsole(uint dwProcessId);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AllocConsole();

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool FreeConsole();

    public void EnsureAttached()
    {
        if (Console.IsOutputRedirected || Console.IsErrorRedirected)
        {
            return;
        }

        if (AttachConsole(AttachParentProcess))
        {
            return;
        }

        if (AllocConsole())
        {
            _allocated = true;
        }
    }

    public void Dispose()
    {
        if (_allocated)
        {
            FreeConsole();
            _allocated = false;
        }
    }
}
