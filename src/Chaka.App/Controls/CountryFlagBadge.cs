using Chaka.App.Theme;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Windows.UI;

namespace Chaka.App.Controls;

/// <summary>
/// Crisp DPI-independent vector country flag badge for Windows 10/11, replacing
/// Unicode Regional Indicator emojis that Segoe UI Emoji renders as monochrome letters.
/// </summary>
public sealed class CountryFlagBadge : UserControl
{
    private readonly Border _frame;
    private string? _lastCode = "__unset__";

    public CountryFlagBadge()
    {
        _frame = new Border
        {
            CornerRadius = new CornerRadius(2),
            BorderThickness = new Thickness(0.75),
            BorderBrush = ChakaColors.Brush(Color.FromArgb(0x2E, 0xFF, 0xFF, 0xFF)),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
        };
        Content = _frame;
        IsHitTestVisible = false;
    }

    public void SetCountryCode(string? isoCode)
    {
        var normalized = string.IsNullOrWhiteSpace(isoCode) ? null : isoCode.Trim().ToUpperInvariant();
        if (string.Equals(_lastCode, normalized, StringComparison.Ordinal))
            return;
        _lastCode = normalized;

        if (normalized is null)
        {
            _frame.BorderThickness = new Thickness(0);
            _frame.Background = null;
            _frame.Child = new FontIcon
            {
                Glyph = "\uE774",
                FontSize = 11.5,
                Foreground = ChakaColors.Brush(ChakaColors.Muted),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
            return;
        }

        _frame.BorderThickness = new Thickness(0.75);
        _frame.BorderBrush = ChakaColors.Brush(Color.FromArgb(0x2E, 0xFF, 0xFF, 0xFF));

        var canvas = BuildFlagCanvas(normalized);
        if (canvas is not null)
        {
            _frame.Background = null;
            _frame.Child = new Viewbox
            {
                Stretch = Stretch.UniformToFill,
                Child = canvas,
            };
        }
        else
        {
            _frame.Background = ChakaColors.Brush(ChakaColors.SurfaceHover);
            _frame.Child = new TextBlock
            {
                Text = normalized.Length > 2 ? normalized[..2] : normalized,
                FontSize = 8.5,
                FontWeight = Microsoft.UI.Text.FontWeights.Bold,
                Foreground = ChakaColors.Brush(ChakaColors.Porcelain),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
        }
    }

    private static Canvas? BuildFlagCanvas(string code) => code switch
    {
        "US" => BuildUS(),
        "JP" => BuildJP(),
        "HK" => BuildHK(),
        "SG" => BuildSG(),
        "TW" => BuildTW(),
        "KR" => BuildKR(),
        "GB" or "UK" => BuildGB(),
        "DE" => BuildHorizontalTricolor(Hex(0x00, 0x00, 0x00), Hex(0xDD, 0x00, 0x00), Hex(0xFF, 0xCE, 0x00)),
        "NL" => BuildHorizontalTricolor(Hex(0xAE, 0x1C, 0x28), Hex(0xFF, 0xFF, 0xFF), Hex(0x21, 0x46, 0x8B)),
        "FR" => BuildVerticalTricolor(Hex(0x00, 0x23, 0x95), Hex(0xFF, 0xFF, 0xFF), Hex(0xED, 0x29, 0x39)),
        "CA" => BuildCA(),
        "AU" => BuildAU(),
        "CH" => BuildCH(),
        "SE" => BuildSE(),
        "IN" => BuildIN(),
        "BR" => BuildBR(),
        "CN" => BuildCN(),
        _ => null,
    };

    private static Color Hex(byte r, byte g, byte b) => Color.FromArgb(0xFF, r, g, b);

    private static Canvas NewCanvas(Color bg) => new()
    {
        Width = 24,
        Height = 16,
        Background = ChakaColors.Brush(bg),
    };

    private static void AddRect(Canvas c, double x, double y, double w, double h, Color color)
    {
        var r = new Rectangle { Width = w, Height = h, Fill = ChakaColors.Brush(color) };
        Canvas.SetLeft(r, x);
        Canvas.SetTop(r, y);
        c.Children.Add(r);
    }

    private static void AddCircle(Canvas c, double cx, double cy, double radius, Color color)
    {
        var e = new Ellipse { Width = radius * 2, Height = radius * 2, Fill = ChakaColors.Brush(color) };
        Canvas.SetLeft(e, cx - radius);
        Canvas.SetTop(e, cy - radius);
        c.Children.Add(e);
    }

    private static void AddRing(Canvas c, double cx, double cy, double radius, double stroke, Color color)
    {
        var e = new Ellipse
        {
            Width = radius * 2,
            Height = radius * 2,
            Stroke = ChakaColors.Brush(color),
            StrokeThickness = stroke,
        };
        Canvas.SetLeft(e, cx - radius);
        Canvas.SetTop(e, cy - radius);
        c.Children.Add(e);
    }

    private static void AddPoly(Canvas c, Color color, params (double X, double Y)[] pts)
    {
        var p = new Polygon { Fill = ChakaColors.Brush(color) };
        foreach (var pt in pts) p.Points.Add(new Point(pt.X, pt.Y));
        c.Children.Add(p);
    }

    private static void AddLine(Canvas c, double x1, double y1, double x2, double y2, double thickness, Color color)
    {
        c.Children.Add(new Line
        {
            X1 = x1,
            Y1 = y1,
            X2 = x2,
            Y2 = y2,
            Stroke = ChakaColors.Brush(color),
            StrokeThickness = thickness,
        });
    }

    private static Canvas BuildUS()
    {
        var white = Hex(0xFF, 0xFF, 0xFF);
        var red = Hex(0xB2, 0x22, 0x34);
        var navy = Hex(0x3C, 0x3B, 0x6E);
        var c = NewCanvas(white);
        double stripeH = 16.0 / 13.0;
        for (int i = 0; i < 13; i += 2)
            AddRect(c, 0, i * stripeH, 24, stripeH + 0.15, red);
        AddRect(c, 0, 0, 10.2, stripeH * 7, navy);
        for (int row = 0; row < 4; row++)
        {
            for (int col = 0; col < 5; col++)
                AddCircle(c, 1.3 + col * 1.9, 1.2 + row * 2.0, 0.42, white);
        }
        return c;
    }

    private static Canvas BuildJP()
    {
        var c = NewCanvas(Hex(0xFF, 0xFF, 0xFF));
        AddCircle(c, 12, 8, 4.6, Hex(0xBC, 0x00, 0x2D));
        return c;
    }

    private static Canvas BuildHK()
    {
        var white = Hex(0xFF, 0xFF, 0xFF);
        var c = NewCanvas(Hex(0xDE, 0x29, 0x10));
        for (int i = 0; i < 5; i++)
        {
            double angle = i * (2 * Math.PI / 5.0) - Math.PI / 2.0;
            AddCircle(c, 12 + Math.Cos(angle) * 2.5, 8 + Math.Sin(angle) * 2.5, 1.7, white);
        }
        AddCircle(c, 12, 8, 1.1, Hex(0xDE, 0x29, 0x10));
        return c;
    }

    private static Canvas BuildSG()
    {
        var red = Hex(0xEF, 0x33, 0x40);
        var white = Hex(0xFF, 0xFF, 0xFF);
        var c = NewCanvas(white);
        AddRect(c, 0, 0, 24, 8, red);
        AddCircle(c, 5.2, 4, 2.5, white);
        AddCircle(c, 6.2, 4, 2.1, red);
        for (int i = 0; i < 5; i++)
        {
            double angle = i * (2 * Math.PI / 5.0) - Math.PI / 2.0;
            AddCircle(c, 7.6 + Math.Cos(angle) * 1.4, 4 + Math.Sin(angle) * 1.4, 0.42, white);
        }
        return c;
    }

    private static Canvas BuildTW()
    {
        var red = Hex(0xFE, 0x00, 0x00);
        var blue = Hex(0x00, 0x00, 0x95);
        var white = Hex(0xFF, 0xFF, 0xFF);
        var c = NewCanvas(red);
        AddRect(c, 0, 0, 12, 8, blue);
        AddCircle(c, 6, 4, 2.1, white);
        return c;
    }

    private static Canvas BuildKR()
    {
        var red = Hex(0xCD, 0x2E, 0x3A);
        var blue = Hex(0x00, 0x47, 0xA0);
        var black = Hex(0x11, 0x11, 0x11);
        var c = NewCanvas(Hex(0xFF, 0xFF, 0xFF));
        AddCircle(c, 12, 8, 3.6, red);
        AddPoly(c, blue, (8.4, 8), (8.6, 9.6), (9.5, 10.7), (10.7, 11.4), (12, 11.6), (13.3, 11.4), (14.5, 10.7), (15.4, 9.6), (15.6, 8));
        AddCircle(c, 10.2, 8, 1.8, red);
        AddCircle(c, 13.8, 8, 1.8, blue);
        AddLine(c, 4.2, 3.2, 6.2, 1.8, 0.9, black);
        AddLine(c, 4.9, 4.1, 6.9, 2.7, 0.9, black);
        AddLine(c, 17.8, 1.8, 19.8, 3.2, 0.9, black);
        AddLine(c, 17.1, 2.7, 19.1, 4.1, 0.9, black);
        AddLine(c, 4.2, 12.8, 6.2, 14.2, 0.9, black);
        AddLine(c, 17.8, 14.2, 19.8, 12.8, 0.9, black);
        return c;
    }

    private static Canvas BuildGB()
    {
        var navy = Hex(0x01, 0x21, 0x69);
        var white = Hex(0xFF, 0xFF, 0xFF);
        var red = Hex(0xC8, 0x10, 0x2E);
        var c = NewCanvas(navy);
        AddLine(c, 0, 0, 24, 16, 3.2, white);
        AddLine(c, 24, 0, 0, 16, 3.2, white);
        AddLine(c, 0, 0, 24, 16, 1.4, red);
        AddLine(c, 24, 0, 0, 16, 1.4, red);
        AddRect(c, 0, 5.6, 24, 4.8, white);
        AddRect(c, 9.6, 0, 4.8, 16, white);
        AddRect(c, 0, 6.6, 24, 2.8, red);
        AddRect(c, 10.6, 0, 2.8, 16, red);
        return c;
    }

    private static Canvas BuildHorizontalTricolor(Color top, Color mid, Color bot)
    {
        var c = NewCanvas(mid);
        AddRect(c, 0, 0, 24, 5.4, top);
        AddRect(c, 0, 10.6, 24, 5.4, bot);
        return c;
    }

    private static Canvas BuildVerticalTricolor(Color left, Color mid, Color right)
    {
        var c = NewCanvas(mid);
        AddRect(c, 0, 0, 8, 16, left);
        AddRect(c, 16, 0, 8, 16, right);
        return c;
    }

    private static Canvas BuildCA()
    {
        var red = Hex(0xFF, 0x00, 0x00);
        var c = NewCanvas(Hex(0xFF, 0xFF, 0xFF));
        AddRect(c, 0, 0, 6, 16, red);
        AddRect(c, 18, 0, 6, 16, red);
        AddPoly(c, red, (12, 3.8), (13.2, 6.2), (15.4, 5.8), (14.4, 8.2), (15.2, 9.6), (12.6, 9.6), (12.5, 12.2), (11.5, 12.2), (11.4, 9.6), (8.8, 9.6), (9.6, 8.2), (8.6, 5.8), (10.8, 6.2));
        return c;
    }

    private static Canvas BuildAU()
    {
        var navy = Hex(0x00, 0x00, 0x8B);
        var white = Hex(0xFF, 0xFF, 0xFF);
        var red = Hex(0xFF, 0x00, 0x00);
        var c = NewCanvas(navy);
        AddLine(c, 0, 0, 12, 8, 1.8, white);
        AddLine(c, 12, 0, 0, 8, 1.8, white);
        AddLine(c, 0, 0, 12, 8, 0.8, red);
        AddLine(c, 12, 0, 0, 8, 0.8, red);
        AddRect(c, 0, 2.8, 12, 2.4, white);
        AddRect(c, 4.8, 0, 2.4, 8, white);
        AddRect(c, 0, 3.3, 12, 1.4, red);
        AddRect(c, 5.3, 0, 1.4, 8, red);
        AddCircle(c, 6, 12, 1.2, white);
        AddCircle(c, 18.2, 4.0, 0.75, white);
        AddCircle(c, 15.8, 7.2, 0.75, white);
        AddCircle(c, 20.6, 6.6, 0.75, white);
        AddCircle(c, 18.0, 12.2, 0.8, white);
        AddCircle(c, 19.6, 9.4, 0.5, white);
        return c;
    }

    private static Canvas BuildCH()
    {
        var white = Hex(0xFF, 0xFF, 0xFF);
        var c = NewCanvas(Hex(0xDA, 0x29, 0x1C));
        AddRect(c, 10.2, 3.2, 3.6, 9.6, white);
        AddRect(c, 7.2, 6.2, 9.6, 3.6, white);
        return c;
    }

    private static Canvas BuildSE()
    {
        var yellow = Hex(0xFE, 0xCC, 0x02);
        var c = NewCanvas(Hex(0x00, 0x6A, 0xA7));
        AddRect(c, 6.8, 0, 2.8, 16, yellow);
        AddRect(c, 0, 6.6, 24, 2.8, yellow);
        return c;
    }

    private static Canvas BuildIN()
    {
        var c = NewCanvas(Hex(0xFF, 0xFF, 0xFF));
        AddRect(c, 0, 0, 24, 5.4, Hex(0xFF, 0x99, 0x33));
        AddRect(c, 0, 10.6, 24, 5.4, Hex(0x13, 0x88, 0x08));
        AddRing(c, 12, 8, 2.0, 0.65, Hex(0x00, 0x00, 0x80));
        return c;
    }

    private static Canvas BuildBR()
    {
        var c = NewCanvas(Hex(0x00, 0x9C, 0x3B));
        AddPoly(c, Hex(0xFF, 0xDF, 0x00), (12, 2.2), (21.6, 8), (12, 13.8), (2.4, 8));
        AddCircle(c, 12, 8, 3.1, Hex(0x00, 0x27, 0x76));
        AddLine(c, 9.1, 7.4, 14.9, 8.6, 0.7, Hex(0xFF, 0xFF, 0xFF));
        return c;
    }

    private static Canvas BuildCN()
    {
        var gold = Hex(0xFF, 0xDE, 0x00);
        var c = NewCanvas(Hex(0xDE, 0x29, 0x10));
        AddCircle(c, 4.4, 4.6, 1.9, gold);
        AddCircle(c, 8.0, 2.2, 0.65, gold);
        AddCircle(c, 9.4, 3.8, 0.65, gold);
        AddCircle(c, 9.4, 5.8, 0.65, gold);
        AddCircle(c, 8.0, 7.2, 0.65, gold);
        return c;
    }
}
