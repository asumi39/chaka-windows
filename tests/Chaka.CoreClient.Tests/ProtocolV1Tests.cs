using System.Text.Json;
using Chaka.CoreClient;
using Xunit;

namespace Chaka.CoreClient.Tests;

public sealed class ProtocolV1Tests
{
    private static readonly JsonSerializerOptions Opts = new(JsonSerializerDefaults.Web);

    [Fact]
    public void StateSnapshot_DecodesFullWireContractAndEquality()
    {
        const string json = """
        {
          "connected": true,
          "trayState": "proxy_tailnet",
          "mode": "rule",
          "tunnelMode": "tun",
          "tunPrivileged": true,
          "selectedNode": "US-HY2",
          "account": {
            "bound": true,
            "code": "alice",
            "expiresAt": "2027-01-01",
            "baseUrl": "https://example.com",
            "service": "example.com",
            "updateIntervalSecs": 3600,
            "quota": { "uploadBytes": 1073741824, "downloadBytes": 2147483648, "totalBytes": 214748364800, "expireUnix": 1800000000 },
            "dailyTraffic": [{ "day": "2026-12-28", "uploadBytes": 100, "downloadBytes": 400 }]
          },
          "groups": [
            {
              "id": "us_direct",
              "label": "United States",
              "nodes": [{ "name": "US-HY2", "title": "Hysteria2", "regionFlag": "🇺🇸", "tier": "direct", "delayMs": 220 }]
            }
          ],
          "tailnets": [
            { "id": "home", "name": "Home", "driver": "embedded", "acceptRoutes": true, "active": true, "status": "connected" }
          ],
          "activeTailnetId": "home",
          "systemTailscaleAvailable": false,
          "update": { "status": "update_required", "currentVersion": "0.2.0", "latestVersion": "0.3.1", "minVersion": "0.3.0", "downloadUrl": "https://example.com/Chaka-0.3.1-windows-amd64.zip", "autoCheck": true },
          "announcement": { "id": "n1", "title": "Notice", "url": "https://notice.example.com/h5", "dismissible": true, "once": true, "width": 999, "height": 200 },
          "helper": { "status": "outdated", "installed": true, "upToDate": false, "mihomoVersion": "v1.19.35" },
          "updatedAtUnix": 1000
        }
        """;

        var snap = JsonSerializer.Deserialize<StateSnapshot>(json, Opts)!;
        Assert.True(snap.Connected);
        Assert.True(snap.IsTunPrivileged);
        Assert.Equal("alice", snap.Account.DisplayName);
        Assert.Equal("200.0 GB", snap.Account.SafeQuota.TotalLabel);
        Assert.Equal("v0.3.1", snap.Update!.DisplayLatestVersion);
        Assert.Equal("v0.3.0", snap.Update.DisplayMinVersion);
        Assert.Equal(720, snap.Announcement!.ResolvedWidth);
        Assert.Equal(340, snap.Announcement.ResolvedHeight);
        Assert.False(snap.Announcement.IsExpired());
        Assert.True(snap.Helper!.NeedsUpgrade);

        var laterTick = snap with { UpdatedAtUnix = 2000 };
        Assert.True(snap.IsSemanticallyEqual(laterTick));

        var differentHelper = snap with { Helper = snap.Helper with { Status = ProtocolV1.HelperReady, UpToDate = true } };
        Assert.False(snap.IsSemanticallyEqual(differentHelper));
    }

    [Fact]
    public void LatencyTier_FollowsFourTierHttpsScale()
    {
        Assert.Equal(LatencyGrade.Danger, LatencyTier.Grade(-1));
        Assert.Equal(LatencyGrade.Positive, LatencyTier.Grade(180));
        Assert.Equal(LatencyGrade.Positive, LatencyTier.Grade(299));
        Assert.Equal(LatencyGrade.Warning, LatencyTier.Grade(300));
        Assert.Equal(LatencyGrade.Warning, LatencyTier.Grade(699));
        Assert.Equal(LatencyGrade.Slow, LatencyTier.Grade(700));
        Assert.Equal(LatencyGrade.Slow, LatencyTier.Grade(1199));
        Assert.Equal(LatencyGrade.Danger, LatencyTier.Grade(1200));
    }

    [Fact]
    public void AnnouncementInfo_RejectsHttpAndDetectsExpiry()
    {
        var httpAnn = new AnnouncementInfo("bad", "Bad", "http://example.com/page");
        Assert.Null(httpAnn.ValidUrl);

        var expired = new AnnouncementInfo("old", "Old", "https://example.com/old", ExpiresAt: "2020-01-01");
        Assert.True(expired.IsExpired(new DateTimeOffset(2026, 12, 28, 0, 0, 0, TimeSpan.Zero)));
    }
}
