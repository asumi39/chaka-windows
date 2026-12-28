using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using Chaka.CoreClient;
using Xunit;

namespace Chaka.CoreClient.Tests;

public sealed class NamedPipeTransportTests
{
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task CallAsync_ReturnsResultAndMapsRpcError()
    {
        var pipeName = $"chaka-test-rpc-{Guid.NewGuid():N}";
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));

        var serverTask = Task.Run(async () =>
        {
            // Request 1: core.version -> success
            await using (var server = new NamedPipeServerStream(pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous))
            {
                await server.WaitForConnectionAsync(cts.Token);
                using var reader = new StreamReader(server, Encoding.UTF8, leaveOpen: true);
                using var writer = new StreamWriter(server, new UTF8Encoding(false), leaveOpen: true) { AutoFlush = true };
                var line = await reader.ReadLineAsync(cts.Token);
                using var doc = JsonDocument.Parse(line!);
                Assert.Equal("core.version", doc.RootElement.GetProperty("method").GetString());
                var resp = new RpcResponse<VersionInfo>(
                    doc.RootElement.GetProperty("id").GetString()!,
                    ProtocolV1.Version,
                    new VersionInfo("0.2.0", "1.0", "v1.19.36", "stub"),
                    null);
                await writer.WriteLineAsync(JsonSerializer.Serialize(resp, JsonOpts));
            }

            // Request 2: proxy.connect -> RPC error
            await using (var server = new NamedPipeServerStream(pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous))
            {
                await server.WaitForConnectionAsync(cts.Token);
                using var reader = new StreamReader(server, Encoding.UTF8, leaveOpen: true);
                using var writer = new StreamWriter(server, new UTF8Encoding(false), leaveOpen: true) { AutoFlush = true };
                var line = await reader.ReadLineAsync(cts.Token);
                using var doc = JsonDocument.Parse(line!);
                var resp = new RpcResponse<StateSnapshot>(
                    doc.RootElement.GetProperty("id").GetString()!,
                    ProtocolV1.Version,
                    null,
                    new RpcError("not_bound", "account not bound"));
                await writer.WriteLineAsync(JsonSerializer.Serialize(resp, JsonOpts));
            }
        }, cts.Token);

        var transport = new NamedPipeTransport(pipeName, timeoutMs: 5000);
        var ver = await transport.GetVersionAsync(cts.Token);
        Assert.Equal("0.2.0", ver.CoreVersion);
        Assert.Equal("stub", ver.KernelMode);

        var ex = await Assert.ThrowsAsync<RpcException>(() => transport.ConnectAsync(cts.Token));
        Assert.Equal("not_bound", ex.Code);
        Assert.Equal("account not bound", ex.Message);

        await serverTask;
    }

    [Fact]
    public async Task SendShutdownSync_DeliversCoreShutdownAndWaitsForReply()
    {
        var pipeName = $"chaka-test-shutdown-{Guid.NewGuid():N}";
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        string? receivedMethod = null;

        var serverTask = Task.Run(async () =>
        {
            await using var server = new NamedPipeServerStream(pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
            await server.WaitForConnectionAsync(cts.Token);
            using var reader = new StreamReader(server, Encoding.UTF8, leaveOpen: true);
            using var writer = new StreamWriter(server, new UTF8Encoding(false), leaveOpen: true) { AutoFlush = true };
            var line = await reader.ReadLineAsync(cts.Token);
            using var doc = JsonDocument.Parse(line!);
            receivedMethod = doc.RootElement.GetProperty("method").GetString();
            var resp = new RpcResponse<OkResult>(
                doc.RootElement.GetProperty("id").GetString()!,
                ProtocolV1.Version,
                new OkResult(true),
                null);
            await writer.WriteLineAsync(JsonSerializer.Serialize(resp, JsonOpts));
        }, cts.Token);

        NamedPipeTransport.SendShutdownSync(pipeName, timeoutMs: 3000);
        await serverTask;
        Assert.Equal("core.shutdown", receivedMethod);
    }

    [Fact]
    public async Task SendShutdownSync_RespectsTimeoutOnUnresponsivePipe()
    {
        var pipeName = $"chaka-test-hang-{Guid.NewGuid():N}";
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var releaseServer = new ManualResetEventSlim(false);

        var serverTask = Task.Run(async () =>
        {
            await using var server = new NamedPipeServerStream(pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
            await server.WaitForConnectionAsync(cts.Token);
            // Hold pipe open without responding until client times out.
            releaseServer.Wait(TimeSpan.FromSeconds(5));
        }, cts.Token);

        var sw = System.Diagnostics.Stopwatch.StartNew();
        NamedPipeTransport.SendShutdownSync(pipeName, timeoutMs: 400);
        sw.Stop();
        releaseServer.Set();
        await serverTask;

        Assert.InRange(sw.ElapsedMilliseconds, 250, 2500);
    }

    [Fact]
    public void NormalizePipeName_StripsPrefixAndWhitespace()
    {
        Assert.Equal("chaka-core", NamedPipeTransport.NormalizePipeName(@"  \\.\pipe\chaka-core  "));
        Assert.Equal("chaka-kernel", NamedPipeTransport.NormalizePipeName("chaka-kernel"));
    }
}
