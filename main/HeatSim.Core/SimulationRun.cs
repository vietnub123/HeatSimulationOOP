namespace HeatSim.Core;

public enum RunStatus
{
    Ready, Running, Paused, Completed, Faulted
}
public sealed record RunStatistics(double Minimum, double Maximum, double Average, double EnergyChange);
public sealed class RunSnapshot
{
    public double Time
    {
        get;
    }
    public TemperatureGrid Temperatures
    {
        get;
    }
    public Heater Heater
    {
        get;
    }
    public RunStatistics Statistics
    {
        get;
    }
    public IReadOnlyList<double> ProbeTemperatures
    {
        get;
    }
    public RunSnapshot(double time, TemperatureGrid temperatures, Heater heater, RunStatistics statistics, IEnumerable<double> probes)
    {
        Time = time;
        Temperatures = new(temperatures.ToArray());
        Heater = heater;
        Statistics = statistics;
        ProbeTemperatures = Array.AsReadOnly(probes.ToArray());
    }
}
public sealed class RunResult
{
    public SimulationConfig Config
    {
        get;
    }
    public IReadOnlyList<HeaterCommand> Commands
    {
        get;
    }
    public IReadOnlyList<RunSnapshot> Snapshots
    {
        get;
    }
    public RunStatus Status
    {
        get;
    }
    public long Steps
    {
        get;
    }
    public string? Error
    {
        get;
    }
    public RunResult(SimulationConfig config, IEnumerable<HeaterCommand> commands, IEnumerable<RunSnapshot> snapshots, RunStatus status, long steps, string? error = null)
    {
        Config = config.Freeze();
        Commands = Array.AsReadOnly(commands.ToArray());
        Snapshots = Array.AsReadOnly(snapshots.ToArray());
        Status = status;
        Steps = steps;
        Error = error;
    }
}

/// <summary>Single writer: the owner must stop and await its worker before accessing or changing this run.</summary>
public sealed class SimulationRun
{
    public SimulationConfig Config
    {
        get;
    }
    public GridDomain Domain
    {
        get;
    }
    public HeatSolver Solver
    {
        get;
    }
    public TemperatureGrid Temperatures
    {
        get; private set;
    }
    public Heater Heater
    {
        get; private set;
    }
    public double Time
    {
        get; private set;
    }
    public long Steps
    {
        get; private set;
    }
    public double Dt
    {
        get;
    }
    public double LastDt
    {
        get; private set;
    }
    public RunStatus Status { get; private set; } = RunStatus.Ready;
    public string? Error
    {
        get; private set;
    }
    private readonly List<HeaterCommand> commands;
    private readonly List<RunSnapshot> snapshots = [];
    private readonly TemperatureGrid initial;
    private readonly int historyLimit;
    private int commandIndex;
    private long nextSnapshot = 1;

