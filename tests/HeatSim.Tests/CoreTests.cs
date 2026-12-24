using HeatSim.Core;
using HeatSim.Infrastructure;
using Xunit;

namespace HeatSim.Tests;

public sealed class CoreTests
{
    private static SimulationConfig Small() => new() { Nx = 12, Ny = 12, EndTime = 0.73, SnapshotInterval = 0.13, Heater = new(new(0.05, 0.05), 0.02, 12, false) };
    [Fact]
    public void UniformEquilibriumStaysExactlyConstant()
    {
        var c = Small() with
        {
            Boundaries = [new FixedTemperatureBoundary(20), new ConvectionBoundary(80, 20), new InsulatedBoundary(), new FixedTemperatureBoundary(20)]
        };
        var r = new SimulationRun(c);
        r.RunToEnd();
        Assert.All(r.Temperatures.ToArray(), t => Assert.Equal(20, t));
    }
    [Fact]
    public void InsulatedPlateConservesEnergy()
    {
        var r = new SimulationRun(Small() with
        {
            Initial = new(InitialKind.Circle, 20, 80, new(0.05, 0.05), 0.025)
        });
        r.RunToEnd();
        Assert.InRange(Math.Abs(r.Capture().Statistics.EnergyChange), 0, 1e-9);
    }
    [Fact]
    public void MovingSourceInjectsExactlyPowerTimesDuration()
    {
        var c = Small();
        var h = c.Heater with
        {
            Enabled = true
        };
        var r = new SimulationRun(c with
        {
            Heater = h,
            Commands = [new(0.173, h with { Center = new(0.03, 0.03) }), new(0.527, h with { Enabled = false })]
        });
        r.RunToEnd();
        Assert.InRange(Math.Abs(r.Capture().Statistics.EnergyChange - 12 * 0.527), 0, 1e-9);
        Assert.Equal(c.EndTime, r.Time);
        Assert.Contains(r.GetResult().Snapshots, s => s.Time == 0.13);
    }
    [Fact]
    public void FixedBoundaryCornersRestrictDt()
    {
        var a = new SimulationRun(Small());
        var b = new SimulationRun(Small() with
        {
            Boundaries = Enumerable.Repeat<IBoundaryCondition>(new FixedTemperatureBoundary(20), 4).ToArray()
        });
        Assert.True(b.Solver.StableDt < a.Solver.StableDt);
        Assert.Throws<ArgumentException>(() => new SimulationRun(b.Config with { ManualDt = a.Solver.StableDt }));
    }
    [Fact]
    public void ConvectionUsesSeriesResistance()
    {
        var b = new ConvectionBoundary(10, 20);
        Assert.Equal(2.0 / (0.5 / 5 + 1.0 / 10), b.Conductance(5, 2, 0.5), 12);
    }
    [Fact]
    public void ConcaveCircleCrossingNotchIsRejected()
    {
        var c = Presets.LShape();
        Assert.True(c.Geometry.Contains(new(0.035, 0.035)));
        Assert.False(c.Geometry.ContainsCircle(new(0.035, 0.035), 0.01));
        Assert.Throws<ArgumentException>(() => new SimulationRun(c with { Heater = new(new(0.035, 0.035), 0.01, 1, true) }));
        Assert.True(new SimulationRun(c).Domain.Cells.Count > 0);
    }
    [Fact]
    public void InvalidAndTooSmallGeometryAndHeatersFail()
    {
        Assert.Throws<ArgumentException>(() => new PlateGeometry([new(0, 0), new(1, 1), new(0, 1), new(1, 0)]));
        Assert.Throws<ArgumentException>(() => new PlateGeometry([new(0, 0), new(0, 0), new(1, 1)]));
        Assert.Throws<ArgumentException>(() => new PlateGeometry([new(0, 0), new(double.NaN, 0), new(1, 1)]));
        Assert.Throws<ArgumentException>(() => new SimulationRun(Small() with { Heater = new(new(0.05, 0.05), 1e-8, 1, true) }));
    }
    [Fact]
    public void EqualTimeCommandsHaveStableInsertionOrderAndReplay()
    {
        var c = Small();
        var h = c.Heater;
        var r = new SimulationRun(c with
        {
            Commands = [new(0, h with { Power = 3, Enabled = true }), new(0, h with { Power = 7, Enabled = true })]
        });
        r.Step();
        Assert.Equal(7, r.Heater.Power);
        r.MoveHeater(h with
        {
            Power = 9,
            Enabled = true
        });
        r.RunToEnd();
        var replay = SimulationRun.Replay(r.GetResult());
        replay.RunToEnd();
        Assert.Equal(r.Temperatures.ToArray(), replay.Temperatures.ToArray());
    }
    [Fact]
    public void SnapshotsConfigsAndRunsAreIndependent()
    {
        var boundaries = Enumerable.Repeat<IBoundaryCondition>(new InsulatedBoundary(), 4).ToArray();
        var c = Small() with
        {
            Boundaries = boundaries,
            Heater = Small().Heater with
            {
                Enabled = true
            }
        };
        var a = new SimulationRun(c);
        var b = new SimulationRun(c);
        var snapshot = a.Capture();
        var copy = snapshot.Temperatures.ToArray();
        copy[0] = 999;
        boundaries[0] = new FixedTemperatureBoundary(999);
        a.Step();
        Assert.Equal(20, snapshot.Temperatures[0]);
        Assert.Equal(20, b.Temperatures[0]);
        Assert.IsType<InsulatedBoundary>(a.Config.Boundaries[0]);
    }
    [Fact]
    public void FailedStepPublishesNeitherPartialGridNorTime()
    {
        var r = new SimulationRun(Small() with
        {
            Thickness = 1e-10,
            Heater = Small().Heater with
            {
                Power = double.MaxValue,
                Enabled = true
            }
        });
        var previous = r.Temperatures;
        Assert.Throws<ArithmeticException>(() => r.Step());
        Assert.Same(previous, r.Temperatures);
        Assert.Equal(0, r.Time);
        Assert.Equal(RunStatus.Faulted, r.Status);
    }
    [Fact]
    public void HistoryHasBoundedStorageAndKeepsEndpoints()
    {
        var r = new SimulationRun(Small() with
        {
            MaxSnapshots = 3
        });
        r.RunToEnd();
        var s = r.GetResult().Snapshots;
        Assert.Equal(3, s.Count);
        Assert.Equal(0, s[0].Time);
        Assert.Equal(r.Time, s[^1].Time);
    }
    [Fact]
    public void ComparisonInterpolatesAndRejectsIncompatibleDifference()
    {
        var r = new SimulationRun(Small());
        r.RunToEnd();
        var a = r.GetResult();
        Assert.All(RunComparison.At(a, 0.031).ToArray(), t => Assert.Equal(20, t));
        var b = new SimulationRun(Small() with
        {
            Nx = 14
        });
        b.RunToEnd();
        Assert.Null(RunComparison.Compare(a, b.GetResult(), 0.3).Difference);
        Assert.Throws<ArgumentException>(() => RunComparison.At(a, 2));
    }
    [Fact]
    public void JsonRoundtripAndCorruptFileValidation()
    {
        string dir = Path.Combine(Path.GetTempPath(), "heatsim-" + Guid.NewGuid());
        Directory.CreateDirectory(dir);
        try
        {
            string path = Path.Combine(dir, "data.json");
            var r = new SimulationRun(Small());
            r.RunToEnd();
            SimulationFiles.SaveResult(path, r.GetResult());
            var loaded = SimulationFiles.LoadResult(path);
            Assert.Equal(r.Temperatures.ToArray(), loaded.Snapshots[^1].Temperatures.ToArray());
            SimulationFiles.SaveConfig(path, Presets.LShape());
            Assert.Equal(6, SimulationFiles.LoadConfig(path).Boundaries.Count);
            File.WriteAllText(path, File.ReadAllText(path).Replace("\"schemaVersion\": 1", "\"schemaVersion\": 99"));
            Assert.Throws<InvalidDataException>(() => SimulationFiles.LoadConfig(path));
            File.WriteAllText(path, "{}");
            Assert.Throws<InvalidDataException>(() => SimulationFiles.LoadConfig(path));
        }
        finally { Directory.Delete(dir, true); }
    }
    [Fact]
    public void SineRefinementDecreasesError()
    {
        double Error(int n)
        {
            var r = new SimulationRun(Presets.Sine(n));
            r.RunToEnd();
            return Math.Sqrt(r.Domain.Cells.Average(c => Math.Pow(r.Temperatures[c.Index] - Exact(r, c.Center), 2)));
        }
        double a = Error(10), b = Error(20), c = Error(40);
        Assert.True(b < a / 3 && c < b / 3, $"{a}, {b}, {c}");
    }
    private static double Exact(SimulationRun r, Point2 p) => 20 + 50 * Math.Sin(Math.PI * p.X / 0.1) * Math.Sin(Math.PI * p.Y / 0.1) * Math.Exp(-r.Config.Material.Alpha * Math.PI * Math.PI * 200 * r.Time);

