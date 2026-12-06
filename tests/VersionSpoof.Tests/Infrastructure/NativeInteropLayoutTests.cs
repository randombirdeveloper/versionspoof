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
    public unsafe void NativeGlobalProtocolStructsMatchCppAbiLayout()
    {
        Assert.Equal(2u, GlobalProtocolConstants.PolicyVersion);
        Assert.Equal(5992, Marshal.SizeOf<NativeSpoofConfig>());
        Assert.Equal(6512, Marshal.SizeOf<NativeGlobalAppRuleEntry>());
        Assert.Equal(520, (int)Marshal.OffsetOf<NativeGlobalAppRuleEntry>(nameof(NativeGlobalAppRuleEntry.Config)));

        NativeGlobalSharedPolicy policy = default;
        var policyBase = (byte*)&policy;
        Assert.Equal(145568, sizeof(NativeGlobalSharedPolicy));
        Assert.Equal(16, (int)((byte*)&policy.Sequence - policyBase));
        Assert.Equal(24, (int)((byte*)&policy.HeartbeatTickMs - policyBase));
        Assert.Equal(56, (int)((byte*)&policy.Config - policyBase));
        Assert.Equal(6048, (int)((byte*)policy.ExcludedPaths - policyBase));
        Assert.Equal(39328, (int)((byte*)policy.LauncherNames - policyBase));
        Assert.Equal(41376, (int)((byte*)&policy.AppRules - policyBase));

        Assert.Equal(32, Marshal.SizeOf<NativeBrokerInjectRequest>());
        Assert.Equal(16, Marshal.SizeOf<NativeBrokerInjectResponse>());

        Assert.Equal(7064, Marshal.SizeOf<NativeWorkerInjectRequest>());
        Assert.Equal(32, (int)Marshal.OffsetOf<NativeWorkerInjectRequest>(nameof(NativeWorkerInjectRequest.DllPath)));
        Assert.Equal(1072, (int)Marshal.OffsetOf<NativeWorkerInjectRequest>(nameof(NativeWorkerInjectRequest.Config)));
        Assert.Equal(16, Marshal.SizeOf<NativeWorkerInjectResponse>());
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
