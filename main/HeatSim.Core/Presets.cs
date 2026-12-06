namespace HeatSim.Core;

public static class Presets
{
    public static IReadOnlyList<string> Names { get; } = Array.AsReadOnly(new[] { "Vùng nóng – mép 20 °C", "Cách nhiệt – bật rồi tắt nguồn", "Tấm chữ L – nguồn di động" });
    public static SimulationConfig Create(int index) => index switch
    {
        0 => new() { Name = Names[0], Boundaries = Enumerable.Range(0, 4).Select(_ => (IBoundaryCondition)new FixedTemperatureBoundary(20)).ToArray(), Initial = new(InitialKind.Circle, 20, 80, new(0.05, 0.05), 0.015) },
        1 => Insulated(),
        2 => LShape(),
        _ => throw new ArgumentException("Preset phải là 0, 1 hoặc 2.")
    };
    private static SimulationConfig Insulated()
    {
        var h = new Heater(new(0.05, 0.05), 0.012, 10, true);
        return new()
        {
            Name = Names[1],
            Heater = h,
            Commands = [new(2.35, h with { Enabled = false })]
        };
    }
    public static SimulationConfig LShape()
    {
        var h = new Heater(new(0.025, 0.025), 0.009, 8, true);
        return new()
        {
            Name = Names[2],
            Geometry = new([new(0, 0), new(0.1, 0), new(0.1, 0.04), new(0.04, 0.04), new(0.04, 0.1), new(0, 0.1)]),
            Boundaries = [new FixedTemperatureBoundary(20), new InsulatedBoundary(), new ConvectionBoundary(25, 20), new InsulatedBoundary(), new FixedTemperatureBoundary(20), new ConvectionBoundary(10, 20)],
            Heater = h,
            Commands = [new(2.15, h with { Center = new(0.075, 0.02) }), new(4.2, h with { Center = new(0.02, 0.075) }), new(7, h with { Enabled = false })],
            Probes = [new("Nhánh ngang", new(0.075, 0.02)), new("Nhánh đứng", new(0.02, 0.075))]
        };
    }
    public static SimulationConfig Sine(int n, double? dt = null) => new()
    {
        Name = $"Sin {n}×{n}",
        Nx = n,
        Ny = n,
        EndTime = 1,
        SnapshotInterval = 1,
        ManualDt = dt,
        Initial = new(InitialKind.Sine, 20, 50),
        Boundaries = Enumerable.Range(0, 4).Select(_ => (IBoundaryCondition)new FixedTemperatureBoundary(20)).ToArray(),
        Heater = new(new(0.05, 0.05), 0.02, 0, false)
    };
}
