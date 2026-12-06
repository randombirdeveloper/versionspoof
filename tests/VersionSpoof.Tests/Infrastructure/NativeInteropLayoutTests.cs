using System.Runtime.InteropServices;
using VersionSpoof.Infrastructure.Interop;
using Xunit;

namespace VersionSpoof.Tests.Infrastructure;

public sealed class NativeInteropLayoutTests
{
    [Fact]
    public void NativeLaunchConfigMatchesCppAbiSize()
    {
        Assert.Equal(8852, Marshal.SizeOf<NativeLaunchConfig>());
    }

    [Fact]
    public void NativeLaunchResultMatchesCppAbiSize()
    {
        Assert.Equal(20, Marshal.SizeOf<NativeLaunchResult>());
    }

    [Fact]
    public unsafe void CopyStringTruncatesAndNullTerminatesSafely()
    {
        var config = new NativeLaunchConfig();
        var oversized = new string('X', 200);

        NativeLaunchConfig.CopyString(config.ReleaseId, 32, oversized);

        var readBack = new string(config.ReleaseId);
        Assert.Equal(31, readBack.Length);
        Assert.Equal('\0', config.ReleaseId[31]);
    }
}
