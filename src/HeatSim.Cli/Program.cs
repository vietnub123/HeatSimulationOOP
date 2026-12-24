using System.Globalization;
using System.Text;
using System.Text.Json;
using HeatSim.Core;
using HeatSim.Infrastructure;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
try
{
    string command = args.FirstOrDefault() ?? "help";
    int required = command switch
    {
        "replay" => 2,
        "compare" => 4,
        "field" => 3,
        _ => 1
    };
    if (args.Length < required)
        throw new ArgumentException($"Lệnh {command} thiếu tham số. Chạy help để xem cú pháp.");
    switch (command)
    {
        case "validate":
            Environment.ExitCode = Validation.Execute(args.ElementAtOrDefault(1) ?? "artifacts/validation");
            break;
        case "presets":
            string folder = args.ElementAtOrDefault(1) ?? "examples";
            Directory.CreateDirectory(folder);
            for (int i = 0; i < 3; i++)
                SimulationFiles.SaveConfig(Path.Combine(folder, $"preset-{i}.json"), Presets.Create(i));
            SimulationFiles.SaveConfig(Path.Combine(folder, "sine.json"), Presets.Sine(40));
            Console.WriteLine($"Đã ghi cấu hình vào {folder}");
            break;
        case "run":
        case "step":
            string source = args.ElementAtOrDefault(1) ?? "0";
            var config = int.TryParse(source, out int preset) ? Presets.Create(preset) : SimulationFiles.LoadConfig(source);
            var run = new SimulationRun(config);
            if (command == "step")
                run.Step();
            else
                run.RunToEnd();
            Save(run.GetResult(), args.ElementAtOrDefault(2) ?? "artifacts/run");
            break;
        case "replay":
            var replay = SimulationRun.Replay(SimulationFiles.LoadResult(args[1]));
            replay.RunToEnd();
            Save(replay.GetResult(), args.ElementAtOrDefault(2) ?? "artifacts/replay");
            break;
        case "compare":
            var left = SimulationFiles.LoadResult(args[1]);
            var right = SimulationFiles.LoadResult(args[2]);
            double time = double.Parse(args[3], CultureInfo.InvariantCulture);
            var frame = RunComparison.Compare(left, right, time);
            var output = new StringBuilder("cell,left_C,right_C,difference_C\n");
            if (frame.Difference is not null)
                for (int i = 0; i < frame.Left.Count; i++)
                    output.AppendLine($"{i},{frame.Left[i]:G17},{frame.Right[i]:G17},{frame.Difference[i]:G17}");
            else
                Console.WriteLine("Miền/lưới không tương thích: chỉ so sánh bản đồ riêng, không xuất hiệu từng ô.");
            string target = args.ElementAtOrDefault(4) ?? "artifacts/comparison.csv";
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(target))!);
            File.WriteAllText(target, output.ToString());
            Console.WriteLine($"t={time} s; thang chung [{frame.Minimum:G6}, {frame.Maximum:G6}] °C; nội suy tuyến tính theo thời gian.");
            break;
        case "field":
            var fieldResult = SimulationFiles.LoadResult(args[1]);
            double fieldTime = double.Parse(args[2], CultureInfo.InvariantCulture);
            var field = RunComparison.At(fieldResult, fieldTime);
            var domain = fieldResult.Config.ValidateAndBuild();
            string fieldPath = args.ElementAtOrDefault(3) ?? "artifacts/field.csv";
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(fieldPath))!);
            var fieldCsv = new StringBuilder("x_m,y_m,temperature_C\n");
            foreach (var cell in domain.Cells)
                fieldCsv.AppendLine($"{cell.Center.X:G17},{cell.Center.Y:G17},{field[cell.Index]:G17}");
            File.WriteAllText(fieldPath, fieldCsv.ToString());
            Console.WriteLine($"Đã xuất trường tại tâm ô, t={fieldTime:G8} s: {fieldPath}");
            break;
        default:
            Console.WriteLine("HeatSim CLI\n  presets [examples]\n  step [0|1|2|config.json] [output-prefix]\n  run [0|1|2|config.json] [output-prefix]\n  validate [artifacts/validation]\n  replay result.json [output-prefix]\n  compare a.json b.json time_s [output.csv]\n  field result.json time_s [output.csv]");
            break;
    }
}
catch (Exception ex) { Console.Error.WriteLine("Lỗi: " + ex.Message); Environment.ExitCode = 1; }

