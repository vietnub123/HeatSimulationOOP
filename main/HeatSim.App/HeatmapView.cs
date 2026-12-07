using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using HeatSim.Core;

namespace HeatSim.App;

public sealed class HeatmapView : FrameworkElement
{
    public GridDomain? Domain
    {
        get; set;
    }
    public TemperatureGrid? Temperatures
    {
        get; set;
    }
    public Heater? Heater
    {
        get; set;
    }
    public IReadOnlyList<Probe> Probes { get; set; } = [];
    public bool ShowGrid { get; set; } = true;
    public double? ColorMinimum
    {
        get; set;
    }
    public double? ColorMaximum
    {
        get; set;
    }
    public Point2[] EditVertices { get; set; } = [];
    public event Action<Point2>? PhysicalClick;
    private Rect PlateRect()
    {
        if (Domain is null)
            return Rect.Empty;
        double scale = Math.Max(1, Math.Min(Math.Max(1, ActualWidth - 110) / Domain.Geometry.Width, Math.Max(1, ActualHeight - 55) / Domain.Geometry.Height));
        double w = Domain.Geometry.Width * scale, h = Domain.Geometry.Height * scale;
        return new(20 + (Math.Max(1, ActualWidth - 110) - w) / 2, 15 + (Math.Max(1, ActualHeight - 55) - h) / 2, w, h);
    }
    private Point Pixel(Point2 p, Rect rect) => new(rect.X + (p.X - Domain!.Geometry.MinX) / Domain.Geometry.Width * rect.Width, rect.Bottom - (p.Y - Domain.Geometry.MinY) / Domain.Geometry.Height * rect.Height);
    private Point2 Physical(Point p, Rect rect) => new(Domain!.Geometry.MinX + (p.X - rect.X) / rect.Width * Domain.Geometry.Width, Domain.Geometry.MinY + (rect.Bottom - p.Y) / rect.Height * Domain.Geometry.Height);
    public static Color ColorAt(double fraction)
    {
        Color[] colors = [Color.FromRgb(24, 46, 91), Color.FromRgb(25, 119, 165), Color.FromRgb(33, 181, 169), Color.FromRgb(244, 211, 82), Color.FromRgb(222, 81, 50)];
        double t = Math.Clamp(fraction, 0, 1) * (colors.Length - 1);
        int i = Math.Min(colors.Length - 2, (int)t);
        double w = t - i;
        return Color.FromRgb((byte)((1 - w) * colors[i].R + w * colors[i + 1].R), (byte)((1 - w) * colors[i].G + w * colors[i + 1].G), (byte)((1 - w) * colors[i].B + w * colors[i + 1].B));
    }
    private void Label(DrawingContext dc, string text, Point p, Brush? brush = null, double size = 12) => dc.DrawText(new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), size, brush ?? Brushes.DarkSlateGray, VisualTreeHelper.GetDpi(this).PixelsPerDip), p);
    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(245, 248, 249)), null, new Rect(RenderSize));
        if (Domain is null || Temperatures is null)
            return;
        var rect = PlateRect();
        var values = Temperatures.ToArray();
        double min = ColorMinimum ?? values.Min(), max = ColorMaximum ?? values.Max();
        if (max <= min)
            max = min + 1;
        var pixels = new byte[Domain.Nx * Domain.Ny * 4];
        foreach (var cell in Domain.Cells)
        {
            var color = ColorAt((Temperatures[cell.Index] - min) / (max - min));
            int index = ((Domain.Ny - 1 - cell.Row) * Domain.Nx + cell.Column) * 4;
            pixels[index] = color.B;
            pixels[index + 1] = color.G;
            pixels[index + 2] = color.R;
            pixels[index + 3] = 255;
        }
        var bitmap = BitmapSource.Create(Domain.Nx, Domain.Ny, 96, 96, PixelFormats.Bgra32, null, pixels, Domain.Nx * 4);
        bitmap.Freeze();
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor);
        dc.DrawImage(bitmap, rect);
        if (ShowGrid && Domain.Nx <= 100 && Domain.Ny <= 100)
        {
            var pen = new Pen(new SolidColorBrush(Color.FromArgb(60, 40, 60, 70)), 0.5);
            foreach (var cell in Domain.Cells)
            {
                double x = rect.X + cell.Column * rect.Width / Domain.Nx, y = rect.Bottom - (cell.Row + 1) * rect.Height / Domain.Ny;
                dc.DrawRectangle(null, pen, new Rect(x, y, rect.Width / Domain.Nx, rect.Height / Domain.Ny));
            }
        }
        var vertices = Domain.Geometry.Vertices;
        for (int i = 0; i < vertices.Count; i++)
        {
            Point a = Pixel(vertices[i], rect), b = Pixel(vertices[(i + 1) % vertices.Count], rect);
            dc.DrawLine(new Pen(Brushes.White, 2.5), a, b);
            dc.DrawLine(new Pen(Brushes.Black, 0.8), a, b);
            Label(dc, i.ToString(), new((a.X + b.X) / 2 + 3, (a.Y + b.Y) / 2 + 3), Brushes.Black);
        }
        if (Heater is not null)
        {
            var center = Pixel(Heater.Center, rect);
            var pen = new Pen(Heater.Enabled ? Brushes.White : Brushes.Gray, 2) { DashStyle = DashStyles.Dash };
            dc.DrawEllipse(null, pen, center, Heater.Radius / Domain.Geometry.Width * rect.Width, Heater.Radius / Domain.Geometry.Height * rect.Height);
            dc.DrawLine(pen, new(center.X - 4, center.Y), new(center.X + 4, center.Y));
            dc.DrawLine(pen, new(center.X, center.Y - 4), new(center.X, center.Y + 4));
        }
        foreach (var p in Probes)
        {
            var xy = Pixel(p.Position, rect);
            dc.DrawEllipse(Brushes.White, new Pen(Brushes.Black, 1), xy, 3, 3);
            Label(dc, p.Name, new(xy.X + 5, xy.Y + 5), Brushes.Black);
        }
        for (int i = 0; i < EditVertices.Length; i++)
        {
            var p = Pixel(EditVertices[i], rect);
            dc.DrawEllipse(Brushes.Magenta, null, p, 3, 3);
            if (i > 0)
                dc.DrawLine(new Pen(Brushes.Magenta, 1.5), Pixel(EditVertices[i - 1], rect), p);
        }
        double legendX = ActualWidth - 65, legendY = 25, legendH = Math.Max(30, ActualHeight - 90);
        for (int i = 0; i < 100; i++)
            dc.DrawRectangle(new SolidColorBrush(ColorAt(1 - i / 99.0)), null, new Rect(legendX, legendY + legendH * i / 100, 16, legendH / 100 + 1));
        Label(dc, $"{max:G5}", new(legendX - 8, legendY - 18));
        Label(dc, $"{min:G5}", new(legendX - 8, legendY + legendH + 3));
        Label(dc, "°C", new(legendX, legendY + legendH + 21));
        Label(dc, $"x →  {Domain.Geometry.Width:G4} m    y ↑ {Domain.Geometry.Height:G4} m", new(20, ActualHeight - 25));
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (Domain is null || Temperatures is null)
            return;
        var rect = PlateRect();
        var p = Physical(e.GetPosition(this), rect);
        int index = Domain.CellAt(p);
        ToolTip = index < 0 ? "Ngoài miền hoạt động" : $"x={p.X:G6} m; y={p.Y:G6} m\nTâm ô: ({Domain.Cells[index].Center.X:G6}; {Domain.Cells[index].Center.Y:G6}) m\nT={Temperatures[index]:F5} °C";
    }
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (Domain is not null && PlateRect().Contains(e.GetPosition(this)))
            PhysicalClick?.Invoke(Physical(e.GetPosition(this), PlateRect()));
    }
}
