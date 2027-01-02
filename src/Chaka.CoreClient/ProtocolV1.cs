using System.Text.Json.Serialization;

namespace Chaka.CoreClient;

/// <summary>
/// Canonical C# models mirroring chaka-core/protocol/v1 ("1.0").
/// </summary>
public static class ProtocolV1
{
    public const string Version = "1.0";
    public const string DefaultProxyGroup = "PROXY";

    public const string TrayOff = "off";
    public const string TrayProxy = "proxy";
    public const string TrayProxyTailnet = "proxy_tailnet";

    public const string ModeRule = "rule";
    public const string ModeGlobal = "global";

    public const string TunnelSystemProxy = "system_proxy";
    public const string TunnelTun = "tun";

    public const string DriverEmbedded = "embedded";
    public const string DriverSystem = "system";

    public const string UpdateUnconfigured = "unconfigured";
    public const string UpdateUpToDate = "up_to_date";
    public const string UpdateAvailable = "update_available";
    public const string UpdateRequired = "update_required";
    public const string UpdateError = "error";

    public const string HelperNotInstalled = "not_installed";
    public const string HelperReady = "ready";
    public const string HelperOutdated = "outdated";
    public const string HelperIncompatible = "incompatible";
    public const string HelperLegacy = "legacy";
}

public enum SettingsTabId
{
    General,
    Network,
    Updates,
    Account,
}

public sealed record EmptyParams;

public sealed record OkResult(
    [property: JsonPropertyName("ok")] bool Ok
);

public sealed record VersionInfo(
    [property: JsonPropertyName("coreVersion")] string CoreVersion,
    [property: JsonPropertyName("protocolVersion")] string ProtocolVersion,
    [property: JsonPropertyName("minMihomoVersion")] string MinMihomoVersion,
    [property: JsonPropertyName("kernelMode")] string KernelMode,
    [property: JsonPropertyName("binarySha256")] string? BinarySha256 = null,
    [property: JsonPropertyName("pid")] int? Pid = null,
    [property: JsonPropertyName("headless")] bool? Headless = null,
    [property: JsonPropertyName("mixedPort")] int? MixedPort = null,
    [property: JsonPropertyName("allowLan")] bool? AllowLan = null,
    [property: JsonPropertyName("dataDir")] string? DataDir = null
);

public sealed record HelperInfo(
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("installed")] bool Installed,
    [property: JsonPropertyName("upToDate")] bool UpToDate,
    [property: JsonPropertyName("legacyDetected")] bool? LegacyDetected = null,
    [property: JsonPropertyName("helperVersion")] string? HelperVersion = null,
    [property: JsonPropertyName("mihomoVersion")] string? MihomoVersion = null,
    [property: JsonPropertyName("expectedMihomo")] string? ExpectedMihomo = null,
    [property: JsonPropertyName("binarySha256")] string? BinarySha256 = null,
    [property: JsonPropertyName("expectedSha256")] string? ExpectedSha256 = null
)
{
    public bool NeedsUpgrade =>
        Status is ProtocolV1.HelperOutdated
            or ProtocolV1.HelperIncompatible
            or ProtocolV1.HelperLegacy;
}

public sealed record DailyTrafficPoint(
    [property: JsonPropertyName("day")] string Day,
    [property: JsonPropertyName("uploadBytes")] long UploadBytes,
    [property: JsonPropertyName("downloadBytes")] long DownloadBytes
)
{
    [JsonIgnore]
    public long TotalBytes => UploadBytes + DownloadBytes;
}

public sealed record Quota(
    [property: JsonPropertyName("uploadBytes")] long UploadBytes,
    [property: JsonPropertyName("downloadBytes")] long DownloadBytes,
    [property: JsonPropertyName("totalBytes")] long TotalBytes,
    [property: JsonPropertyName("expireUnix")] long ExpireUnix
)
{
    [JsonIgnore] public long UsedBytes => UploadBytes + DownloadBytes;
    [JsonIgnore] public bool IsUnlimited => TotalBytes <= 0;
    [JsonIgnore] public bool IsOverQuota => !IsUnlimited && UsedBytes > TotalBytes;
    [JsonIgnore] public double Fraction => IsUnlimited ? 0 : Math.Clamp((double)UsedBytes / TotalBytes, 0.0, 1.0);
    [JsonIgnore] public string UsedLabel => ByteFormat.Human(UsedBytes);
    [JsonIgnore] public string TotalLabel => IsUnlimited ? "Unlimited" : ByteFormat.Human(TotalBytes);
    [JsonIgnore] public string PercentLabel => IsUnlimited ? "" : $"{(int)Math.Round(Fraction * 100)}%";
}

