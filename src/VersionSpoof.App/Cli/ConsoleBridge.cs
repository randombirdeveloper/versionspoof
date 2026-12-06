using System.Runtime.InteropServices;

namespace VersionSpoof.App.Cli;

internal sealed class ConsoleBridge : IDisposable
{
    private const uint AttachParentProcess = 0xFFFFFFFF;
    private bool _allocated;

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AttachConsole(uint dwProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AllocConsole();

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool FreeConsole();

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