    [Fact]
    public void CoarseGridThatLosesBoundaryOrConnectivityIsRejected()
    {
        var clipped = new PlateGeometry([new(0, 0), new(0.99, 0), new(1, 0.01), new(1, 1), new(0, 1)]);
        Assert.Throws<ArgumentException>(() => GridBuilder.Build(clipped, 4, 4, 0.01));
        var narrowNeck = new PlateGeometry([new(0, 0), new(0.4, 0), new(0.4, 0.48), new(0.6, 0.48), new(0.6, 0), new(1, 0), new(1, 1), new(0.6, 1), new(0.6, 0.52), new(0.4, 0.52), new(0.4, 1), new(0, 1)]);
        var error = Assert.Throws<ArgumentException>(() => GridBuilder.Build(narrowNeck, 10, 10, 0.01));
        Assert.Contains("kết nối", error.Message);
    }
    [Fact]
    public void StopAtCommandSnapshotAndFinalTimeIsExact()
    {
        var c = Small();
        var r = new SimulationRun(c with
        {
            Commands = [new(0.017, c.Heater with { Enabled = true })]
        });
        r.Step();
        Assert.Equal(0.017, r.Time);
        Assert.True(r.Heater.Enabled);
        r.AdvanceTo(0.021);
        Assert.Equal(0.021, r.Time);
        r.RunToEnd();
        Assert.Equal(0.73, r.Time);
        Assert.Contains(r.GetResult().Snapshots, s => s.Time == 0.13);
    }
    [Fact]
    public void RunningRunRejectsSourceEditsAndCancelledLoopPauses()
    {
        var r = new SimulationRun(Small());
        r.Start();
        Assert.Throws<InvalidOperationException>(() => r.MoveHeater(r.Heater));
        r.Pause();
        using var token = new CancellationTokenSource();
        token.Cancel();
        r.RunToEnd(token.Token);
        Assert.Equal(RunStatus.Paused, r.Status);
        Assert.Equal(0, r.Time);
    }
    [Fact]
    public void ResourceLimitsFailWithActionableErrors()
    {
        Assert.Throws<ArgumentException>(() => new SimulationRun(Small() with { MaxHistoryBytes = 1024 }));
        var r = new SimulationRun(Small() with
        {
            MaxSteps = 1
        });
        r.Step();
        double time = r.Time;
        Assert.Throws<InvalidOperationException>(() => r.Step());
        Assert.Equal(time, r.Time);
    }
    [Fact]
    public void MalformedResultTemperaturesAndStatisticsAreRejected()
    {
        string path = Path.Combine(Path.GetTempPath(), "heatsim-" + Guid.NewGuid() + ".json");
        try
        {
            var r = new SimulationRun(Small());
            r.RunToEnd();
            SimulationFiles.SaveResult(path, r.GetResult());
            var node = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(path))!;
            node["snapshots"]![0]!["temperatures"]![0] = 21;
            File.WriteAllText(path, node.ToJsonString());
            Assert.Throws<InvalidDataException>(() => SimulationFiles.LoadResult(path));
            File.WriteAllText(path, "{ broken }");
            Assert.Throws<InvalidDataException>(() => SimulationFiles.LoadResult(path));
        }
        finally { File.Delete(path); }
    }
}
