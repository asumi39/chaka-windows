using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Chaka.CoreClient;

/// <summary>
/// Named Pipe JSON-RPC v1 transport connecting Chaka.App to the user-owned chaka-daemon.exe.
/// </summary>
public sealed class NamedPipeTransport(string pipeName = NamedPipeTransport.DefaultPipeName, int timeoutMs = 20000) : ICoreTransport
{
    public const string DefaultPipeName = "chaka-core";
    public const string DefaultPipePath = @"\\.\pipe\chaka-core";
    public const string KernelPipeName = "chaka-kernel";
    public const string KernelPipePath = @"\\.\pipe\chaka-kernel";

    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public string PipeName { get; private set; } = NormalizePipeName(pipeName);
    public int TimeoutMs { get; } = timeoutMs;

    public void SetPipeName(string name) => PipeName = NormalizePipeName(name);

    public static string NormalizePipeName(string raw)
    {
        const string prefix = @"\\.\pipe\";
        var trimmed = raw.Trim();
        return trimmed.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            ? trimmed[prefix.Length..]
            : trimmed;
    }

    public async Task<TResult> CallAsync<TParams, TResult>(
        string method,
        TParams? @params = default,
        CancellationToken ct = default)
    {
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(TimeoutMs);
        var token = timeoutCts.Token;

        await using var client = new NamedPipeClientStream(".", PipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
        await client.ConnectAsync(token).ConfigureAwait(false);

        var req = new RpcRequest<TParams>(Guid.NewGuid().ToString("N"), ProtocolV1.Version, method, @params);
        var payload = JsonSerializer.Serialize(req, JsonOpts);

        using var writer = new StreamWriter(client, new UTF8Encoding(false), leaveOpen: true) { AutoFlush = true };
        using var reader = new StreamReader(client, Encoding.UTF8, leaveOpen: true);

        await writer.WriteLineAsync(payload.AsMemory(), token).ConfigureAwait(false);
        var line = await reader.ReadLineAsync(token).ConfigureAwait(false)
            ?? throw new RpcException("empty_response", "chaka-daemon closed the pipe without responding.");

        var resp = JsonSerializer.Deserialize<RpcResponse<TResult>>(line, JsonOpts)
            ?? throw new RpcException("invalid_json", "Invalid JSON-RPC response from chaka-daemon.");
        if (resp.Error is not null)
            throw new RpcException(resp.Error.Code, resp.Error.Message);
        return resp.Result
            ?? throw new RpcException("empty_result", $"Daemon returned an empty result for {method}");
    }

    /// <summary>
    /// Synchronously requests core.shutdown so app exit waits for TUN, system proxy,
    /// and DNS cache cleanup even when connected to a reused daemon process.
    /// Returns true only when the daemon replied with a non-error JSON-RPC response.
    /// </summary>
    public static bool SendShutdownSync(string pipeName = DefaultPipeName, int timeoutMs = 12000) =>
        SendRawMethodSync(pipeName, "shutdown", "core.shutdown", timeoutMs);

    /// <summary>
    /// Synchronously asks ChakaKernelHelper to stop any active TUN session as a direct
    /// failsafe when chaka-daemon.exe timed out or was terminated unexpectedly.
    /// </summary>
    public static bool SendKernelStopSync(string pipeName = KernelPipeName, int timeoutMs = 5000) =>
        SendRawMethodSync(pipeName, "cleanup", "kernel.stop", timeoutMs);

    private static bool SendRawMethodSync(string pipeName, string id, string method, int timeoutMs)
    {
        var effectiveTimeout = Math.Max(100, timeoutMs);
        var normalized = NormalizePipeName(pipeName);
        var req = new RpcRequest<EmptyParams>(id, ProtocolV1.Version, method, null);
        var payload = JsonSerializer.Serialize(req, JsonOpts) + "\n";
        var bytes = Encoding.UTF8.GetBytes(payload);

        try
        {
            var task = Task.Run(async () =>
            {
                using var cts = new CancellationTokenSource(effectiveTimeout);
                var token = cts.Token;
                await using var client = new NamedPipeClientStream(".", normalized, PipeDirection.InOut, PipeOptions.Asynchronous);
                await client.ConnectAsync(Math.Min(effectiveTimeout, 1500), token).ConfigureAwait(false);
                await client.WriteAsync(bytes, token).ConfigureAwait(false);
                await client.FlushAsync(token).ConfigureAwait(false);
                using var reader = new StreamReader(client, Encoding.UTF8, leaveOpen: true);
                var line = await reader.ReadLineAsync(token).ConfigureAwait(false);
                if (string.IsNullOrWhiteSpace(line))
                    return false;
                using var doc = JsonDocument.Parse(line);
                if (doc.RootElement.TryGetProperty("error", out var err) && err.ValueKind != JsonValueKind.Null)
                    return false;
                return true;
            });
            return task.Wait(effectiveTimeout + 250) && task.Result;
        }
        catch
        {
            return false;
        }
    }
}