public sealed record AccountInfo(
    [property: JsonPropertyName("bound")] bool Bound,
    [property: JsonPropertyName("code")] string? Code = null,
    [property: JsonPropertyName("expiresAt")] string? ExpiresAt = null,
    [property: JsonPropertyName("baseUrl")] string? BaseUrl = null,
    [property: JsonPropertyName("service")] string? Service = null,
    [property: JsonPropertyName("portalUrl")] string? PortalUrl = null,
    [property: JsonPropertyName("delayTestUrl")] string? DelayTestUrl = null,
    [property: JsonPropertyName("title")] string? Title = null,
    [property: JsonPropertyName("configEtag")] string? ConfigEtag = null,
    [property: JsonPropertyName("updateIntervalSecs")] int? UpdateIntervalSecs = null,
    [property: JsonPropertyName("lastRefreshUnix")] long? LastRefreshUnix = null,
    [property: JsonPropertyName("quota")] Quota? Quota = null,
    [property: JsonPropertyName("dailyTraffic")] IReadOnlyList<DailyTrafficPoint>? DailyTraffic = null
)
{
    [JsonIgnore]
    public string DisplayName => !string.IsNullOrEmpty(Code) ? Code : "Chaka";

    [JsonIgnore]
    public Quota SafeQuota => Quota ?? new Quota(0, 0, 0, 0);

    [JsonIgnore]
    public string? ServiceHost
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(Service))
                return Service.Trim();
            if (!string.IsNullOrWhiteSpace(BaseUrl) && Uri.TryCreate(BaseUrl, UriKind.Absolute, out var uri) && !string.IsNullOrEmpty(uri.Host))
                return uri.Host;
            return null;
        }
    }

    public bool ValueEquals(AccountInfo? other)
    {
        if (other is null) return false;
        if (Bound != other.Bound
            || Code != other.Code
            || ExpiresAt != other.ExpiresAt
            || BaseUrl != other.BaseUrl
            || Service != other.Service
            || PortalUrl != other.PortalUrl
            || DelayTestUrl != other.DelayTestUrl
            || Title != other.Title
            || ConfigEtag != other.ConfigEtag
            || UpdateIntervalSecs != other.UpdateIntervalSecs
            || LastRefreshUnix != other.LastRefreshUnix
            || !Equals(Quota, other.Quota))
            return false;
        return SequenceEqual(DailyTraffic, other.DailyTraffic);
    }

    private static bool SequenceEqual<T>(IReadOnlyList<T>? a, IReadOnlyList<T>? b)
    {
        if (ReferenceEquals(a, b)) return true;
        if ((a?.Count ?? 0) != (b?.Count ?? 0)) return false;
        if (a is null || b is null) return true;
        return a.SequenceEqual(b);
    }
}

public sealed record NodeItem(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("title")] string? Title = null,
    [property: JsonPropertyName("subtitle")] string? Subtitle = null,
    [property: JsonPropertyName("region")] string? Region = null,
    [property: JsonPropertyName("regionFlag")] string? RegionFlag = null,
    [property: JsonPropertyName("tier")] string? Tier = null,
    [property: JsonPropertyName("protocol")] string? Protocol = null,
    [property: JsonPropertyName("encrypted")] bool? Encrypted = null,
    [property: JsonPropertyName("delayMs")] int? DelayMs = null
)
{
    [JsonIgnore] public string DisplayTitle => !string.IsNullOrEmpty(Title) ? Title : Name;
    [JsonIgnore] public string Flag => RegionFlag ?? "";
    [JsonIgnore] public string? CountryCode => FlagCode.ExtractIsoCode(RegionFlag, Region, Name);
    [JsonIgnore] public bool IsEncrypted => Encrypted ?? false;

    [JsonIgnore]
    public string? CompactTag
    {
        get
        {
            var t = Tier?.ToLowerInvariant();
            if (t == "cdn") return "Relay";
            if (t is "residential" or "resi") return "Residential";
            return null;
        }
    }
}