    public SimulationRun(SimulationConfig config)
    {
        Config = config.Freeze();
        Domain = Config.ValidateAndBuild();
        Solver = new(Domain, Config.Material, Config.Boundaries);
        Dt = Config.ManualDt ?? Config.SafetyFactor * Solver.StableDt;
        Guard.Positive(Dt, "dt");
        if (Dt > Solver.StableDt)
            throw new ArgumentException($"dt nhập tay vượt giới hạn {Solver.StableDt:G8} s.");
        Temperatures = new(Domain.Cells.Select(c => Config.Initial.At(c.Center, Config.Geometry)));
        initial = Temperatures;
        Heater = Config.Heater;
        commands = Config.Commands.OrderBy(c => c.Time).ToList();
        historyLimit = (int)Math.Min(Config.MaxSnapshots, Config.MaxHistoryBytes / (Domain.Cells.Count * 8L + Config.Probes.Count * 8L + 256));
        if (historyLimit < 2)
            throw new ArgumentException("Bộ nhớ lịch sử không đủ cho hai snapshot; tăng MaxHistoryBytes.");
        snapshots.Add(Capture());
    }
    public void Start()
    {
        if (Status is not (RunStatus.Ready or RunStatus.Paused))
            throw new InvalidOperationException("Chỉ bắt đầu/tiếp tục khi sẵn sàng hoặc đã tạm dừng.");
        Status = RunStatus.Running;
    }
    public void Pause()
    {
        if (Status == RunStatus.Running)
            Status = RunStatus.Paused;
    }
    public void MoveHeater(Heater heater)
    {
        if (Status is not (RunStatus.Paused or RunStatus.Ready))
            throw new InvalidOperationException("Phải xác nhận tạm dừng trước khi sửa nguồn.");
        if (commands.Count >= 100000)
            throw new InvalidOperationException("Đã đạt giới hạn 100000 lệnh nguồn.");
        heater.SelectCells(Domain);
        // Same timestamp: existing scheduled commands first, user commands last, in insertion order.
        commands.Add(new(Time, heater));
        var ordered = commands.OrderBy(c => c.Time).ToArray();
        commands.Clear();
        commands.AddRange(ordered);
    }
    public bool Step() => StepUntil(Config.EndTime);
    public bool AdvanceTo(double target)
    {
        if (!double.IsFinite(target) || target <= Time || target > Config.EndTime)
            throw new ArgumentException("Mốc tiến phải lớn hơn thời gian hiện tại và không vượt kết thúc.");
        return StepUntil(target);
    }
    private bool StepUntil(double stopAt)
    {
        if (Status == RunStatus.Completed)
            return false;
        if (Status == RunStatus.Faulted)
            throw new InvalidOperationException("Lần chạy đã lỗi; hãy reset.");
        try
        {
            if (Steps >= Config.MaxSteps)
                throw new InvalidOperationException("Đã đạt giới hạn số bước; tăng MaxSteps hoặc giảm thời gian kết thúc.");
            int index = commandIndex;
            var heater = Heater;
            while (index < commands.Count && commands[index].Time <= Time)
                heater = commands[index++].Heater;
            double target = Math.Min(stopAt, Math.Min(Config.EndTime, Time + Dt));
            if (index < commands.Count)
                target = Math.Min(target, commands[index].Time);
            double sampleTime = nextSnapshot * Config.SnapshotInterval;
            target = Math.Min(target, sampleTime);
            double dt = target - Time;
            if (dt <= 0 || !double.IsFinite(dt))
                throw new ArithmeticException("Bước thời gian không tiến được; kiểm tra các mốc thời gian.");
            var next = Solver.Step(Temperatures, heater, dt);
            // Apply commands at the reached boundary; their thermal effect starts next step.
            while (index < commands.Count && commands[index].Time <= target)
                heater = commands[index++].Heater;
            Temperatures = next;
            Time = target;
            LastDt = dt;
            Steps++;
            Heater = heater;
            commandIndex = index;
            bool sample = Time >= sampleTime;
            if (sample)
                nextSnapshot++;
            if (Time >= Config.EndTime)
                Status = RunStatus.Completed;
            else if (Status == RunStatus.Ready)
                Status = RunStatus.Paused;
            if (sample || Status == RunStatus.Completed)
                Store(Capture());
            return true;
        }
        catch (Exception ex) { Error = ex.Message; Status = RunStatus.Faulted; throw; }
    }
    public void RunToEnd(CancellationToken cancellationToken = default)
    {
        Start();
        while (Status == RunStatus.Running)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                Pause();
                return;
            }
            Step();
        }
    }
    public RunSnapshot Capture()
    {
        var values = Temperatures.ToArray();
        double delta = 0;
        for (int i = 0; i < values.Length; i++)
            delta += (values[i] - initial[i]) * Solver.Capacity;
        var stats = new RunStatistics(values.Min(), values.Max(), values.Average(), delta);
        return new(Time, Temperatures, Heater, stats, Config.Probes.Select(p => Temperatures[Domain.CellAt(p.Position)]));
    }
    private void Store(RunSnapshot snapshot)
    {
        if (snapshots.Count == historyLimit)
            snapshots.RemoveAt(1); // retain t=0 and newest samples
        snapshots.Add(snapshot);
    }
    public RunResult GetResult()
    {
        var copy = snapshots.ToList();
        if (copy[^1].Time != Time)
        {
            if (copy.Count == historyLimit)
                copy.RemoveAt(1);
            copy.Add(Capture());
        }
        return new(Config, commands, copy, Status, Steps, Error);
    }
    public static SimulationRun Replay(RunResult result) => new(result.Config with { Commands = result.Commands });
}

public sealed record ComparisonFrame(double Time, TemperatureGrid Left, TemperatureGrid Right, TemperatureGrid? Difference, double Minimum, double Maximum);
public static class RunComparison
{
    public static bool Compatible(SimulationConfig a, SimulationConfig b) => a.Nx == b.Nx && a.Ny == b.Ny && a.Thickness == b.Thickness && a.Geometry.Vertices.SequenceEqual(b.Geometry.Vertices);
    public static TemperatureGrid At(RunResult result, double time)
    {
        if (!double.IsFinite(time) || result.Snapshots.Count == 0 || time < result.Snapshots[0].Time || time > result.Snapshots[^1].Time)
            throw new ArgumentException("Thời điểm so sánh nằm ngoài khoảng snapshot đã lưu.");
        var before = result.Snapshots.Last(s => s.Time <= time);
        if (before.Time == time)
            return new(before.Temperatures.ToArray());
        var after = result.Snapshots.First(s => s.Time > time);
        double w = (time - before.Time) / (after.Time - before.Time);
        return new(Enumerable.Range(0, before.Temperatures.Count).Select(i => (1 - w) * before.Temperatures[i] + w * after.Temperatures[i]));
    }
    public static ComparisonFrame Compare(RunResult left, RunResult right, double time)
    {
        var a = At(left, time);
        var b = At(right, time);
        TemperatureGrid? difference = Compatible(left.Config, right.Config) ? new(Enumerable.Range(0, a.Count).Select(i => a[i] - b[i])) : null;
        return new(time, a, b, difference, Math.Min(a.ToArray().Min(), b.ToArray().Min()), Math.Max(a.ToArray().Max(), b.ToArray().Max()));
    }
}
