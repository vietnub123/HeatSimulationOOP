using System.Globalization;
using System.Windows;
using System.Windows.Media;
using HeatSim.Core;

namespace HeatSim.App;

public sealed class ProbeChart : FrameworkElement
{
    public RunResult? Result
    {
        get; set;
    }
    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.White, null, new Rect(RenderSize));
        if (Result is null || Result.Snapshots.Count < 2 || Result.Config.Probes.Count == 0)
            return;
        var snapshots = Result.Snapshots;
        double min = snapshots.Min(s => s.ProbeTemperatures.Min()), max = snapshots.Max(s => s.ProbeTemperatures.Max());
        if (max <= min)
            max = min + 1;
        double end = snapshots[^1].Time;
        if (end <= 0)
            return;
        double width = Math.Max(1, ActualWidth - 85), height = Math.Max(1, ActualHeight - 55);
        void Label(string text, Point p, Brush brush) => dc.DrawText(new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 11, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip), p);
        dc.DrawLine(new Pen(Brushes.Gray, 1), new(45, 15), new(45, 15 + height));
        dc.DrawLine(new Pen(Brushes.Gray, 1), new(45, 15 + height), new(45 + width, 15 + height));
        Label($"{max:G5} °C", new(0, 8), Brushes.DimGray);
        Label($"{min:G5}", new(0, height + 10), Brushes.DimGray);
        Label($"{end:G5} s", new(45 + width - 35, height + 22), Brushes.DimGray);
        Brush[] colors = [Brushes.Teal, Brushes.DarkOrange, Brushes.MediumPurple, Brushes.Crimson, Brushes.SteelBlue];
        for (int probe = 0; probe < Result.Config.Probes.Count; probe++)
        {
            var brush = colors[probe % colors.Length];
            Point? previous = null;
            foreach (var s in snapshots)
            {
                var p = new Point(45 + s.Time / end * width, 15 + (max - s.ProbeTemperatures[probe]) / (max - min) * height);
                if (previous.HasValue)
                    dc.DrawLine(new Pen(brush, 1.8), previous.Value, p);
                previous = p;
            }
            if (probe < 5)
                Label(Result.Config.Probes[probe].Name, new(75 + probe * 110, 0), brush);
        }
    }
}