public sealed record NodeGroup(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("label")] string Label,
    [property: JsonPropertyName("nodes")] IReadOnlyList<NodeItem> Nodes
)
{
    public bool ValueEquals(NodeGroup? other) =>
        other is not null && Id == other.Id && Label == other.Label && Nodes.SequenceEqual(other.Nodes);
}

public sealed record TailnetProfile(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("driver")] string Driver,
    [property: JsonPropertyName("hostname")] string? Hostname = null,
    [property: JsonPropertyName("controlUrl")] string? ControlUrl = null,
    [property: JsonPropertyName("acceptRoutes")] bool AcceptRoutes = false,
    [property: JsonPropertyName("exitNode")] string? ExitNode = null,
    [property: JsonPropertyName("exitNodeAllowLanAccess")] bool? ExitNodeAllowLanAccess = null,
    [property: JsonPropertyName("subnetRoutes")] IReadOnlyList<string>? SubnetRoutes = null,
    [property: JsonPropertyName("ips")] IReadOnlyList<string>? Ips = null,
    [property: JsonPropertyName("active")] bool Active = false,
    [property: JsonPropertyName("authUrl")] string? AuthUrl = null,
    [property: JsonPropertyName("status")] string? Status = null,
    [property: JsonPropertyName("error")] string? Error = null
)
{
    public bool ValueEquals(TailnetProfile? other)
    {
        if (other is null) return false;
        return Id == other.Id
            && Name == other.Name
            && Driver == other.Driver
            && Hostname == other.Hostname
            && ControlUrl == other.ControlUrl
            && AcceptRoutes == other.AcceptRoutes
            && ExitNode == other.ExitNode
            && ExitNodeAllowLanAccess == other.ExitNodeAllowLanAccess
            && Active == other.Active
            && AuthUrl == other.AuthUrl
            && Status == other.Status
            && Error == other.Error
            && ListEqual(SubnetRoutes, other.SubnetRoutes)
            && ListEqual(Ips, other.Ips);
    }

    private static bool ListEqual(IReadOnlyList<string>? a, IReadOnlyList<string>? b)
    {
        if (ReferenceEquals(a, b)) return true;
        if ((a?.Count ?? 0) != (b?.Count ?? 0)) return false;
        if (a is null || b is null) return true;
        return a.SequenceEqual(b);
    }
}

public sealed record UpdateInfo(
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("currentVersion")] string CurrentVersion,
    [property: JsonPropertyName("latestVersion")] string? LatestVersion = null,
    [property: JsonPropertyName("minVersion")] string? MinVersion = null,
    [property: JsonPropertyName("downloadUrl")] string? DownloadUrl = null,
    [property: JsonPropertyName("notesUrl")] string? NotesUrl = null,
    [property: JsonPropertyName("releaseNotes")] string? ReleaseNotes = null,
    [property: JsonPropertyName("sha256")] string? Sha256 = null,
    [property: JsonPropertyName("feedUrl")] string? FeedUrl = null,
    [property: JsonPropertyName("source")] string? Source = null,
    [property: JsonPropertyName("autoCheck")] bool AutoCheck = true,
    [property: JsonPropertyName("checkedAtUnix")] long? CheckedAtUnix = null,
    [property: JsonPropertyName("error")] string? Error = null
)
{
    [JsonIgnore]
    public Uri? ActionUrl
    {
        get
        {
            foreach (var raw in new[] { DownloadUrl, NotesUrl })
            {
                if (!string.IsNullOrWhiteSpace(raw)
                    && Uri.TryCreate(raw.Trim(), UriKind.Absolute, out var uri)
                    && (uri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase)
                        || uri.Scheme.Equals("http", StringComparison.OrdinalIgnoreCase)))
                {
                    return uri;
                }
            }
            return null;
        }
    }

    [JsonIgnore] public string DisplayLatestVersion => NormalizeVersionLabel(LatestVersion);
    [JsonIgnore] public string DisplayMinVersion => NormalizeVersionLabel(MinVersion);

    private static string NormalizeVersionLabel(string? raw)
    {
        var s = raw?.Trim() ?? "";
        if (s.Length == 0) return "";
        return s.StartsWith('v') || s.StartsWith('V') ? s : $"v{s}";
    }
}

