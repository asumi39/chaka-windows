using System.IO.Pipes;
using System.Text;
using System.Text.Json;

namespace Chaka.CoreClient;

/// <summary>
/// Named Pipe JSON-RPC v1 transport connecting Chaka.App to Chaka.Service.
/// </summary>
public sealed class NamedPipeTransport(string pipeName = "chaka-core")
{
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);

    public async Task<TResult> CallAsync<TParams, TResult>(
        string method,
        TParams? @params = default,
        CancellationToken ct = default)
    {
        await using var client = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
        await client.ConnectAsync(ct);

        var req = new RpcRequest<TParams>(Guid.NewGuid().ToString("N"), ProtocolV1.Version, method, @params);
        var payload = JsonSerializer.Serialize(req, JsonOpts) + "\n";

        using var writer = new StreamWriter(client, new UTF8Encoding(false), leaveOpen: true) { AutoFlush = true };
        using var reader = new StreamReader(client, Encoding.UTF8, leaveOpen: true);

        await writer.WriteLineAsync(payload.TrimEnd('\n'));
        var line = await reader.ReadLineAsync(ct)
            ?? throw new IOException("Empty response from chaka-daemon pipe.");

        var resp = JsonSerializer.Deserialize<RpcResponse<TResult>>(line, JsonOpts)
            ?? throw new IOException("Invalid JSON-RPC response.");
        if (resp.Error is not null)
            throw new InvalidOperationException($"{resp.Error.Code}: {resp.Error.Message}");
        return resp.Result ?? throw new IOException("Missing result in JSON-RPC response.");
    }
}
