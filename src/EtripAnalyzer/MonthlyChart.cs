using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace EtripAnalyzer;

/// <summary>
/// Column chart of km/kWh per month (one series, one axis from 0). Columns are capped at 24 px with a rounded
/// 4 px top, a dashed average reference line runs across the plot, and only the latest, best and worst months
/// carry a value label; hovering a column shows all of its figures.
/// </summary>
public sealed class MonthlyChart : FrameworkElement
{
    public static readonly DependencyProperty RowsProperty = DependencyProperty.Register(
        nameof(Rows), typeof(IReadOnlyList<PeriodRow>), typeof(MonthlyChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty AverageProperty = DependencyProperty.Register(
        nameof(Average), typeof(double?), typeof(MonthlyChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Months in date order; rows without a km/kWh figure leave an empty slot.</summary>
    public IReadOnlyList<PeriodRow>? Rows { get => (IReadOnlyList<PeriodRow>?)GetValue(RowsProperty); set => SetValue(RowsProperty, value); }
    public double? Average { get => (double?)GetValue(AverageProperty); set => SetValue(AverageProperty, value); }

    static readonly Brush Bar = Frozen(new SolidColorBrush(Color.FromRgb(0x25, 0x7D, 0xE0)));
    static readonly Brush BarHover = Frozen(new SolidColorBrush(Color.FromRgb(0x1A, 0x5F, 0xB0)));
    static readonly Brush TextPrimary = Frozen(new SolidColorBrush(Color.FromRgb(0x1F, 0x29, 0x37)));
    static readonly Brush TextSecondary = Frozen(new SolidColorBrush(Color.FromRgb(0x6B, 0x72, 0x80)));
    static readonly Pen Grid = Frozen(new Pen(Frozen(new SolidColorBrush(Color.FromRgb(0xE5, 0xE7, 0xEB))), 1));
    static readonly Pen Baseline = Frozen(new Pen(Frozen(new SolidColorBrush(Color.FromRgb(0xC4, 0xC8, 0xCF))), 1));
    static readonly Pen AveragePen = Frozen(new Pen(TextSecondary, 1.5) { DashStyle = new DashStyle([4, 2.7], 0) });
    static readonly Typeface Font = new("Segoe UI");
    static readonly Typeface FontBold = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    const double Left = 44, Right = 16, Top = 28, Bottom = 40, MaxBar = 24;
    readonly List<(Rect Hit, PeriodRow Row)> _hits = [];
    int _hover = -1;
    readonly ToolTip _tip = new() { Placement = System.Windows.Controls.Primitives.PlacementMode.Mouse };

    public MonthlyChart()
    {
        _tip.PlacementTarget = this;
    }

    protected override void OnRender(DrawingContext dc)
    {
        _hits.Clear();
        dc.DrawRectangle(Brushes.White, null, new Rect(RenderSize)); // also makes the whole area hit-testable
        var rows = Rows;
        double w = ActualWidth, h = ActualHeight;
        if (rows is null || rows.Count == 0 || w < 120 || h < 120)
        {
            DrawText(dc, "No trips with reported energy in the selected period.", new Point(Left, Top), TextSecondary, 13);
            return;
        }

        var plot = new Rect(Left, Top, Math.Max(1, w - Left - Right), Math.Max(1, h - Top - Bottom));
        double max = rows.Max(r => r.Stats.KmPerKWh ?? 0);
        if (Average is { } avg) max = Math.Max(max, avg);
        double step = NiceStep(max / 4);
        double yMax = Math.Max(step, Math.Ceiling(max / step) * step);
        if (yMax - max < step * 0.15) yMax += step; // leave room for the labels above the tallest column
        double Y(double v) => plot.Bottom - v / yMax * plot.Height;

        // Gridlines and y ticks
        for (double v = 0; v <= yMax + 1e-9; v += step)
        {
            double y = Math.Round(Y(v)) + 0.5;
            dc.DrawLine(v == 0 ? Baseline : Grid, new Point(plot.Left, y), new Point(plot.Right, y));
            var t = Text(v.ToString(step < 1 ? "N1" : "N0", CultureInfo.CurrentCulture), TextSecondary, 11);
            dc.DrawText(t, new Point(plot.Left - 8 - t.Width, y - t.Height / 2));
        }
        var unit = Text("km/kWh", TextSecondary, 11);
        dc.DrawText(unit, new Point(plot.Left - 8 - unit.Width + 4, plot.Top - unit.Height - 10));

        // Which months get a direct label: the latest, the best and the worst.
        var valued = rows.Select((r, i) => (r, i)).Where(x => x.r.Stats.KmPerKWh is not null).ToList();
        var labelled = new HashSet<int>();
        if (valued.Count > 0)
        {
            labelled.Add(valued[^1].i);
            labelled.Add(valued.MaxBy(x => x.r.Stats.KmPerKWh)!.i);
            labelled.Add(valued.MinBy(x => x.r.Stats.KmPerKWh)!.i);
        }

        double slot = plot.Width / rows.Count;
        double barW = Math.Min(MaxBar, Math.Max(4, slot - 2));
        for (int i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            double cx = plot.Left + slot * (i + 0.5);
            _hits.Add((new Rect(plot.Left + slot * i, plot.Top, slot, plot.Height + Bottom), row));

            // Month label (and year under January or the first column)
            var start = row.PeriodStart;
            var m = Text(start.ToString("MMM", CultureInfo.CurrentCulture), i == _hover ? TextPrimary : TextSecondary, 11);
            dc.DrawText(m, new Point(cx - m.Width / 2, plot.Bottom + 6));
            if (i == 0 || start.Month == 1)
            {
                var yr = Text(start.Year.ToString(CultureInfo.CurrentCulture), TextSecondary, 11);
                dc.DrawText(yr, new Point(cx - yr.Width / 2, plot.Bottom + 6 + m.Height));
            }

            if (row.Stats.KmPerKWh is not { } v) continue;
            double top = Y(v);
            var geo = TopRoundedBar(new Rect(cx - barW / 2, top, barW, plot.Bottom - top), Math.Min(4, barW / 2));
            dc.DrawGeometry(i == _hover ? BarHover : Bar, null, geo);

            if (labelled.Contains(i) || i == _hover)
            {
                var label = Text(v.ToString("N2", CultureInfo.CurrentCulture), TextPrimary, 12, bold: true);
                dc.DrawText(label, new Point(cx - label.Width / 2, top - label.Height - 3));
            }
        }

        // Average reference line, over the columns, ending in its name and number.
        if (Average is { } a && a > 0)
        {
            double y = Math.Round(Y(a)) + 0.5;
            dc.DrawLine(AveragePen, new Point(plot.Left, y), new Point(plot.Right, y));
            var t = Text($"Average {a.ToString("N2", CultureInfo.CurrentCulture)}", TextSecondary, 11);
            var bg = new Rect(plot.Right - t.Width - 6, y - t.Height - 2, t.Width + 6, t.Height);
            dc.DrawRectangle(Brushes.White, null, bg);
            dc.DrawText(t, new Point(bg.X + 3, bg.Y));
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var p = e.GetPosition(this);
        int idx = _hits.FindIndex(x => x.Hit.Contains(p));
        if (idx != _hover)
        {
            _hover = idx;
            InvalidateVisual();
            _tip.IsOpen = false; // reopen so the tooltip follows the mouse to the new column
            if (idx >= 0) { _tip.Content = TipText(_hits[idx].Row); _tip.IsOpen = true; }
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        _hover = -1;
        _tip.IsOpen = false;
        InvalidateVisual();
        base.OnMouseLeave(e);
    }

    static string TipText(PeriodRow r)
    {
        var c = CultureInfo.CurrentCulture;
        var s = r.Stats;
        string Fmt(double? v, string f) => v?.ToString(f, c) ?? "–";
        var text = $"{r.Label}\n{Fmt(s.KmPerKWh, "N2")} km/kWh\n{s.Count} trips · {s.TotalKm.ToString("N0", c)} km · {s.TotalKWh.ToString("N1", c)} kWh reported";
        if (s.HasEstimates) text += $"\nIncl. estimates: ~{Fmt(s.KmPerKWhInclEstimates, "N2")} km/kWh, ~{s.KWhInclEstimates.ToString("N1", c)} kWh";
        if (s.HasGaps) text += $"\nUnrecorded driving: {s.GapKm.ToString("N1", c)} km";
        return text;
    }

    static Geometry TopRoundedBar(Rect r, double radius)
    {
        radius = Math.Min(radius, r.Height);
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(new Point(r.Left, r.Bottom), true, true);
            ctx.LineTo(new Point(r.Left, r.Top + radius), false, false);
            ctx.ArcTo(new Point(r.Left + radius, r.Top), new Size(radius, radius), 0, false, SweepDirection.Clockwise, false, false);
            ctx.LineTo(new Point(r.Right - radius, r.Top), false, false);
            ctx.ArcTo(new Point(r.Right, r.Top + radius), new Size(radius, radius), 0, false, SweepDirection.Clockwise, false, false);
            ctx.LineTo(new Point(r.Right, r.Bottom), false, false);
        }
        g.Freeze();
        return g;
    }

    static double NiceStep(double raw)
    {
        if (raw <= 0) return 1;
        double mag = Math.Pow(10, Math.Floor(Math.Log10(raw)));
        double n = raw / mag;
        return (n <= 1 ? 1 : n <= 2 ? 2 : n <= 2.5 ? 2.5 : n <= 5 ? 5 : 10) * mag;
    }

    FormattedText Text(string s, Brush b, double size, bool bold = false) =>
        new(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, bold ? FontBold : Font, size, b,
            VisualTreeHelper.GetDpi(this).PixelsPerDip);

    void DrawText(DrawingContext dc, string s, Point p, Brush b, double size) => dc.DrawText(Text(s, b, size), p);

    static T Frozen<T>(T f) where T : Freezable { f.Freeze(); return f; }
}
