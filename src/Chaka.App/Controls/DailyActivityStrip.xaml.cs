using Chaka.App.Theme;
using Chaka.CoreClient;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace Chaka.App.Controls;

public sealed partial class DailyActivityStrip : UserControl
{
    private const int SlotCount = 14;
    private readonly DailyTrafficPoint?[] _slots = new DailyTrafficPoint?[SlotCount];
    private readonly Border[] _slotBars = new Border[SlotCount];
    private L10n _l10n = L10n.For(ResolvedLocale.En);
    private string? _expiry;
    private long _peak;
    private Color _tint = ChakaColors.Cobalt;
    private int? _hoveredIndex;

    public DailyActivityStrip()
    {
        InitializeComponent();
        for (int i = 0; i < SlotCount; i++)
        {
            int idx = i;
            BarsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var rect = new Border
            {
                Height = 1,
                VerticalAlignment = VerticalAlignment.Bottom,
                CornerRadius = new CornerRadius(0),
                Background = ChakaColors.Brush(ChakaColors.BarEmpty),
            };
            _slotBars[i] = rect;

            var hit = new Grid { Background = ChakaColors.Brush(Color.FromArgb(0, 0, 0, 0)) };
            hit.Children.Add(rect);
            hit.PointerEntered += (_, _) =>
            {
                if (_hoveredIndex == idx) return;
                _hoveredIndex = idx;
                UpdateBarsInPlace();
                RenderCaption();
            };
            hit.PointerExited += (_, _) =>
            {
                if (_hoveredIndex != idx) return;
                _hoveredIndex = null;
                UpdateBarsInPlace();
                RenderCaption();
            };

            Grid.SetColumn(hit, i);
            BarsGrid.Children.Add(hit);
        }
    }

    public void Update(L10n l10n, IReadOnlyList<DailyTrafficPoint>? points, string? expiry, bool isOverQuota)
    {
        _l10n = l10n;
        _expiry = expiry;
        _tint = isOverQuota ? ChakaColors.Danger : ChakaColors.Cobalt;

        Array.Clear(_slots, 0, SlotCount);
        var list = points ?? [];
        if (list.Count >= SlotCount)
        {
            for (int i = 0; i < SlotCount; i++)
                _slots[i] = list[list.Count - SlotCount + i];
        }
        else
        {
            int offset = SlotCount - list.Count;
            for (int i = 0; i < list.Count; i++)
                _slots[offset + i] = list[i];
        }

        _peak = 0;
        foreach (var p in _slots)
            if (p is not null && p.TotalBytes > _peak) _peak = p.TotalBytes;

        UpdateBarsInPlace();
        RenderCaption();
    }

    private void UpdateBarsInPlace()
    {
        for (int i = 0; i < SlotCount; i++)
        {
            long bytes = Math.Max(0, _slots[i]?.TotalBytes ?? 0);
            double ratio = _peak > 0 ? (double)bytes / _peak : 0;
            double barHeight = bytes > 0 ? Math.Max(2, 11 * ratio) : 1;
            bool hovered = _hoveredIndex == i;

            Color fill = bytes > 0
                ? (hovered ? _tint : Color.FromArgb(0xB8, _tint.R, _tint.G, _tint.B))
                : (hovered ? ChakaColors.BarEmptyHover : ChakaColors.BarEmpty);

            var rect = _slotBars[i];
            rect.Height = barHeight;
            rect.CornerRadius = bytes > 0 ? new CornerRadius(1.5, 1.5, 0, 0) : new CornerRadius(0);
            rect.Background = ChakaColors.Brush(fill);
        }
    }

    private void RenderCaption()
    {
        if (_hoveredIndex is int idx && idx >= 0 && idx < SlotCount)
        {
            var pt = _slots[idx];
            if (pt is not null)
            {
                var parts = pt.Day.Split('-');
                var shortDay = parts.Length == 3 ? $"{parts[1]}-{parts[2]}" : pt.Day;
                LeftLabel.Text = $"{shortDay}  {ByteFormat.Human(pt.TotalBytes)}";
                LeftLabel.Foreground = ChakaColors.Brush(ChakaColors.Porcelain);
            }
            else
            {
                LeftLabel.Text = _l10n.Text(L10nKey.NoData);
                LeftLabel.Foreground = ChakaColors.Brush(ChakaColors.Muted);
            }
        }
        else
        {
            LeftLabel.Text = !string.IsNullOrEmpty(_expiry)
                ? _l10n.Format(L10nKey.ExpiresPrefix, _expiry)
                : _l10n.Text(L10nKey.ThisMonth);
            LeftLabel.Foreground = ChakaColors.Brush(ChakaColors.Faint);
        }

        RightLabel.Text = _peak > 0
            ? _l10n.Format(L10nKey.PeakPrefix, ByteFormat.Human(_peak))
            : _l10n.Text(L10nKey.NoUsageYet);
    }
}
