namespace HeatSim.Core;

public static class Guard
{
    public static void Finite(double v, string name)
    {
        if (!double.IsFinite(v))
            throw new ArgumentException($"{name} phải hữu hạn.");
    }
    public static void Positive(double v, string name)
    {
        if (!double.IsFinite(v) || v <= 0)
            throw new ArgumentException($"{name} phải dương, hữu hạn.");
    }
}
public sealed record Material(string Name, double K, double Rho, double Cp)
{
    public double Alpha => K / (Rho * Cp);
    public void Validate()
    {
        Guard.Positive(K, "k (W/m/K)");
        Guard.Positive(Rho, "rho (kg/m³)");
        Guard.Positive(Cp, "cp (J/kg/K)");
    }
    public static Material DemoAluminum => new("Nhôm minh họa (không dùng thiết kế kỹ thuật)", 205, 2700, 900);
}
public interface IBoundaryCondition
{
    double TargetTemperature
    {
        get;
    }
    double Conductance(double k, double area, double halfDistance);
    void Validate();
}
public sealed record InsulatedBoundary : IBoundaryCondition
{
    public double TargetTemperature => 0;
    public double Conductance(double k, double area, double halfDistance) => 0;
    public void Validate()
    {
    }
}
public sealed record FixedTemperatureBoundary(double Temperature) : IBoundaryCondition
{
    public double TargetTemperature => Temperature;
    public double Conductance(double k, double area, double halfDistance) => k * area / halfDistance;
    public void Validate() => Guard.Finite(Temperature, "Nhiệt độ biên (°C)");
}
public sealed record ConvectionBoundary(double H, double AmbientTemperature) : IBoundaryCondition
{
    public double TargetTemperature => AmbientTemperature;
    // Điện trở dẫn từ tâm ra mặt và đối lưu từ mặt ra môi trường mắc nối tiếp.
    public double Conductance(double k, double area, double halfDistance) => H == 0 ? 0 : area / (halfDistance / k + 1 / H);
    public void Validate()
    {
        Guard.Finite(H, "h");
        if (H < 0)
            throw new ArgumentException("h phải ≥ 0 W/m²/K.");
        Guard.Finite(AmbientTemperature, "Nhiệt độ môi trường");
    }
}
public sealed record Heater(Point2 Center, double Radius, double Power, bool Enabled)
{
    public int[] SelectCells(GridDomain d)
    {
        if (!d.Geometry.ContainsCircle(Center, Radius))
            throw new ArgumentException("Toàn bộ hình tròn nguồn phải nằm trong tấm (kiểm tra cả góc lõm).");
        Guard.Finite(Power, "Công suất (W)");
        if (Power < 0)
            throw new ArgumentException("Công suất phải ≥ 0 W.");
        var cells = d.Cells.Where(c => c.Center.Distance(Center) <= Radius).Select(c => c.Index).ToArray();
        if (cells.Length == 0)
            throw new ArgumentException("Nguồn quá nhỏ: không chứa tâm ô nào. Tăng bán kính hoặc độ mịn.");
        return cells;
    }
}
public enum InitialKind
{
    Uniform, Circle, Sine
}
public sealed record InitialCondition(InitialKind Kind, double Background = 20, double Amplitude = 80, Point2 Center = default, double Radius = 0.015)
{
    public double At(Point2 p, PlateGeometry g) => Kind switch
    {
        InitialKind.Uniform => Background,
        InitialKind.Circle => Background + (p.Distance(Center) <= Radius ? Amplitude : 0),
        InitialKind.Sine => Background + Amplitude * Math.Sin(Math.PI * (p.X - g.MinX) / g.Width) * Math.Sin(Math.PI * (p.Y - g.MinY) / g.Height),
        _ => throw new ArgumentException("Loại điều kiện đầu không hợp lệ.")
    };
}
public sealed record HeaterCommand(double Time, Heater Heater);
public sealed record Probe(string Name, Point2 Position);
public sealed record SimulationConfig
{
    public string Name { get; init; } = "Thí nghiệm";
    public PlateGeometry Geometry { get; init; } = PlateGeometry.Rectangle(0.1, 0.1);
    public int Nx { get; init; } = 40;
    public int Ny { get; init; } = 40;
    public double Thickness { get; init; } = 0.002;
    public Material Material { get; init; } = Material.DemoAluminum;
    public IReadOnlyList<IBoundaryCondition> Boundaries { get; init; } = Array.AsReadOnly<IBoundaryCondition>([new InsulatedBoundary(), new InsulatedBoundary(), new InsulatedBoundary(), new InsulatedBoundary()]);
    public InitialCondition Initial { get; init; } = new(InitialKind.Uniform);
    public Heater Heater { get; init; } = new(new(0.05, 0.05), 0.012, 10, false);
    public IReadOnlyList<HeaterCommand> Commands { get; init; } = Array.Empty<HeaterCommand>();
    public IReadOnlyList<Probe> Probes { get; init; } = Array.AsReadOnly<Probe>([new("Tâm", new(0.05, 0.05))]);
    public double EndTime { get; init; } = 10;
    public double SnapshotInterval { get; init; } = 0.1;
    public double SafetyFactor { get; init; } = 0.8;
    public double? ManualDt
    {
        get; init;
    }
    public int MaxCells { get; init; } = 200000;
    public int MaxSnapshots { get; init; } = 2000;
    public long MaxHistoryBytes { get; init; } = 128 * 1024 * 1024;
    public long MaxSteps { get; init; } = 2000000;
    public SimulationConfig Freeze()
    {
        IBoundaryCondition Copy(IBoundaryCondition b) => b switch
        {
            InsulatedBoundary => new InsulatedBoundary(),
            FixedTemperatureBoundary f => f with { },
            ConvectionBoundary c => c with { },
            _ => throw new ArgumentException("Loại biên không hỗ trợ.")
        };
        return this with
        {
            Geometry = new(Geometry.Vertices),
            Boundaries = Array.AsReadOnly(Boundaries.Select(Copy).ToArray()),
            Commands = Array.AsReadOnly(Commands.ToArray()),
            Probes = Array.AsReadOnly(Probes.ToArray())
        };
    }
    public GridDomain ValidateAndBuild()
    {
        Material.Validate();
        Guard.Positive(EndTime, "Thời gian kết thúc");
        Guard.Positive(SnapshotInterval, "Khoảng snapshot");
        if (SafetyFactor <= 0 || SafetyFactor > 1 || !double.IsFinite(SafetyFactor))
            throw new ArgumentException("Hệ số an toàn phải thuộc (0, 1].");
        if (MaxCells < 4 || MaxCells > 1000000 || MaxSnapshots < 2 || MaxSnapshots > 100000 || MaxHistoryBytes < 1024 || MaxHistoryBytes > 2L * 1024 * 1024 * 1024 || MaxSteps < 1)
            throw new ArgumentException("Giới hạn tài nguyên không hợp lệ (lịch sử tối đa 2 GiB).");
        if (Boundaries.Count != Geometry.Vertices.Count)
            throw new ArgumentException("Cần đúng một điều kiện biên cho mỗi cạnh.");
        foreach (var b in Boundaries)
            b.Validate();
        Guard.Finite(Initial.Background, "Nhiệt độ đầu");
        Guard.Finite(Initial.Amplitude, "Biên độ nhiệt");
        if (!Enum.IsDefined(Initial.Kind) || !Initial.Center.IsFinite)
            throw new ArgumentException("Điều kiện đầu không hợp lệ.");
        if (Initial.Kind == InitialKind.Circle)
            Guard.Positive(Initial.Radius, "Bán kính vùng nhiệt đầu");
        var d = GridBuilder.Build(Geometry, Nx, Ny, Thickness, MaxCells);
        Heater.SelectCells(d);
        if (Commands.Count > 100000)
            throw new ArgumentException("Tối đa 100000 lệnh nguồn trong một cấu hình.");
        foreach (var cmd in Commands)
        {
            if (!double.IsFinite(cmd.Time) || cmd.Time < 0 || cmd.Time > EndTime)
                throw new ArgumentException("Thời điểm lệnh phải nằm trong [0, kết thúc].");
            cmd.Heater.SelectCells(d);
        }
        if (Probes.Count > 100 || Probes.Any(p => string.IsNullOrWhiteSpace(p.Name) || !p.Position.IsFinite || !Geometry.Contains(p.Position) || d.CellAt(p.Position) < 0))
            throw new ArgumentException("Điểm đo phải có tên và nằm trong ô hoạt động (tối đa 100).");
        return d;
    }
}
public sealed class TemperatureGrid
{
    private readonly double[] values;
    public int Count => values.Length;
    public double this[int i] => values[i];
    public TemperatureGrid(IEnumerable<double> temperatures)
    {
        values = temperatures.ToArray();
        if (values.Length == 0 || values.Any(t => !double.IsFinite(t)))
            throw new ArgumentException("Lưới nhiệt cần giá trị hữu hạn.");
    }
    public double[] ToArray() => (double[])values.Clone();
}
public sealed class HeatSolver
{
    private readonly GridDomain domain;
    private readonly Material material;
    private readonly IReadOnlyList<IBoundaryCondition> boundaries;
    public double Capacity
    {
        get;
    }
    public double StableDt
    {
        get;
    }
    public HeatSolver(GridDomain domain, Material material, IReadOnlyList<IBoundaryCondition> boundaries)
    {
        this.domain = domain;
        this.material = material;
        this.boundaries = boundaries;
        Capacity = material.Rho * material.Cp * domain.CellVolume;
        Guard.Positive(Capacity, "Nhiệt dung ô");
        var sums = new double[domain.Cells.Count];
        foreach (var f in domain.InteriorFaces)
        {
            double g = material.K * f.Area / f.Distance;
            sums[f.A] += g;
            sums[f.B] += g;
        }
        foreach (var f in domain.BoundaryFaces)
            sums[f.Cell] += boundaries[f.Segment].Conductance(material.K, f.Area, f.HalfDistance);
        StableDt = sums.Where(s => s > 0).Select(s => Capacity / s).DefaultIfEmpty(double.MaxValue).Min();
        Guard.Positive(StableDt, "Giới hạn dt");
    }
    public TemperatureGrid Step(TemperatureGrid old, Heater heater, double dt)
    {
        Guard.Positive(dt, "dt");
        if (dt > StableDt * (1 + 1e-12))
            throw new ArgumentException($"dt={dt:G6} s vượt giới hạn {StableDt:G6} s (đã tính cả biên).");
        if (old.Count != domain.Cells.Count)
            throw new ArgumentException("Lưới nhiệt không khớp miền.");
        var power = new double[old.Count];
        foreach (var f in domain.InteriorFaces)
        {
            double q = material.K * f.Area / f.Distance * (old[f.B] - old[f.A]);
            power[f.A] += q;
            power[f.B] -= q;
        }
        foreach (var f in domain.BoundaryFaces)
        {
            var b = boundaries[f.Segment];
            power[f.Cell] += b.Conductance(material.K, f.Area, f.HalfDistance) * (b.TargetTemperature - old[f.Cell]);
        }
        var selected = heater.SelectCells(domain);
        if (heater.Enabled)
        {
            double share = heater.Power / selected.Length;
            for (int n = 0; n < selected.Length; n++)
            {
                // Last cell receives the rounding remainder to preserve the prescribed total power.
                power[selected[n]] += n == selected.Length - 1
                    ? heater.Power - (selected.Length - 1) * share
                    : share;
            }
        }
        var next = new double[old.Count];
        for (int i = 0; i < next.Length; i++)
        {
            next[i] = old[i] + dt / Capacity * power[i];
            if (!double.IsFinite(next[i]))
                throw new ArithmeticException("Bước tính không hữu hạn; giữ nguyên trạng thái cũ.");
        }
        return new(next);
    }
}