static void Save(RunResult result, string prefix)
{
    SimulationFiles.SaveResult(prefix + ".json", result);
    SimulationFiles.ExportCsv(prefix + ".csv", result);
    var s = result.Snapshots[^1];
    Console.WriteLine($"{result.Config.Name}: {result.Status}; t={s.Time:G8} s; {result.Steps} bước; ΔE={s.Statistics.EnergyChange:G12} J; {prefix}.json/.csv");
}

internal static class Validation
{
    private sealed record Check(string Name, double Error, double Tolerance, bool Passed);
    private sealed record Convergence(string Kind, int N, double Dt, long Steps, double Rms, double Max, double? Order);
    public static int Execute(string folder)
    {
        Directory.CreateDirectory(folder);
        var checks = new List<Check>();
        var rows = new List<Convergence>();
        void Add(string name, double error, double tolerance)
        {
            checks.Add(new(name, error, tolerance, double.IsFinite(error) && error <= tolerance));
        }
        SimulationRun Solve(SimulationConfig config)
        {
            var r = new SimulationRun(config);
            r.RunToEnd();
            return r;
        }
        var baseConfig = new SimulationConfig { Nx = 20, Ny = 20, EndTime = 1.37, SnapshotInterval = 0.11 };
        var eq = Solve(baseConfig with
        {
            Boundaries = [new FixedTemperatureBoundary(20), new ConvectionBoundary(25, 20), new InsulatedBoundary(), new FixedTemperatureBoundary(20)]
        });
        Add("Cân bằng đồng đều", eq.Temperatures.ToArray().Max(t => Math.Abs(t - 20)), 1e-12);
        var conserved = Solve(baseConfig with
        {
            Initial = new(InitialKind.Circle, 20, 80, new(0.05, 0.05), 0.025)
        });
        Add("Cách nhiệt, nguồn tắt: |ΔE| (J)", Math.Abs(conserved.Capture().Statistics.EnergyChange), 1e-8);
        var h = baseConfig.Heater with
        {
            Enabled = true,
            Power = 13
        };
        var powered = Solve(baseConfig with
        {
            Heater = h,
            Commands = [new(0.237, h with { Center = new(0.025, 0.025) }), new(0.853, h with { Enabled = false })]
        });
        Add("Nguồn di động, bật 0.853 s: |ΔE − Pτ| (J)", Math.Abs(powered.Capture().Statistics.EnergyChange - 13 * 0.853), 1e-8);
        var orderConfig = baseConfig with
        {
            Commands = [new(0, h with { Power = 1 }), new(0, h with { Power = 3 })]
        };
        var ordered = Solve(orderConfig);
        Add("Lệnh trùng thời điểm: lệnh sau thắng (J)", Math.Abs(ordered.Capture().Statistics.EnergyChange - 3 * baseConfig.EndTime), 1e-8);
        var replay = SimulationRun.Replay(powered.GetResult());
        replay.RunToEnd();
        Add("Phát lại cùng lịch lệnh", replay.Temperatures.ToArray().Zip(powered.Temperatures.ToArray()).Max(p => Math.Abs(p.First - p.Second)), 0);
        SimulationFiles.SaveResult(Path.Combine(folder, "energy-result.json"), powered.GetResult());
        SimulationFiles.ExportCsv(Path.Combine(folder, "energy.csv"), powered.GetResult());
        var loaded = SimulationFiles.LoadResult(Path.Combine(folder, "energy-result.json"));
        Add("JSON roundtrip", loaded.Snapshots[^1].Temperatures.ToArray().Zip(powered.Temperatures.ToArray()).Max(p => Math.Abs(p.First - p.Second)), 0);
        var l = Solve(Presets.LShape());
        SimulationFiles.SaveResult(Path.Combine(folder, "l-shape-result.json"), l.GetResult());
        SimulationFiles.ExportCsv(Path.Combine(folder, "l-shape.csv"), l.GetResult());
        Add("Đa giác lõm: từ chối nguồn cắt góc", Presets.LShape().Geometry.ContainsCircle(new(0.035, 0.035), 0.01) ? 1 : 0, 0);
        foreach (string kind in new[] { "space", "time" })
        {
            double? previous = null;
            int[] sizes = kind == "space" ? [10, 20, 40, 80] : [40, 40, 40, 40];
            // Spatial study: very small fixed dt isolates spatial error. Temporal study: compare to exact semi-discrete eigenmode.
            for (int level = 0; level < 4; level++)
            {
                int n = sizes[level];
                double dt = kind == "space" ? 0.00005 : 0.002 / Math.Pow(2, level);
                var r = Solve(Presets.Sine(n, dt));
                double sum = 0, max = 0;
                double lambda = kind == "space" ? r.Config.Material.Alpha * Math.PI * Math.PI * 200 :
                    8 * r.Config.Material.Alpha / Math.Pow(0.1 / n, 2) * Math.Pow(Math.Sin(Math.PI / (2 * n)), 2);
                foreach (var cell in r.Domain.Cells)
                {
                    double exact = 20 + 50 * Math.Sin(Math.PI * cell.Center.X / 0.1) * Math.Sin(Math.PI * cell.Center.Y / 0.1) * Math.Exp(-lambda * r.Time);
                    double e = r.Temperatures[cell.Index] - exact;
                    sum += e * e;
                    max = Math.Max(max, Math.Abs(e));
                }
                double rms = Math.Sqrt(sum / r.Domain.Cells.Count);
                double? order = previous is null ? null : Math.Log(previous.Value / rms, 2);
                rows.Add(new(kind, n, dt, r.Steps, rms, max, order));
                if (previous.HasValue)
                    Add($"Hội tụ {kind}, mức {level}", rms / previous.Value, kind == "space" ? 0.4 : 0.6);
                previous = rms;
            }
        }
        var csv = new StringBuilder("study,n,dt_s,steps,rms_C,max_C,order\n");
        foreach (var r in rows)
            csv.AppendLine($"{r.Kind},{r.N},{r.Dt:G17},{r.Steps},{r.Rms:G17},{r.Max:G17},{r.Order:G8}");
        File.WriteAllText(Path.Combine(folder, "convergence.csv"), csv.ToString());
        var report = new StringBuilder("# Báo cáo kiểm chứng thực thi\n\n");
        report.AppendLine($"Sinh lúc {DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(7)):O} (Asia/Bangkok); .NET {Environment.Version}; {System.Runtime.InteropServices.RuntimeInformation.OSDescription}.\n");
        report.AppendLine("Giá trị đối chiếu tại **tâm ô**, không phải trung bình tích phân ô.\n\n| Phép kiểm tra | Sai số | Ngưỡng | Đạt |\n|---|---:|---:|:---:|");
        foreach (var c in checks)
            report.AppendLine($"| {c.Name.Replace("|", "\\|")} | {c.Error:G10} | {c.Tolerance:G6} | {(c.Passed ? "PASS" : "FAIL")} |");
        report.AppendLine("\n| Nghiên cứu | N | dt (s) | Bước | RMS (°C) | Max (°C) | Bậc |\n|---|---:|---:|---:|---:|---:|---:|");
        foreach (var r in rows)
            report.AppendLine($"| {r.Kind} | {r.N} | {r.Dt:G6} | {r.Steps} | {r.Rms:G10} | {r.Max:G10} | {r.Order:F4} |");
        report.AppendLine("\nSpace: so nghiệm PDE giải tích, dt nhỏ cố định. Time: so nghiệm chính xác của hệ bán rời rạc (cùng lưới), tách sai số Euler khỏi sai số lưới. Chưa đối chiếu với phần mềm ngoài.\n");
        File.WriteAllText(Path.Combine(folder, "report.md"), report.ToString());
        File.WriteAllText(Path.Combine(folder, "checks.json"), JsonSerializer.Serialize(checks, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine(report.ToString());
        return checks.All(c => c.Passed) ? 0 : 1;
    }
}
