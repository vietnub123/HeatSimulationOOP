using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using HeatSim.Core;

namespace HeatSim.Infrastructure;

public static class SimulationFiles
{
    public const int SchemaVersion = 1;
    private static readonly JsonSerializerOptions Options = CreateOptions();
    private sealed record ConfigFile(int SchemaVersion, string Kind, SimulationConfig Config);
    private sealed record SnapshotData(double Time, double[] Temperatures, Heater Heater, RunStatistics Statistics, double[] ProbeTemperatures);
    private sealed record ResultFile(int SchemaVersion, string Kind, SimulationConfig Config, HeaterCommand[] Commands, SnapshotData[] Snapshots, RunStatus Status, long Steps, string? Error);
    private static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            WriteIndented = true,
            IgnoreReadOnlyProperties = true,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
        };
        options.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false));
        options.Converters.Add(new GeometryConverter());
        options.Converters.Add(new BoundaryConverter());
        return options;
    }
    private sealed class GeometryConverter : JsonConverter<PlateGeometry>
    {
        public override PlateGeometry Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) => new(JsonSerializer.Deserialize<Point2[]>(ref reader, options) ?? throw new JsonException("Thiếu các đỉnh."));
        public override void Write(Utf8JsonWriter writer, PlateGeometry value, JsonSerializerOptions options) => JsonSerializer.Serialize(writer, value.Vertices, options);
    }
    private sealed record BoundaryData(string Kind, double Temperature = 20, double H = 0);
    private sealed class BoundaryConverter : JsonConverter<IBoundaryCondition>
    {
        public override IBoundaryCondition Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
        {
            var d = JsonSerializer.Deserialize<BoundaryData>(ref reader, options) ?? throw new JsonException("Thiếu biên.");
            return d.Kind switch
            {
                "insulated" => new InsulatedBoundary(),
                "fixed" => new FixedTemperatureBoundary(d.Temperature),
                "convection" => new ConvectionBoundary(d.H, d.Temperature),
                _ => throw new JsonException("Loại biên không hợp lệ.")
            };
        }
        public override void Write(Utf8JsonWriter writer, IBoundaryCondition value, JsonSerializerOptions options) => JsonSerializer.Serialize(writer, value switch
        {
            InsulatedBoundary => new BoundaryData("insulated"),
            FixedTemperatureBoundary f => new BoundaryData("fixed", f.Temperature),
            ConvectionBoundary c => new BoundaryData("convection", c.AmbientTemperature, c.H),
            _ => throw new JsonException("Loại biên không hỗ trợ.")
        }, options);
    }
    private static string Read(string path, string kind)
    {
        if (new FileInfo(path).Length > 256L * 1024 * 1024)
            throw new InvalidDataException("File vượt giới hạn đọc 256 MiB; giảm số snapshot khi lưu.");
        string json = File.ReadAllText(path, Encoding.UTF8);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.GetProperty("schemaVersion").GetInt32() != SchemaVersion)
            throw new InvalidDataException("schemaVersion không được hỗ trợ (cần 1).");
        if (root.GetProperty("kind").GetString() != kind)
            throw new InvalidDataException($"Cần file loại {kind}.");
        var config = root.GetProperty("config");
        foreach (string name in new[] { "geometry", "nx", "ny", "thickness", "material", "boundaries", "initial", "heater", "commands", "probes", "endTime", "snapshotInterval" })
            if (!config.TryGetProperty(name, out _))
                throw new InvalidDataException($"Cấu hình thiếu trường {name}.");
        return json;
    }
    private static T WithReadableError<T>(Func<T> action)
    {
        try
        {
            return action();
        }
        catch (Exception e) when (e is JsonException or ArgumentException or InvalidOperationException or KeyNotFoundException or NullReferenceException or OverflowException)
        {
            throw new InvalidDataException("Dữ liệu thí nghiệm không hợp lệ: " + e.Message, e);
        }
    }
    private static void WriteAtomic<T>(string path, T data)
    {
        string full = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        string temp = full + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            string json = JsonSerializer.Serialize(data, Options);
            if (Encoding.UTF8.GetByteCount(json) > 256L * 1024 * 1024)
                throw new InvalidDataException("Kết quả vượt giới hạn JSON 256 MiB; giảm số snapshot hoặc độ mịn trước khi lưu.");
            File.WriteAllText(temp, json, new UTF8Encoding(false));
            File.Move(temp, full, true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
    public static void SaveConfig(string path, SimulationConfig config)
    {
        var validated = new SimulationRun(config);
        WriteAtomic(path, new ConfigFile(SchemaVersion, "config", validated.Config));
    }
    public static SimulationConfig LoadConfig(string path) => WithReadableError(() =>
    {
        var file = JsonSerializer.Deserialize<ConfigFile>(Read(path, "config"), Options)!;
        return new SimulationRun(file.Config).Config;
    });
    public static void SaveResult(string path, RunResult result) => WriteAtomic(path, new ResultFile(SchemaVersion, "result", result.Config, result.Commands.ToArray(),
        result.Snapshots.Select(s => new SnapshotData(s.Time, s.Temperatures.ToArray(), s.Heater, s.Statistics, s.ProbeTemperatures.ToArray())).ToArray(), result.Status, result.Steps, result.Error));
    public static RunResult LoadResult(string path) => WithReadableError(() =>
    {
        var file = JsonSerializer.Deserialize<ResultFile>(Read(path, "result"), Options)!;
        var run = new SimulationRun(file.Config with
        {
            Commands = file.Commands
        });
        if (file.Snapshots.Length < 1 || file.Snapshots.Length > file.Config.MaxSnapshots || file.Steps < 0 || file.Steps > file.Config.MaxSteps || !Enum.IsDefined(file.Status))
            throw new InvalidDataException("Số snapshot, bước hoặc trạng thái không hợp lệ.");
        long bytes = file.Snapshots.Length * (run.Domain.Cells.Count * 8L + file.Config.Probes.Count * 8L + 256);
        if (bytes > file.Config.MaxHistoryBytes)
            throw new InvalidDataException("Snapshot vượt giới hạn bộ nhớ cấu hình.");
        double previous = -1;
        var list = new List<RunSnapshot>();
        var initial = run.Temperatures;
        foreach (var s in file.Snapshots)
        {
            if (!double.IsFinite(s.Time) || s.Time <= previous || s.Time < 0 || s.Time > file.Config.EndTime || s.Temperatures.Length != initial.Count || s.ProbeTemperatures.Length != file.Config.Probes.Count)
                throw new InvalidDataException("Thời gian hoặc kích thước snapshot không hợp lệ.");
            var grid = new TemperatureGrid(s.Temperatures);
            s.Heater.SelectCells(run.Domain);
            double energy = Enumerable.Range(0, grid.Count).Sum(i => (grid[i] - initial[i]) * run.Solver.Capacity);
            double[] expected = [s.Temperatures.Min(), s.Temperatures.Max(), s.Temperatures.Average(), energy];
            double[] actual = [s.Statistics.Minimum, s.Statistics.Maximum, s.Statistics.Average, s.Statistics.EnergyChange];
            if (actual.Where((x, i) => !double.IsFinite(x) || Math.Abs(x - expected[i]) > 1e-7 * Math.Max(1, Math.Abs(expected[i]))).Any())
                throw new InvalidDataException("Số liệu tổng hợp không khớp snapshot.");
            for (int i = 0; i < s.ProbeTemperatures.Length; i++)
                if (!double.IsFinite(s.ProbeTemperatures[i]) || Math.Abs(s.ProbeTemperatures[i] - grid[run.Domain.CellAt(file.Config.Probes[i].Position)]) > 1e-8)
                    throw new InvalidDataException("Số liệu điểm đo không khớp snapshot.");
            list.Add(new(s.Time, grid, s.Heater, s.Statistics, s.ProbeTemperatures));
            previous = s.Time;
        }
        if (list[0].Time != 0 || file.Status == RunStatus.Completed && list[^1].Time != file.Config.EndTime)
            throw new InvalidDataException("Thiếu snapshot đầu/cuối.");
        return new RunResult(file.Config, file.Commands, list, file.Status, file.Steps, file.Error);
    });
    public static void ExportCsv(string path, RunResult result)
    {
        var text = new StringBuilder("time_s,min_C,max_C,average_C,energy_change_J");
        foreach (var p in result.Config.Probes)
            text.Append(',').Append('"').Append(p.Name.Replace("\"", "\"\"")).Append("_C\"");
        text.AppendLine();
        foreach (var s in result.Snapshots)
        {
            var values = new[] { s.Time, s.Statistics.Minimum, s.Statistics.Maximum, s.Statistics.Average, s.Statistics.EnergyChange }.Concat(s.ProbeTemperatures);
            text.AppendLine(string.Join(',', values.Select(v => v.ToString("G17", CultureInfo.InvariantCulture))));
        }
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllText(path, text.ToString(), new UTF8Encoding(true));
    }
}
