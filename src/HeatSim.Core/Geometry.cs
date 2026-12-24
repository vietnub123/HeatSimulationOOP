namespace HeatSim.Core;

public readonly record struct Point2(double X, double Y)
{
    public double Distance(Point2 p) => Math.Sqrt((X - p.X) * (X - p.X) + (Y - p.Y) * (Y - p.Y));
    public bool IsFinite => double.IsFinite(X) && double.IsFinite(Y);
}

public sealed class PlateGeometry
{
    public IReadOnlyList<Point2> Vertices
    {
        get;
    }
    public double MinX
    {
        get;
    }
    public double MinY
    {
        get;
    }
    public double Width
    {
        get;
    }
    public double Height
    {
        get;
    }
    public double Tolerance
    {
        get;
    }
    public PlateGeometry(IEnumerable<Point2> vertices)
    {
        var p = vertices.ToArray();
        if (p.Length < 3 || p.Length > 1000 || p.Any(a => !a.IsFinite))
            throw new ArgumentException("Đa giác cần 3–1000 đỉnh hữu hạn.");
        MinX = p.Min(a => a.X);
        MinY = p.Min(a => a.Y);
        Width = p.Max(a => a.X) - MinX;
        Height = p.Max(a => a.Y) - MinY;
        if (!double.IsFinite(Width + Height) || Width <= 0 || Height <= 0)
            throw new ArgumentException("Kích thước đa giác phải dương, hữu hạn.");
        Tolerance = Math.Max(Width, Height) * 1e-10;
        double area = 0;
        for (int i = 0; i < p.Length; i++)
        {
            var a = p[i];
            var b = p[(i + 1) % p.Length];
            if (a.Distance(b) <= Tolerance)
                throw new ArgumentException($"Cạnh {i} dài bằng 0.");
            area += (a.X - MinX) * (b.Y - MinY) - (b.X - MinX) * (a.Y - MinY);
            for (int j = i + 1; j < p.Length; j++)
            {
                if (j == i + 1 || (i == 0 && j == p.Length - 1))
                    continue;
                if (Intersects(a, b, p[j], p[(j + 1) % p.Length], Tolerance))
                    throw new ArgumentException($"Đa giác tự giao/chạm tại cạnh {i}, {j}.");
            }
        }
        if (!double.IsFinite(area) || Math.Abs(area) <= Tolerance * Math.Max(Width, Height))
            throw new ArgumentException("Diện tích đa giác bằng 0 hoặc quá nhỏ.");
        for (int i = 0; i < p.Length; i++)
        {
            var a = p[(i + p.Length - 1) % p.Length];
            var b = p[i];
            var c = p[(i + 1) % p.Length];
            if (DistanceToSegment(c, a, b) <= Tolerance || DistanceToSegment(a, b, c) <= Tolerance)
                throw new ArgumentException("Hai cạnh kề chồng nhau.");
        }
        Vertices = Array.AsReadOnly(p);
    }
    private static double Cross(Point2 a, Point2 b, Point2 c) => (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
    private static bool Intersects(Point2 a, Point2 b, Point2 c, Point2 d, double eps)
    {
        if (DistanceToSegment(a, c, d) <= eps || DistanceToSegment(b, c, d) <= eps || DistanceToSegment(c, a, b) <= eps || DistanceToSegment(d, a, b) <= eps)
            return true;
        return Math.Sign(Cross(a, b, c)) != Math.Sign(Cross(a, b, d)) && Math.Sign(Cross(c, d, a)) != Math.Sign(Cross(c, d, b));
    }
    public static double DistanceToSegment(Point2 p, Point2 a, Point2 b)
    {
        double x = b.X - a.X, y = b.Y - a.Y, t = Math.Clamp(((p.X - a.X) * x + (p.Y - a.Y) * y) / (x * x + y * y), 0, 1);
        return p.Distance(new(a.X + t * x, a.Y + t * y));
    }
    public bool Contains(Point2 p)
    {
        bool inside = false;
        for (int i = 0, j = Vertices.Count - 1; i < Vertices.Count; j = i++)
        {
            var a = Vertices[j];
            var b = Vertices[i];
            if (DistanceToSegment(p, a, b) <= Tolerance)
                return true;
            if ((a.Y > p.Y) != (b.Y > p.Y) && p.X < (b.X - a.X) * (p.Y - a.Y) / (b.Y - a.Y) + a.X)
                inside = !inside;
        }
        return inside;
    }
    public bool ContainsCircle(Point2 p, double radius) => p.IsFinite && double.IsFinite(radius) && radius > 0 && Contains(p) && Enumerable.Range(0, Vertices.Count).All(i => DistanceToSegment(p, Vertices[i], Vertices[(i + 1) % Vertices.Count]) + Tolerance >= radius);
    public int NearestSegment(Point2 p) => Enumerable.Range(0, Vertices.Count).MinBy(i => DistanceToSegment(p, Vertices[i], Vertices[(i + 1) % Vertices.Count]));
    public static PlateGeometry Rectangle(double w, double h) => new([new(0, 0), new(w, 0), new(w, h), new(0, h)]);
}
public sealed record GridCell(int Index, int Column, int Row, Point2 Center);
public sealed record InteriorFace(int A, int B, double Area, double Distance);
public sealed record BoundaryFace(int Cell, int Segment, double Area, double HalfDistance);
public sealed class GridDomain
{
    public PlateGeometry Geometry
    {
        get;
    }
    public int Nx
    {
        get;
    }
    public int Ny
    {
        get;
    }
    public double Dx => Geometry.Width / Nx;
    public double Dy => Geometry.Height / Ny;
    public double Thickness
    {
        get;
    }
    public double CellVolume => Dx * Dy * Thickness;
    public IReadOnlyList<GridCell> Cells
    {
        get;
    }
    public IReadOnlyList<InteriorFace> InteriorFaces
    {
        get;
    }
    public IReadOnlyList<BoundaryFace> BoundaryFaces
    {
        get;
    }
    private readonly int[] map;
    internal GridDomain(PlateGeometry geometry, int nx, int ny, double thickness, int[] map, List<GridCell> cells, List<InteriorFace> faces, List<BoundaryFace> boundaries)
    {
        Geometry = geometry;
        Nx = nx;
        Ny = ny;
        Thickness = thickness;
        this.map = map;
        Cells = cells.AsReadOnly();
        InteriorFaces = faces.AsReadOnly();
        BoundaryFaces = boundaries.AsReadOnly();
    }
    public int CellAt(int c, int r) => c < 0 || r < 0 || c >= Nx || r >= Ny ? -1 : map[r * Nx + c];
    public int CellAt(Point2 p) => CellAt((int)Math.Floor((p.X - Geometry.MinX) / Dx), (int)Math.Floor((p.Y - Geometry.MinY) / Dy));
}
public static class GridBuilder
{
    public static GridDomain Build(PlateGeometry geometry, int nx, int ny, double thickness, int maxCells = 200000)
    {
        if (nx < 2 || ny < 2 || nx > 1000 || ny > 1000 || (long)nx * ny > maxCells)
            throw new ArgumentException($"Lưới cần ≥2×2, ≤1000 mỗi chiều, ≤{maxCells} ô bao.");
        Guard.Positive(thickness, "Bề dày");
        double dx = geometry.Width / nx, dy = geometry.Height / ny;
        var map = Enumerable.Repeat(-1, nx * ny).ToArray();
        var cells = new List<GridCell>();
        for (int r = 0; r < ny; r++)
            for (int c = 0; c < nx; c++)
            {
                var p = new Point2(geometry.MinX + (c + 0.5) * dx, geometry.MinY + (r + 0.5) * dy);
                if (geometry.Contains(p))
                {
                    map[r * nx + c] = cells.Count;
                    cells.Add(new(cells.Count, c, r, p));
                }
            }
        if (cells.Count == 0)
            throw new ArgumentException("Lưới quá thô: không có ô hoạt động.");
        var faces = new List<InteriorFace>();
        var boundaries = new List<BoundaryFace>();
        foreach (var cell in cells)
            foreach (var (dc, dr) in new (int, int)[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                int c = cell.Column + dc, r = cell.Row + dr, next = c < 0 || r < 0 || c >= nx || r >= ny ? -1 : map[r * nx + c];
                double area = (dc != 0 ? dy : dx) * thickness, distance = dc != 0 ? dx : dy;
                if (next >= 0)
                {
                    if (next > cell.Index)
                        faces.Add(new(cell.Index, next, area, distance));
                }
                else
                {
                    var p = new Point2(cell.Center.X + dc * dx / 2, cell.Center.Y + dr * dy / 2);
                    boundaries.Add(new(cell.Index, geometry.NearestSegment(p), area, distance / 2));
                }
            }
        var seen = new HashSet<int> { 0 };
        var queue = new Queue<int>();
        queue.Enqueue(0);
        var adjacency = Enumerable.Range(0, cells.Count).Select(_ => new List<int>()).ToArray();
        foreach (var f in faces)
        {
            adjacency[f.A].Add(f.B);
            adjacency[f.B].Add(f.A);
        }
        while (queue.TryDequeue(out int i))
            foreach (int j in adjacency[i])
                if (seen.Add(j))
                    queue.Enqueue(j);
        if (seen.Count != cells.Count)
            throw new ArgumentException("Lưới quá thô làm mất kết nối tấm; tăng độ mịn.");
        if (boundaries.Select(b => b.Segment).Distinct().Count() != geometry.Vertices.Count)
            throw new ArgumentException("Lưới quá thô làm mất đoạn biên gốc; tăng độ mịn.");
        return new(geometry, nx, ny, thickness, map, cells, faces, boundaries);
    }
}
