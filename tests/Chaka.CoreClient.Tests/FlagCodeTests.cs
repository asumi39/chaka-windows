using Chaka.CoreClient;
using Xunit;

namespace Chaka.CoreClient.Tests;

public sealed class FlagCodeTests
{
    [Theory]
    [InlineData("🇺🇸", null, null, "US")]
    [InlineData("🇯🇵", null, null, "JP")]
    [InlineData("🇭🇰", null, null, "HK")]
    [InlineData("🇸🇬", null, null, "SG")]
    [InlineData(null, "jp", null, "JP")]
    [InlineData("", "jp_residential", null, "JP")]
    [InlineData(null, "us_direct", null, "US")]
    [InlineData(null, "cf_relay", null, null)]
    [InlineData(null, "cf_relay", "🇺🇸CF-VLESS", "US")]
    [InlineData(null, null, "🇺🇸DR-Hysteria2", "US")]
    [InlineData(null, null, "🇯🇵RS-REALITY", "JP")]
    [InlineData(null, "other", "Custom Node", null)]
    [InlineData("", "", "", null)]
    [InlineData(null, null, null, null)]
    public void ExtractIsoCode_ResolvesEmojiRegionAndNodeName(
        string? regionFlag,
        string? region,
        string? nodeName,
        string? expected)
    {
        Assert.Equal(expected, FlagCode.ExtractIsoCode(regionFlag, region, nodeName));
    }

    [Fact]
    public void NodeItem_CountryCode_MatchesFlagCode()
    {
        var node = new NodeItem("🇯🇵RS-REALITY", Title: "REALITY", Region: "jp", RegionFlag: "🇯🇵");
        Assert.Equal("JP", node.CountryCode);

        var relay = new NodeItem("CF-Relay", Title: "Relay", Region: "cf_relay");
        Assert.Null(relay.CountryCode);
    }
}
