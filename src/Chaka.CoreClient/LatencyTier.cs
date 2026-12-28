namespace Chaka.CoreClient;

/// <summary>
/// Calibrated 4-tier latency grading matching macOS ChakaTheme.latencyColor(ms:).
/// Tuned for real-world HTTPS URL-test RTTs rather than raw ICMP ping.
/// </summary>
public enum LatencyGrade
{
    Positive,
    Warning,
    Slow,
    Danger,
}

public static class LatencyTier
{
    public const string PositiveHex = "#3ECF8E";
    public const string WarningHex = "#F0B429";
    public const string SlowHex = "#F0883E";
    public const string DangerHex = "#EF7A82";

    public static LatencyGrade Grade(int ms)
    {
        if (ms < 0) return LatencyGrade.Danger;
        if (ms < 300) return LatencyGrade.Positive;
        if (ms < 700) return LatencyGrade.Warning;
        if (ms < 1200) return LatencyGrade.Slow;
        return LatencyGrade.Danger;
    }

    public static string ColorHex(int ms) => Grade(ms) switch
    {
        LatencyGrade.Positive => PositiveHex,
        LatencyGrade.Warning => WarningHex,
        LatencyGrade.Slow => SlowHex,
        _ => DangerHex,
    };
}
