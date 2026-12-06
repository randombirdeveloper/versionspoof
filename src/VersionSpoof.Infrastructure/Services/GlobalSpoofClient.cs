using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using VersionSpoof.Core.Interfaces;
using VersionSpoof.Core.Models;

namespace VersionSpoof.Infrastructure.Services;

public sealed class GlobalSpoofClient : IGlobalSpoofController
{
    public const string PipeName = "VersionSpoof.Global.v1";

    public async Task<GlobalSpoofResponse> ExecuteAsync(GlobalSpoofRequest request, CancellationToken cancellationToken = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        using var pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
        await pipe.ConnectAsync(3000, timeout.Token).ConfigureAwait(false);
        using var writer = new StreamWriter(pipe, new UTF8Encoding(false), leaveOpen: true) { AutoFlush = true };
        using var reader = new StreamReader(pipe, Encoding.UTF8, leaveOpen: true);
        await writer.WriteLineAsync(JsonSerializer.Serialize(request).AsMemory(), timeout.Token).ConfigureAwait(false);
        var response = await reader.ReadLineAsync(timeout.Token).ConfigureAwait(false);
        return JsonSerializer.Deserialize<GlobalSpoofResponse>(response ?? string.Empty)
            ?? throw new IOException(PipeName);
    }
}
