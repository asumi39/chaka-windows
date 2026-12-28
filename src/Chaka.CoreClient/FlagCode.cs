namespace Chaka.CoreClient;

/// <summary>
/// Extracts 2-letter uppercase ISO 3166-1 alpha-2 country codes from Regional Indicator
/// flag emojis, structured region IDs, or node names. Needed on Windows because
/// Segoe UI Emoji intentionally omits country flag glyphs.
/// </summary>
public static class FlagCode
{
    private const int RegionalIndicatorStart = 0x1F1E6;
    private const int RegionalIndicatorEnd = 0x1F1FF;

    // Non-country prefixes used by Chaka backend group/region IDs (e.g. cf_relay).
    private static readonly HashSet<string> NonCountryPrefixes = new(StringComparer.OrdinalIgnoreCase)
    {
        "cf", "cdn", "other", "all", "auto", "direct", "global", "relay",
    };

    public static string? ExtractIsoCode(string? regionFlag, string? region = null, string? nodeName = null)
    {
        var fromEmoji = ExtractFromRegionalIndicators(regionFlag);
        if (fromEmoji is not null) return fromEmoji;

        var fromRegion = ExtractFromRegionId(region);
        if (fromRegion is not null) return fromRegion;

        return ExtractFromRegionalIndicators(nodeName);
    }

    private static string? ExtractFromRegionalIndicators(string? raw)
    {
        if (string.IsNullOrEmpty(raw)) return null;
        int prev = -1;
        foreach (var rune in raw.EnumerateRunes())
        {
            int v = rune.Value;
            if (v >= RegionalIndicatorStart && v <= RegionalIndicatorEnd)
            {
                if (prev >= 0)
                {
                    char c1 = (char)('A' + (prev - RegionalIndicatorStart));
                    char c2 = (char)('A' + (v - RegionalIndicatorStart));
                    return string.Create(2, (c1, c2), static (span, state) =>
                    {
                        span[0] = state.c1;
                        span[1] = state.c2;
                    });
                }
                prev = v;
            }
            else
            {
                prev = -1;
            }
        }
        return null;
    }

    private static string? ExtractFromRegionId(string? region)
    {
        if (string.IsNullOrWhiteSpace(region)) return null;
        var s = region.Trim();
        var sepIdx = s.IndexOfAny(['_', '-', ' ']);
        var candidate = sepIdx > 0 ? s[..sepIdx] : s;
        if (candidate.Length != 2) return null;
        if (!IsAsciiLetter(candidate[0]) || !IsAsciiLetter(candidate[1])) return null;
        if (NonCountryPrefixes.Contains(candidate)) return null;
        return candidate.ToUpperInvariant();
    }

    private static bool IsAsciiLetter(char c) =>
        (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z');
}
