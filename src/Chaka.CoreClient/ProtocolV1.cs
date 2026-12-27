using System.Text.Json.Serialization;

namespace Chaka.CoreClient;

/// <summary>
/// Canonical C# models mirroring `chaka-core/protocol/v1` ("1.0").
/// </summary>
public static class ProtocolV1
{
    public const string Version = "1.0";
}

public sealed record Quota(
    long UploadBytes,
    long DownloadBytes,
    long TotalBytes,
    long ExpireUnix
);

public sealed record AccountInfo(
    bool Bound,
    string? BaseUrl,
    string? Title,
    int? UpdateIntervalSecs,
    long? LastRefreshUnix,
    Quota Quota
);

public sealed record NodeItem(string Name, int? DelayMs);

public sealed record NodeGroup(string Id, string Label, IReadOnlyList<NodeItem> Nodes);

public sealed record TailnetProfile(
    string Id,
    string Name,
    string Driver,
    string? Hostname,
    string? ControlUrl,
    bool AcceptRoutes,
    string? ExitNode,
    IReadOnlyList<string>? Ips,
    bool Active,
    string? Status
);

public sealed record StateSnapshot(
    bool Connected,
    string TrayState,
    string Mode,
    string TunnelMode,
    string SelectedNode,
    AccountInfo Account,
    IReadOnlyList<NodeGroup> Groups,
    IReadOnlyList<TailnetProfile> Tailnets,
    string? ActiveTailnetId,
    bool SystemTailscaleAvailable,
    string? LastError,
    long UpdatedAtUnix
);

public sealed record RpcRequest<T>(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("version")] string Version,
    [property: JsonPropertyName("method")] string Method,
    [property: JsonPropertyName("params")] T? Params
);

public sealed record RpcError(string Code, string Message);

public sealed record RpcResponse<T>(
    string Id,
    string Version,
    T? Result,
    RpcError? Error
);
