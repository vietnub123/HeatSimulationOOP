using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows.Threading;
using HeatSim.Core;

namespace HeatSim.App;

public sealed class BoundaryEditor
{
    public int Segment
    {
        get; set;
    }
    public int Kind
    {
        get; set;
    }
    public string Temperature { get; set; } = "20";
    public string H { get; set; } = "15";
    public IBoundaryCondition Build() => Kind switch { 0 => new InsulatedBoundary(), 1 => new FixedTemperatureBoundary(SimulationViewModel.Number(Temperature, "Nhiệt độ biên")), 2 => new ConvectionBoundary(SimulationViewModel.Number(H, "h"), SimulationViewModel.Number(Temperature, "Nhiệt độ môi trường")), _ => throw new ArgumentException("Chọn loại biên.") };
}

public sealed class SimulationViewModel : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    public event Action? FrameChanged;
    private void Notify([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new(name));
    public IReadOnlyList<string> PresetNames => Presets.Names;
    public int PresetIndex
    {
        get; set;
    }
    public ObservableCollection<BoundaryEditor> Boundaries { get; } = [];
    public string Name { get; set; } = "";
    public string Vertices { get; set; } = "";
    public string Nx { get; set; } = "40";
    public string Ny { get; set; } = "40";
    public string K { get; set; } = "205";
    public string Rho { get; set; } = "2700";
    public string Cp { get; set; } = "900";
    public string Thickness { get; set; } = "0.002";
    public int InitialKindIndex
    {
        get; set;
    }
    public string Background { get; set; } = "20";
    public string Amplitude { get; set; } = "80";
    public string InitialX { get; set; } = "0.05";
    public string InitialY { get; set; } = "0.05";
    public string InitialRadius { get; set; } = "0.015";
    public string HeaterX { get; set; } = "0.05";
    public string HeaterY { get; set; } = "0.05";
    public string HeaterRadius { get; set; } = "0.012";
    public string HeaterPower { get; set; } = "10";
    public bool HeaterEnabled
    {
        get; set;
    }
    public string EndTime { get; set; } = "10";
    public string SnapshotInterval { get; set; } = "0.1";
    public string Safety { get; set; } = "0.8";
    public string ManualDt { get; set; } = "";
    public string Probes { get; set; } = "Tâm;0.05;0.05";
    public string MaxCells { get; set; } = "200000";
    public string MaxSnapshots { get; set; } = "2000";
    public string HistoryMiB { get; set; } = "128";
    public string MaxSteps { get; set; } = "2000000";
    public string DisplayMilliseconds { get; set; } = "40";
    public string StepsPerFrame { get; set; } = "20";
    public int CanvasMode
    {
        get; set;
    }
    public bool ShowGrid { get; set; } = true;
    public string Message { get; private set; } = "Chọn preset hoặc chỉnh cấu hình rồi tạo lần chạy.";
    public bool IsRunning
    {
        get; private set;
    }
    public bool CanEdit => !IsRunning;
    public string StatusText { get; private set; } = "";
    public string StatisticsText { get; private set; } = "";
    public SimulationRun Run
    {
        get; private set;
    }
    public RunResult Result
    {
        get; private set;
    }
    public RunSnapshot Frame
    {
        get; private set;
    }
    private SimulationConfig template;
    private readonly Dispatcher dispatcher;
    private CancellationTokenSource? cancellation;
    private Task? worker;
    public SimulationViewModel(Dispatcher dispatcher)
    {
        this.dispatcher = dispatcher;
        template = Presets.Create(0);
        Run = new(template);
        Result = Run.GetResult();
        Frame = Run.Capture();
        LoadEditor(template);
        Publish();
    }
    public static double Number(string text, string name)
    {
        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) || !double.IsFinite(v))
            throw new ArgumentException($"{name}: nhập số hữu hạn, dùng dấu chấm thập phân.");
        return v;
    }
    private static int Integer(string text, string name)
    {
        if (!int.TryParse(text, out int v))
            throw new ArgumentException($"{name}: cần số nguyên.");
        return v;
    }
    public static string Format(double value) => value.ToString("G12", CultureInfo.InvariantCulture);
    public static Point2[] ParseVertices(string text) => text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).Select(line =>
    {
        var p = line.Split([';', ',', ' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
        if (p.Length != 2)
            throw new ArgumentException("Mỗi dòng đỉnh cần x;y (m).");
        return new Point2(Number(p[0], "x"), Number(p[1], "y"));
    }).ToArray();
    public void LoadEditor(SimulationConfig c)
    {
        template = c;
        Name = c.Name;
        int preset = Presets.Names.ToList().IndexOf(c.Name);
        if (preset >= 0)
            PresetIndex = preset;
        Vertices = string.Join(Environment.NewLine, c.Geometry.Vertices.Select(p => $"{Format(p.X)};{Format(p.Y)}"));
        Nx = c.Nx.ToString();
        Ny = c.Ny.ToString();
        K = Format(c.Material.K);
        Rho = Format(c.Material.Rho);
        Cp = Format(c.Material.Cp);
        Thickness = Format(c.Thickness);
        InitialKindIndex = (int)c.Initial.Kind;
        Background = Format(c.Initial.Background);
        Amplitude = Format(c.Initial.Amplitude);
        InitialX = Format(c.Initial.Center.X);
        InitialY = Format(c.Initial.Center.Y);
        InitialRadius = Format(c.Initial.Radius);
        SetHeaterFields(c.Heater);
        EndTime = Format(c.EndTime);
        SnapshotInterval = Format(c.SnapshotInterval);
        Safety = Format(c.SafetyFactor);
        ManualDt = c.ManualDt.HasValue ? Format(c.ManualDt.Value) : "";
        Probes = string.Join(Environment.NewLine, c.Probes.Select(p => $"{p.Name};{Format(p.Position.X)};{Format(p.Position.Y)}"));
        MaxCells = c.MaxCells.ToString();
        MaxSnapshots = c.MaxSnapshots.ToString();
        HistoryMiB = Format(c.MaxHistoryBytes / 1048576.0);
        MaxSteps = c.MaxSteps.ToString();
        Boundaries.Clear();
        for (int i = 0; i < c.Boundaries.Count; i++)
        {
            var b = c.Boundaries[i];
            Boundaries.Add(new()
            {
                Segment = i,
                Kind = b is InsulatedBoundary ? 0 : b is FixedTemperatureBoundary ? 1 : 2,
                Temperature = Format(b.TargetTemperature),
                H = b is ConvectionBoundary cv ? Format(cv.H) : "15"
            });
        }
        Notify("");
    }
    public void SyncBoundaryRows()
    {
        int count = ParseVertices(Vertices).Length;
        while (Boundaries.Count > count)
            Boundaries.RemoveAt(Boundaries.Count - 1);
        while (Boundaries.Count < count)
            Boundaries.Add(new()
            {
                Segment = Boundaries.Count
            });
    }
    public Heater ReadHeater() => new(new(Number(HeaterX, "x nguồn"), Number(HeaterY, "y nguồn")), Number(HeaterRadius, "Bán kính nguồn"), Number(HeaterPower, "Công suất nguồn"), HeaterEnabled);
    public SimulationConfig ReadConfig()
    {
        SyncBoundaryRows();
        var probes = Probes.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).Select(line => { var p = line.Split(';'); if (p.Length != 3) throw new ArgumentException("Điểm đo: tên;x;y mỗi dòng."); return new Probe(p[0], new(Number(p[1], "x điểm đo"), Number(p[2], "y điểm đo"))); }).ToArray();
        return template with
        {
            Name = Name,
            Geometry = new(ParseVertices(Vertices)),
            Nx = Integer(Nx, "Nx"),
            Ny = Integer(Ny, "Ny"),
            Material = new("Vật liệu nhập / minh họa", Number(K, "k"), Number(Rho, "rho"), Number(Cp, "cp")),
            Thickness = Number(Thickness, "Bề dày"),
            Boundaries = Boundaries.Select(b => b.Build()).ToArray(),
            Initial = new((InitialKind)InitialKindIndex, Number(Background, "T nền"), Number(Amplitude, "Biên độ"), new(Number(InitialX, "x ban đầu"), Number(InitialY, "y ban đầu")), Number(InitialRadius, "R ban đầu")),
            Heater = ReadHeater(),
            Probes = probes,
            EndTime = Number(EndTime, "Thời gian kết thúc"),
            SnapshotInterval = Number(SnapshotInterval, "Khoảng snapshot"),
            SafetyFactor = Number(Safety, "Hệ số an toàn"),
            ManualDt = string.IsNullOrWhiteSpace(ManualDt) ? null : Number(ManualDt, "dt"),
            MaxCells = Integer(MaxCells, "Giới hạn ô"),
            MaxSnapshots = Integer(MaxSnapshots, "Giới hạn snapshot"),
            MaxHistoryBytes = checked((long)(Number(HistoryMiB, "Bộ nhớ") * 1048576)),
            MaxSteps = long.Parse(MaxSteps, CultureInfo.InvariantCulture)
        };
    }
    public async Task NewAsync(SimulationConfig? config = null)
    {
        await StopAsync();
        var c = config ?? ReadConfig();
        var next = new SimulationRun(c);
        Run = next;
        if (config is not null)
            LoadEditor(c);
        Publish();
        Say("Đã tạo lần chạy. Thay đổi cấu hình cần bấm Tạo / áp dụng lại.");
    }
    public async Task ResetAsync()
    {
        await StopAsync();
        Run = new(Run.Config);
        Publish();
        Say("Đã reset về cấu hình và lịch lệnh khởi tạo.");
    }
    public async Task StartAsync()
    {
        if (IsRunning)
            return;
        int delay = Integer(DisplayMilliseconds, "Chu kỳ hiển thị"), batch = Integer(StepsPerFrame, "Số bước/khung");
        if (delay < 10 || delay > 2000 || batch < 1 || batch > 10000)
            throw new ArgumentException("Hiển thị 10–2000 ms; 1–10000 bước/khung.");
        var r = Run;
        r.Start();
        cancellation?.Dispose();
        cancellation = new();
        var token = cancellation.Token;
        IsRunning = true;
        Notify("");
        Say("Đang chạy nền. Bấm Tạm dừng trước khi sửa nguồn.");
        worker = Task.Run(async () =>
        {
            try
            {
                while (r.Status == RunStatus.Running && !token.IsCancellationRequested)
                {
                    var watch = Stopwatch.StartNew();
                    for (int i = 0; i < batch && r.Status == RunStatus.Running && !token.IsCancellationRequested; i++)
                    {
                        r.Step();
                        if (watch.ElapsedMilliseconds > 35)
                            break;
                    }
                    var frame = r.Capture();
                    var result = r.GetResult();
                    await dispatcher.InvokeAsync(() => { Frame = frame; Result = result; UpdateLabels(); FrameChanged?.Invoke(); });
                    await Task.Delay(delay, token);
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            finally { r.Pause(); }
        });
        try
        {
            await worker;
        }
        finally { IsRunning = false; Publish(); Notify(""); Say(Run.Status == RunStatus.Completed ? "Đã hoàn thành thí nghiệm. Có thể lưu hoặc so sánh kết quả." : Run.Status == RunStatus.Faulted ? "Lỗi: " + Run.Error : "Đã tạm dừng tại ranh giới bước tính; có thể sửa nguồn."); }
    }
    public async Task StopAsync()
    {
        cancellation?.Cancel();
        if (worker is not null)
        {
            try
            {
                await worker;
            }
            finally { worker = null; cancellation?.Dispose(); cancellation = null; IsRunning = false; Publish(); Notify(""); }
        }
    }
    public void RequestPause() => cancellation?.Cancel();
    public void Step()
    {
        if (IsRunning)
            throw new InvalidOperationException("Hãy tạm dừng trước.");
        Run.Step();
        Publish();
    }
    public void ApplyHeater()
    {
        if (IsRunning)
            throw new InvalidOperationException("Hãy đợi xác nhận tạm dừng trước khi sửa nguồn.");
        Run.MoveHeater(ReadHeater());
        Say($"Đã ghi lệnh nguồn tại t={Format(Run.Time)} s; có hiệu lực từ bước kế tiếp.");
    }
    public void SetHeaterFields(Heater h)
    {
        HeaterX = Format(h.Center.X);
        HeaterY = Format(h.Center.Y);
        HeaterRadius = Format(h.Radius);
        HeaterPower = Format(h.Power);
        HeaterEnabled = h.Enabled;
        Notify("");
    }
    public void ShowSnapshot(int index)
    {
        if (IsRunning)
            return;
        if (index < 0 || index >= Result.Snapshots.Count)
            return;
        Frame = Result.Snapshots[index];
        UpdateLabels();
        FrameChanged?.Invoke();
    }
    public async Task LoadResultAsync(RunResult result)
    {
        await StopAsync();
        // Restoration has the same cancellable worker ownership as a running simulation.
        // Reset/open/close must also await this task before replacing the run.
        cancellation = new();
        var token = cancellation.Token;
        IsRunning = true;
        Notify("");
        Say("Đang tái tạo trạng thái từ lịch lệnh. Có thể tạm dừng hoặc reset để hủy.");
        SimulationRun? restored = null;
        double target = result.Snapshots[^1].Time;
        worker = Task.Run(() =>
        {
            var r = SimulationRun.Replay(result);
            while (r.Time < target && !token.IsCancellationRequested)
                r.AdvanceTo(target);
            restored = r;
        });
        try
        {
            await worker;
            if (token.IsCancellationRequested)
                return;
            Run = restored!;
            LoadEditor(Run.Config);
            Result = result;
            Frame = result.Snapshots[^1];
            SetHeaterFields(Run.Heater);
            UpdateLabels();
            FrameChanged?.Invoke();
            Say("Đã mở kết quả; trạng thái được tái tạo bằng lịch lệnh. Có thể tiếp tục nếu chưa kết thúc.");
        }
        finally
        {
            IsRunning = false;
            Notify("");
        }
    }
    public void ClearSchedule()
    {
        template = template with
        {
            Commands = Array.Empty<HeaterCommand>()
        };
        Say("Đã xóa lịch nguồn trong bộ soạn thí nghiệm; bấm Tạo / áp dụng để dùng.");
    }
    public string ScheduleText => string.Join(Environment.NewLine, template.Commands.Select(c => $"t={Format(c.Time)} s → ({Format(c.Heater.Center.X)};{Format(c.Heater.Center.Y)}) m, {Format(c.Heater.Power)} W, {(c.Heater.Enabled ? "bật" : "tắt")}"));
    public void Say(string message)
    {
        Message = message;
        Notify(nameof(Message));
    }
    private void Publish()
    {
        Frame = Run.Capture();
        Result = Run.GetResult();
        UpdateLabels();
        FrameChanged?.Invoke();
    }
    private void UpdateLabels()
    {
        string state = Run.Status switch
        {
            RunStatus.Ready => "Sẵn sàng",
            RunStatus.Running => "Đang chạy",
            RunStatus.Paused => "Đã tạm dừng",
            RunStatus.Completed => "Hoàn thành",
            _ => "Lỗi"
        };
        StatusText = $"{state}  •  t chạy={Format(Run.Time)} s  •  t xem={Format(Frame.Time)} s  •  dt cấu hình={Run.Dt:G6} s  •  dt vừa tính={Run.LastDt:G6} s  •  dt giới hạn={Run.Solver.StableDt:G6} s  •  {Run.Steps} bước";
        var s = Frame.Statistics;
        StatisticsText = $"Min {s.Minimum:F3} °C     Max {s.Maximum:F3} °C     TB thể tích {s.Average:F3} °C     ΔE {s.EnergyChange:G8} J";
        Notify(nameof(StatusText));
        Notify(nameof(StatisticsText));
        Notify(nameof(Result));
        Notify(nameof(CanEdit));
    }
}