public sealed record AnnouncementInfo(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("title")] string? Title,
    [property: JsonPropertyName("url")] string Url,
    [property: JsonPropertyName("dismissible")] bool Dismissible = true,
    [property: JsonPropertyName("once")] bool Once = true,
    [property: JsonPropertyName("width")] int? Width = null,
    [property: JsonPropertyName("height")] int? Height = null,
    [property: JsonPropertyName("expiresAt")] string? ExpiresAt = null
)
{
    [JsonIgnore]
    public Uri? ValidUrl
    {
        get
        {
            var s = Url?.Trim() ?? "";
            if (s.Length == 0 || !Uri.TryCreate(s, UriKind.Absolute, out var uri))
                return null;
            if (!uri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase) || string.IsNullOrEmpty(uri.Host))
                return null;
            return uri;
        }
    }

    [JsonIgnore] public int ResolvedWidth => Math.Clamp(Width ?? 460, 360, 720);
    [JsonIgnore] public int ResolvedHeight => Math.Clamp(Height ?? 540, 340, 760);

    public bool IsExpired(DateTimeOffset? now = null)
    {
        var raw = ExpiresAt?.Trim();
        if (string.IsNullOrEmpty(raw)) return false;
        var current = now ?? DateTimeOffset.UtcNow;
        if (DateTimeOffset.TryParse(raw, System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.AssumeUniversal, out var parsed))
        {
            if (raw.Length == 10)
                return parsed.Date.AddDays(1).AddSeconds(-1) < current.UtcDateTime;
            return parsed < current;
        }
        return false;
    }
}

public sealed record StateSnapshot(
    [property: JsonPropertyName("connected")] bool Connected,
    [property: JsonPropertyName("trayState")] string TrayState,
    [property: JsonPropertyName("mode")] string Mode,
    [property: JsonPropertyName("tunnelMode")] string TunnelMode,
    [property: JsonPropertyName("tunPrivileged")] bool? TunPrivileged,
    [property: JsonPropertyName("selectedNode")] string SelectedNode,
    [property: JsonPropertyName("account")] AccountInfo Account,
    [property: JsonPropertyName("groups")] IReadOnlyList<NodeGroup> Groups,
    [property: JsonPropertyName("tailnets")] IReadOnlyList<TailnetProfile> Tailnets,
    [property: JsonPropertyName("activeTailnetId")] string? ActiveTailnetId,
    [property: JsonPropertyName("systemTailscaleAvailable")] bool SystemTailscaleAvailable,
    [property: JsonPropertyName("update")] UpdateInfo? Update = null,
    [property: JsonPropertyName("announcement")] AnnouncementInfo? Announcement = null,
    [property: JsonPropertyName("helper")] HelperInfo? Helper = null,
    [property: JsonPropertyName("lastError")] string? LastError = null,
    [property: JsonPropertyName("updatedAtUnix")] long UpdatedAtUnix = 0
)
{
    [JsonIgnore] public bool IsTunPrivileged => TunPrivileged ?? false;

    [JsonIgnore]
    public TailnetProfile? ActiveTailnet =>
        string.IsNullOrEmpty(ActiveTailnetId)
            ? null
            : Tailnets.FirstOrDefault(t => t.Id == ActiveTailnetId);

    [JsonIgnore]
    public NodeItem? SelectedNodeItem
    {
        get
        {
            foreach (var g in Groups)
            {
                var hit = g.Nodes.FirstOrDefault(n => n.Name == SelectedNode);
                if (hit is not null) return hit;
            }
            return null;
        }
    }

    public bool IsSemanticallyEqual(StateSnapshot? other)
    {
        if (other is null) return false;
        if (Connected != other.Connected
            || TrayState != other.TrayState
            || Mode != other.Mode
            || TunnelMode != other.TunnelMode
            || TunPrivileged != other.TunPrivileged
            || SelectedNode != other.SelectedNode
            || ActiveTailnetId != other.ActiveTailnetId
            || SystemTailscaleAvailable != other.SystemTailscaleAvailable
            || LastError != other.LastError
            || !Account.ValueEquals(other.Account)
            || !Equals(Update, other.Update)
            || !Equals(Announcement, other.Announcement)
            || !Equals(Helper, other.Helper))
            return false;

        if (Groups.Count != other.Groups.Count || Tailnets.Count != other.Tailnets.Count)
            return false;
        for (int i = 0; i < Groups.Count; i++)
            if (!Groups[i].ValueEquals(other.Groups[i])) return false;
        for (int i = 0; i < Tailnets.Count; i++)
            if (!Tailnets[i].ValueEquals(other.Tailnets[i])) return false;
        return true;
    }
}

