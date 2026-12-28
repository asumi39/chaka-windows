using Chaka.CoreClient;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace Chaka.App.Theme;

public static class ChakaColors
{
    public static readonly Color Canvas = Color.FromArgb(0xFF, 0x0E, 0x13, 0x20);
    public static readonly Color Surface = Color.FromArgb(0xFF, 0x16, 0x1D, 0x2E);
    public static readonly Color SurfaceHover = Color.FromArgb(0xFF, 0x1E, 0x27, 0x3C);
    public static readonly Color Hairline = Color.FromArgb(0x14, 0xF4, 0xF7, 0xFC);
    public static readonly Color HairlineStrong = Color.FromArgb(0x29, 0xF4, 0xF7, 0xFC);
    public static readonly Color BarEmpty = Color.FromArgb(0x17, 0xF4, 0xF7, 0xFC);
    public static readonly Color BarEmptyHover = Color.FromArgb(0x3D, 0xF4, 0xF7, 0xFC);

    public static readonly Color Cobalt = Color.FromArgb(0xFF, 0x4E, 0x77, 0xCE);
    public static readonly Color CobaltBright = Color.FromArgb(0xFF, 0x6E, 0x96, 0xE8);
    public static readonly Color CobaltSoft = Color.FromArgb(0x24, 0x4E, 0x77, 0xCE);
    public static readonly Color Glacier = Color.FromArgb(0xFF, 0x41, 0xD1, 0xE0);
    public static readonly Color GlacierSoft = Color.FromArgb(0x24, 0x41, 0xD1, 0xE0);

    public static readonly Color Porcelain = Color.FromArgb(0xFF, 0xF4, 0xF7, 0xFC);
    public static readonly Color Muted = Color.FromArgb(0xFF, 0xAB, 0xB7, 0xCD);
    public static readonly Color Faint = Color.FromArgb(0xFF, 0x80, 0x8C, 0xA6);

    public static readonly Color Positive = Color.FromArgb(0xFF, 0x3E, 0xCF, 0x8E);
    public static readonly Color Warning = Color.FromArgb(0xFF, 0xF0, 0xB4, 0x29);
    public static readonly Color Slow = Color.FromArgb(0xFF, 0xF0, 0x88, 0x3E);
    public static readonly Color Danger = Color.FromArgb(0xFF, 0xEF, 0x7A, 0x82);

    public static SolidColorBrush Brush(Color c) => new(c);

    public static SolidColorBrush LatencyBrush(int ms) => Brush(LatencyTier.Grade(ms) switch
    {
        LatencyGrade.Positive => Positive,
        LatencyGrade.Warning => Warning,
        LatencyGrade.Slow => Slow,
        _ => Danger,
    });

    public static Color TrayStateColor(string trayState) => trayState switch
    {
        ProtocolV1.TrayProxy => CobaltBright,
        ProtocolV1.TrayProxyTailnet => Glacier,
        _ => Faint,
    };
}
