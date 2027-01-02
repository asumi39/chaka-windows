namespace Chaka.CoreClient;

/// <summary>
/// Transport abstraction mirroring macOS CoreTransport over Chaka JSON-RPC v1.
/// </summary>
public interface ICoreTransport
{
    Task<TResult> CallAsync<TParams, TResult>(
        string method,
        TParams? @params = default,
        CancellationToken ct = default);
}

public static class CoreTransportExtensions
{
    public static Task<VersionInfo> GetVersionAsync(this ICoreTransport t, CancellationToken ct = default) =>
        t.CallAsync<EmptyParams, VersionInfo>("core.version", null, ct);

    public static Task<OkResult> ShutdownDaemonAsync(this ICoreTransport t, CancellationToken ct = default) =>
        t.CallAsync<EmptyParams, OkResult>("core.shutdown", null, ct);

    public static Task<StateSnapshot> FetchStateAsync(this ICoreTransport t, CancellationToken ct = default) =>
        t.CallAsync<EmptyParams, StateSnapshot>("state.get", null, ct);

    public static Task<StateSnapshot> BindAccountAsync(this ICoreTransport t, string input, CancellationToken ct = default) =>
        t.CallAsync<BindAccountParams, StateSnapshot>("account.bind", new BindAccountParams(input), ct);

    public static Task<StateSnapshot> RefreshAccountAsync(this ICoreTransport t, CancellationToken ct = default) =>
        t.CallAsync<EmptyParams, StateSnapshot>("account.refresh", null, ct);

    public static Task<StateSnapshot> UnbindAccountAsync(this ICoreTransport t, CancellationToken ct = default) =>
        t.CallAsync<EmptyParams, StateSnapshot>("account.unbind", null, ct);

    public static Task<StateSnapshot> ConnectAsync(this ICoreTransport t, CancellationToken ct = default) =>
        t.CallAsync<EmptyParams, StateSnapshot>("proxy.connect", null, ct);

    public static Task<StateSnapshot> DisconnectAsync(this ICoreTransport t, CancellationToken ct = default) =>
        t.CallAsync<EmptyParams, StateSnapshot>("proxy.disconnect", null, ct);

    public static Task<StateSnapshot> SetModeAsync(this ICoreTransport t, string? mode = null, string? tunnelMode = null, CancellationToken ct = default) =>
        t.CallAsync<SetModeParams, StateSnapshot>("proxy.setMode", new SetModeParams(mode, tunnelMode), ct);

    public static Task<StateSnapshot> SelectNodeAsync(this ICoreTransport t, string node, string group = ProtocolV1.DefaultProxyGroup, CancellationToken ct = default) =>
        t.CallAsync<SelectNodeParams, StateSnapshot>("proxy.selectNode", new SelectNodeParams(node, group), ct);

    public static Task<DelayReport> TestDelaysAsync(this ICoreTransport t, IReadOnlyList<string>? nodes = null, CancellationToken ct = default) =>
        t.CallAsync<TestDelaysParams, DelayReport>("proxy.testDelays", new TestDelaysParams(null, nodes), ct);

    public static Task<StateSnapshot> ReconcileNetworkAsync(this ICoreTransport t, CancellationToken ct = default) =>
        t.CallAsync<EmptyParams, StateSnapshot>("network.reconcile", null, ct);

    public static Task<TailnetListResult> ListTailnetsAsync(this ICoreTransport t, CancellationToken ct = default) =>
        t.CallAsync<EmptyParams, TailnetListResult>("tailnet.list", null, ct);

    public static Task<TailnetProfile> AddEmbeddedTailnetAsync(this ICoreTransport t, AddEmbeddedTailnetParams p, CancellationToken ct = default) =>
        t.CallAsync<AddEmbeddedTailnetParams, TailnetProfile>("tailnet.addEmbedded", p, ct);

    public static Task<TailnetProfile> StartTailnetLoginAsync(this ICoreTransport t, StartTailnetLoginParams p, CancellationToken ct = default) =>
        t.CallAsync<StartTailnetLoginParams, TailnetProfile>("tailnet.startLogin", p, ct);

    public static Task<StateSnapshot> CancelTailnetLoginAsync(this ICoreTransport t, string id, CancellationToken ct = default) =>
        t.CallAsync<TailnetIdParams, StateSnapshot>("tailnet.cancelLogin", new TailnetIdParams(id), ct);

    public static Task<TailnetListResult> RemoveTailnetAsync(this ICoreTransport t, string id, CancellationToken ct = default) =>
        t.CallAsync<TailnetIdParams, TailnetListResult>("tailnet.remove", new TailnetIdParams(id), ct);

    public static Task<StateSnapshot> SwitchTailnetAsync(this ICoreTransport t, string id, CancellationToken ct = default) =>
        t.CallAsync<TailnetIdParams, StateSnapshot>("tailnet.switch", new TailnetIdParams(id), ct);

    public static Task<StateSnapshot> DisconnectTailnetAsync(this ICoreTransport t, CancellationToken ct = default) =>
        t.CallAsync<EmptyParams, StateSnapshot>("tailnet.disconnect", null, ct);

    public static Task<TailnetProfile> SetTailnetOptionsAsync(this ICoreTransport t, TailnetOptionsParams p, CancellationToken ct = default) =>
        t.CallAsync<TailnetOptionsParams, TailnetProfile>("tailnet.setOptions", p, ct);

    public static Task<DiagResult> RunDiagAsync(this ICoreTransport t, CancellationToken ct = default) =>
        t.CallAsync<EmptyParams, DiagResult>("diag.run", null, ct);

    public static Task<UpdateInfo> CheckUpdateAsync(this ICoreTransport t, CheckUpdateParams p, CancellationToken ct = default) =>
        t.CallAsync<CheckUpdateParams, UpdateInfo>("update.check", p, ct);

    public static Task<UpdateInfo> SetUpdateConfigAsync(this ICoreTransport t, SetUpdateConfigParams p, CancellationToken ct = default) =>
        t.CallAsync<SetUpdateConfigParams, UpdateInfo>("update.setConfig", p, ct);

    public static Task<LogsResult> TailLogsAsync(this ICoreTransport t, ulong afterSeq = 0, int limit = 200, string? level = null, string? source = null, CancellationToken ct = default) =>
        t.CallAsync<LogsTailParams, LogsResult>("logs.tail", new LogsTailParams(afterSeq, limit, level, source), ct);

    public static Task<OkResult> ClearLogsAsync(this ICoreTransport t, CancellationToken ct = default) =>
        t.CallAsync<EmptyParams, OkResult>("logs.clear", null, ct);

    public static Task<LogLevelResult> SetLogLevelAsync(this ICoreTransport t, string level, CancellationToken ct = default) =>
        t.CallAsync<LogsSetLevelParams, LogLevelResult>("logs.setLevel", new LogsSetLevelParams(level), ct);
}