// Request / Response envelopes and payloads

public sealed record BindAccountParams(
    [property: JsonPropertyName("input")] string Input
);

public sealed record SetModeParams(
    [property: JsonPropertyName("mode")] string? Mode = null,
    [property: JsonPropertyName("tunnelMode")] string? TunnelMode = null
);

public sealed record SelectNodeParams(
    [property: JsonPropertyName("node")] string Node,
    [property: JsonPropertyName("group")] string Group = ProtocolV1.DefaultProxyGroup
);

public sealed record TestDelaysParams(
    [property: JsonPropertyName("url")] string? Url = null,
    [property: JsonPropertyName("nodes")] IReadOnlyList<string>? Nodes = null
);

public sealed record DelayReport(
    [property: JsonPropertyName("delays")] Dictionary<string, int> Delays
);

public sealed record TailnetListResult(
    [property: JsonPropertyName("systemAvailable")] bool SystemAvailable,
    [property: JsonPropertyName("activeId")] string? ActiveId,
    [property: JsonPropertyName("profiles")] IReadOnlyList<TailnetProfile> Profiles
);

public sealed record StartTailnetLoginParams(
    [property: JsonPropertyName("name")] string? Name = null,
    [property: JsonPropertyName("hostname")] string? Hostname = null,
    [property: JsonPropertyName("acceptRoutes")] bool AcceptRoutes = true,
    [property: JsonPropertyName("exitNode")] string? ExitNode = null,
    [property: JsonPropertyName("exitNodeAllowLanAccess")] bool ExitNodeAllowLanAccess = false,
    [property: JsonPropertyName("subnetRoutes")] IReadOnlyList<string>? SubnetRoutes = null
);

public sealed record AddEmbeddedTailnetParams(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("hostname")] string? Hostname = null,
    [property: JsonPropertyName("authKey")] string? AuthKey = null,
    [property: JsonPropertyName("controlUrl")] string? ControlUrl = null,
    [property: JsonPropertyName("acceptRoutes")] bool AcceptRoutes = true,
    [property: JsonPropertyName("exitNode")] string? ExitNode = null,
    [property: JsonPropertyName("exitNodeAllowLanAccess")] bool ExitNodeAllowLanAccess = false,
    [property: JsonPropertyName("subnetRoutes")] IReadOnlyList<string>? SubnetRoutes = null
);

public sealed record TailnetIdParams(
    [property: JsonPropertyName("id")] string Id
);

public sealed record TailnetOptionsParams(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("acceptRoutes")] bool? AcceptRoutes = null,
    [property: JsonPropertyName("exitNode")] string? ExitNode = null,
    [property: JsonPropertyName("exitNodeAllowLanAccess")] bool? ExitNodeAllowLanAccess = null,
    [property: JsonPropertyName("subnetRoutes")] IReadOnlyList<string>? SubnetRoutes = null
);

public sealed record CheckUpdateParams(
    [property: JsonPropertyName("currentVersion")] string? CurrentVersion = null,
    [property: JsonPropertyName("platform")] string? Platform = null,
    [property: JsonPropertyName("force")] bool Force = false
);

