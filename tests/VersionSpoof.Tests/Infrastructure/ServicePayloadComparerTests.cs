using System.IO;
using VersionSpoof.Infrastructure.Services;
using Xunit;

namespace VersionSpoof.Tests.Infrastructure;

public sealed class ServicePayloadComparerTests
{
    [Fact]
    public void SameSizeChangedBinaryRequiresServiceUpdate()
    {
        var root = Path.Combine(Path.GetTempPath(), "VersionSpoofTests", Guid.NewGuid().ToString("N"));
        var source = Directory.CreateDirectory(Path.Combine(root, "source"));
        var installed = Directory.CreateDirectory(Path.Combine(root, "installed"));
        try
        {
            File.WriteAllBytes(Path.Combine(source.FullName, "service.dll"), [1, 2, 3]);
            File.WriteAllBytes(Path.Combine(installed.FullName, "service.dll"), [1, 2, 3]);
            Assert.True(ServicePayloadComparer.Matches(source.FullName, installed.FullName, source.GetFiles()));
            File.WriteAllBytes(Path.Combine(installed.FullName, "service.dll"), [1, 2, 4]);
            Assert.False(ServicePayloadComparer.Matches(source.FullName, installed.FullName, source.GetFiles()));
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void MissingInstalledFileRequiresServiceUpdate()
    {
        var root = Path.Combine(Path.GetTempPath(), "VersionSpoofTests", Guid.NewGuid().ToString("N"));
        var source = Directory.CreateDirectory(Path.Combine(root, "source"));
        var installed = Directory.CreateDirectory(Path.Combine(root, "installed"));
        try
        {
            File.WriteAllBytes(Path.Combine(source.FullName, "service.dll"), [1, 2, 3]);
            Assert.False(ServicePayloadComparer.Matches(source.FullName, installed.FullName, source.GetFiles()));
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }
}