public sealed record SetUpdateConfigParams(
    [property: JsonPropertyName("autoCheck")] bool? AutoCheck = null
);

public sealed record DiagResult(
    [property: JsonPropertyName("ok")] bool Ok,
    [property: JsonPropertyName("rttMs")] long RttMs,
    [property: JsonPropertyName("clientIp")] string? ClientIp = null,
    [property: JsonPropertyName("ipFamily")] string? IpFamily = null,
    [property: JsonPropertyName("geo")] string? Geo = null,
    [property: JsonPropertyName("isExitIp")] bool IsExitIp = false,
    [property: JsonPropertyName("serverTimeIso")] string? ServerTimeIso = null,
    [property: JsonPropertyName("errorMessage")] string? ErrorMessage = null
);

public sealed record RpcRequest<T>(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("version")] string Version,
    [property: JsonPropertyName("method")] string Method,
    [property: JsonPropertyName("params")] T? Params
);

public sealed record RpcError(
    [property: JsonPropertyName("code")] string Code,
    [property: JsonPropertyName("message")] string Message
);

public sealed class RpcException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}

public sealed record RpcResponse<T>(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("version")] string Version,
    [property: JsonPropertyName("result")] T? Result,
    [property: JsonPropertyName("error")] RpcError? Error
);

public static class ByteFormat
{
    private static readonly string[] Units = ["B", "KB", "MB", "GB", "TB"];

    public static string Human(long bytes)
    {
        double scaled = Math.Max(0, bytes);
        int idx = 0;
        while (scaled >= 1024 && idx < Units.Length - 1)
        {
            scaled /= 1024;
            idx++;
        }
        return idx == 0 ? $"{(int)scaled} B" : $"{scaled:F1} {Units[idx]}";
    }
}

public sealed record LogEntry(
    [property: JsonPropertyName("seq")] ulong Seq,
    [property: JsonPropertyName("time")] string Time,
    [property: JsonPropertyName("level")] string Level,
    [property: JsonPropertyName("source")] string Source,
    [property: JsonPropertyName("message")] string Message
);

public sealed record LogsTailParams(
    [property: JsonPropertyName("afterSeq")] ulong? AfterSeq = null,
    [property: JsonPropertyName("limit")] int? Limit = null,
    [property: JsonPropertyName("level")] string? Level = null,
    [property: JsonPropertyName("source")] string? Source = null
);

public sealed record LogsSetLevelParams(
    [property: JsonPropertyName("level")] string Level
);

public sealed record LogLevelResult(
    [property: JsonPropertyName("logLevel")] string LogLevel
);

public sealed record RuntimeStats(
    [property: JsonPropertyName("coreVersion")] string CoreVersion,
    [property: JsonPropertyName("goos")] string Goos,
    [property: JsonPropertyName("goarch")] string Goarch,
    [property: JsonPropertyName("pid")] int Pid,
    [property: JsonPropertyName("uptimeSeconds")] long UptimeSeconds,
    [property: JsonPropertyName("heapAllocBytes")] long HeapAllocBytes,
    [property: JsonPropertyName("heapSysBytes")] long HeapSysBytes,
    [property: JsonPropertyName("numGC")] long NumGC,
    [property: JsonPropertyName("goroutines")] long Goroutines,
    [property: JsonPropertyName("gomaxprocs")] long Gomaxprocs,
    [property: JsonPropertyName("uploadBytes")] long UploadBytes,
    [property: JsonPropertyName("downloadBytes")] long DownloadBytes,
    [property: JsonPropertyName("connections")] long Connections,
    [property: JsonPropertyName("mobileMode")] bool MobileMode
);

public sealed record LogsResult(
    [property: JsonPropertyName("entries")] IReadOnlyList<LogEntry>? Entries,
    [property: JsonPropertyName("nextSeq")] ulong NextSeq,
    [property: JsonPropertyName("dropped")] ulong? Dropped = null,
    [property: JsonPropertyName("logLevel")] string LogLevel = "info",
    [property: JsonPropertyName("stats")] RuntimeStats? Stats = null
);
