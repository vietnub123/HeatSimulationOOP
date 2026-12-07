using System.ComponentModel;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using HeatSim.Core;
using HeatSim.Infrastructure;
using Microsoft.Win32;

namespace HeatSim.App;

public partial class MainWindow : Window
{
    private readonly SimulationViewModel vm;
    private RunResult? left, right;
    private bool refreshing, closing;
    public MainWindow()
    {
        InitializeComponent();
        vm = new(Dispatcher);
        DataContext = vm;
        vm.FrameChanged += Refresh;
        MainHeatmap.PhysicalClick += MapClicked;
        Refresh();
        if (Environment.GetCommandLineArgs().Contains("--smoke"))
            ContentRendered += async (_, _) => await SmokeAsync();
    }
    private async Task Guard(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception ex) { vm.Say("Lỗi: " + ex.Message); MessageBox.Show(this, ex.Message, "Không thể thực hiện", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }
    private void Refresh()
    {
        MainHeatmap.Domain = vm.Run.Domain;
        MainHeatmap.Temperatures = vm.Frame.Temperatures;
        MainHeatmap.Heater = vm.Frame.Heater;
        MainHeatmap.Probes = vm.Run.Config.Probes;
        MainHeatmap.ShowGrid = vm.ShowGrid;
        MainHeatmap.InvalidateVisual();
        Chart.Result = vm.Result;
        Chart.InvalidateVisual();
        refreshing = true;
        HistorySlider.Maximum = Math.Max(0, vm.Result.Snapshots.Count - 1);
        HistorySlider.Value = vm.Result.Snapshots.ToList().FindIndex(s => s.Time == vm.Frame.Time);
        refreshing = false;
    }
    private async void PresetClick(object sender, RoutedEventArgs e) => await Guard(() => vm.NewAsync(Presets.Create(vm.PresetIndex)));
    private async void CreateClick(object sender, RoutedEventArgs e) => await Guard(() => vm.NewAsync());
    private async void StartClick(object sender, RoutedEventArgs e) => await Guard(() => vm.StartAsync());
    private async void PauseClick(object sender, RoutedEventArgs e) => await Guard(async () => { await vm.StopAsync(); vm.Say("Đã tạm dừng tại ranh giới bước tính; có thể sửa nguồn."); });
    private async void ResetClick(object sender, RoutedEventArgs e) => await Guard(() => vm.ResetAsync());
    private async void StepClick(object sender, RoutedEventArgs e) => await Guard(() => { vm.Step(); return Task.CompletedTask; });
    private async void HeaterClick(object sender, RoutedEventArgs e) => await Guard(() => { vm.ApplyHeater(); return Task.CompletedTask; });
    private void HistoryChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!refreshing && DataContext is not null)
            vm.ShowSnapshot((int)e.NewValue);
    }
    private void GridClick(object sender, RoutedEventArgs e) => Refresh();
    private async void SyncEdgesClick(object sender, RoutedEventArgs e) => await Guard(() => { vm.SyncBoundaryRows(); return Task.CompletedTask; });
    private void ClearVerticesClick(object sender, RoutedEventArgs e)
    {
        VerticesInput.Text = "";
        MainHeatmap.EditVertices = [];
        MainHeatmap.InvalidateVisual();
    }
    private void ClearScheduleClick(object sender, RoutedEventArgs e) => vm.ClearSchedule();
    private async void MapClicked(Point2 point) => await Guard(() =>
    {
        if (vm.IsRunning)
            throw new InvalidOperationException("Hãy tạm dừng trước khi thao tác trên bản đồ.");
        if (vm.CanvasMode == 1)
        {
            vm.HeaterX = SimulationViewModel.Format(point.X);
            vm.HeaterY = SimulationViewModel.Format(point.Y);
            vm.SetHeaterFields(vm.ReadHeater());
            vm.ApplyHeater();
        }
        else if (vm.CanvasMode is 2 or 3)
        {
            var vertices = SimulationViewModel.ParseVertices(vm.Vertices).ToList();
            if (vm.CanvasMode == 2 || vertices.Count == 0)
                vertices.Add(point);
            else
            {
                int index = Enumerable.Range(0, vertices.Count).MinBy(i => vertices[i].Distance(point));
                vertices[index] = point;
            }
            VerticesInput.Text = string.Join(Environment.NewLine, vertices.Select(p => $"{SimulationViewModel.Format(p.X)};{SimulationViewModel.Format(p.Y)}"));
            MainHeatmap.EditVertices = vertices.ToArray();
            MainHeatmap.InvalidateVisual();
        }
        else
        {
            int i = vm.Run.Domain.CellAt(point);
            vm.Say(i < 0 ? "Điểm ngoài miền hoạt động." : $"({point.X:G6};{point.Y:G6}) m; ô {i}; T={vm.Frame.Temperatures[i]:F5} °C tại t={vm.Frame.Time:G6} s.");
        }
        return Task.CompletedTask;
    });
    private static string? OpenPath()
    {
        var dialog = new OpenFileDialog { Filter = "HeatSim JSON (*.json)|*.json" };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }
    private static string? SavePath(string extension, string name)
    {
        var dialog = new SaveFileDialog { Filter = extension == "csv" ? "CSV (*.csv)|*.csv" : "HeatSim JSON (*.json)|*.json", FileName = name, DefaultExt = extension };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }
    private async void OpenConfigClick(object sender, RoutedEventArgs e) => await Guard(async () => { await vm.StopAsync(); var path = OpenPath(); if (path is not null) await vm.NewAsync(SimulationFiles.LoadConfig(path)); });
    private async void SaveConfigClick(object sender, RoutedEventArgs e) => await Guard(async () => { await vm.StopAsync(); var c = vm.ReadConfig(); _ = new SimulationRun(c); var path = SavePath("json", "config.json"); if (path is not null) { SimulationFiles.SaveConfig(path, c); vm.Say("Đã lưu cấu hình: " + path); } });
    private async void OpenResultClick(object sender, RoutedEventArgs e) => await Guard(async () => { await vm.StopAsync(); var path = OpenPath(); if (path is not null) await vm.LoadResultAsync(SimulationFiles.LoadResult(path)); });
    private async void SaveResultClick(object sender, RoutedEventArgs e) => await Guard(async () => { await vm.StopAsync(); var path = SavePath("json", "result.json"); if (path is not null) { SimulationFiles.SaveResult(path, vm.Result); vm.Say("Đã lưu kết quả: " + path); } });
    private async void ExportClick(object sender, RoutedEventArgs e) => await Guard(async () => { await vm.StopAsync(); var path = SavePath("csv", "temperatures.csv"); if (path is not null) { SimulationFiles.ExportCsv(path, vm.Result); vm.Say("Đã xuất CSV: " + path); } });
    private async void PinAClick(object sender, RoutedEventArgs e) => await Guard(async () => { await vm.StopAsync(); left = vm.Result; ComparisonInfo.Text = "A: " + left.Config.Name; vm.Say("Đã ghim A. Reset hoặc nạp preset khác để chạy B."); });
    private async void PinBClick(object sender, RoutedEventArgs e) => await Guard(async () => { await vm.StopAsync(); right = vm.Result; ComparisonInfo.Text += "  • B: " + right.Config.Name; vm.Say("Đã ghim B. Chọn tab So sánh và thời gian vật lý chung."); });
    private async void LoadAClick(object sender, RoutedEventArgs e) => await Guard(() => { var path = OpenPath(); if (path is not null) { left = SimulationFiles.LoadResult(path); ComparisonInfo.Text = "A: " + left.Config.Name; } return Task.CompletedTask; });
    private async void LoadBClick(object sender, RoutedEventArgs e) => await Guard(() => { var path = OpenPath(); if (path is not null) { right = SimulationFiles.LoadResult(path); ComparisonInfo.Text += "  • B: " + right.Config.Name; } return Task.CompletedTask; });
    private async void CompareClick(object sender, RoutedEventArgs e) => await Guard(() => { Compare(); return Task.CompletedTask; });
    private void Compare()
    {
        if (left is null || right is null)
            throw new InvalidOperationException("Cần chọn cả kết quả A và B.");
        double time = SimulationViewModel.Number(ComparisonTime.Text, "Thời gian so sánh");
        var f = RunComparison.Compare(left, right, time);
        void Set(HeatmapView view, SimulationConfig config, TemperatureGrid temperatures, double min, double max)
        {
            view.Domain = config.ValidateAndBuild();
            view.Temperatures = temperatures;
            view.ColorMinimum = min;
            view.ColorMaximum = max;
            view.Probes = config.Probes;
            view.ShowGrid = vm.ShowGrid;
            view.InvalidateVisual();
        }
        Set(LeftHeatmap, left.Config, f.Left, f.Minimum, f.Maximum);
        Set(RightHeatmap, right.Config, f.Right, f.Minimum, f.Maximum);
        DifferenceHeatmap.Domain = null;
        DifferenceHeatmap.Temperatures = null;
        if (f.Difference is not null)
        {
            double extent = f.Difference.ToArray().Max(Math.Abs);
            if (extent == 0)
                extent = 1;
            Set(DifferenceHeatmap, left.Config, f.Difference, -extent, extent);
        }
        DifferenceHeatmap.InvalidateVisual();
        ComparisonInfo.Text = $"A: {left.Config.Name}  • B: {right.Config.Name}  • t={time:G6} s  • thang chung [{f.Minimum:G6}, {f.Maximum:G6}] °C  • {(f.Difference is null ? "Không tương thích: không có bản đồ hiệu" : "Miền/lưới tương thích")}";
    }
    private async void WindowClosing(object? sender, CancelEventArgs e)
    {
        if (closing)
            return;
        e.Cancel = true;
        try
        {
            await vm.StopAsync();
        }
        catch (Exception ex) { vm.Say(ex.Message); }
        finally { closing = true; Close(); }
    }
    private async Task SmokeAsync()
    {
        string dir = Path.GetFullPath("artifacts/gui-smoke");
        Directory.CreateDirectory(dir);
        var report = new StringBuilder("# WPF smoke test\n\n");
        try
        {
            await vm.NewAsync(Presets.Create(1) with
            {
                EndTime = 3,
                SnapshotInterval = 0.1
            });
            void PauseOnFirstFrame()
            {
                if (vm.IsRunning && vm.Frame.Time > 0)
                    vm.RequestPause();
            }
            vm.FrameChanged += PauseOnFirstFrame;
            StartButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            while (vm.IsRunning)
                await Task.Delay(20);
            vm.FrameChanged -= PauseOnFirstFrame;
            PauseButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            await vm.StopAsync();
            if (vm.IsRunning || vm.Run.Status != RunStatus.Paused || vm.Run.Time <= 0)
                throw new Exception($"Start / pause không đạt: IsRunning={vm.IsRunning}, trạng thái={vm.Run.Status}, t={vm.Run.Time}, message={vm.Message}.");
            report.AppendLine("- PASS: nút Bắt đầu chạy worker, pause chờ ranh giới bước.");
            vm.HeaterX = "0.035";
            ApplyHeaterButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            vm.Step();
            if (vm.Run.Heater.Center.X != 0.035)
                throw new Exception("Di chuyển nguồn không áp dụng.");
            report.AppendLine("- PASS: sửa nguồn sau pause, bước tiếp áp dụng lệnh.");
            SimulationFiles.SaveResult(Path.Combine(dir, "paused.json"), vm.Result);
            var saved = SimulationFiles.LoadResult(Path.Combine(dir, "paused.json"));
            await vm.LoadResultAsync(saved);
            left = vm.Result;
            var continuing = vm.StartAsync();
            await continuing;
            right = vm.Result;
            if (vm.Run.Status != RunStatus.Completed)
                throw new Exception("Tiếp tục không hoàn thành.");
            SimulationFiles.SaveResult(Path.Combine(dir, "completed.json"), vm.Result);
            SimulationFiles.ExportCsv(Path.Combine(dir, "completed.csv"), vm.Result);
            ComparisonTime.Text = SimulationViewModel.Format(left.Snapshots[^1].Time);
            Compare();
            report.AppendLine("- PASS: lưu / mở / tái tạo / tiếp tục / CSV / so sánh cùng thời gian.");
            HistorySlider.Value = 0;
            HistorySlider.Value = HistorySlider.Maximum;
            await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Render);
            void Screenshot(string name)
            {
                var image = new RenderTargetBitmap((int)ActualWidth, (int)ActualHeight, 96, 96, PixelFormats.Pbgra32);
                image.Render(this);
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(image));
                using var stream = File.Create(Path.Combine(dir, name));
                encoder.Save(stream);
            }
            Screenshot("window.png");
            WorkspaceTabs.SelectedIndex = 1;
            UpdateLayout();
            await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Render);
            Screenshot("comparison.png");
            WorkspaceTabs.SelectedIndex = 0;
            await vm.ResetAsync();
            if (vm.Run.Time != 0)
                throw new Exception("Reset không về 0.");
            var restoring = vm.LoadResultAsync(saved);
            await vm.ResetAsync();
            await restoring;
            if (vm.Run.Time != 0 || vm.IsRunning)
                throw new Exception("Reset trong lúc tái tạo kết quả không hủy worker cũ.");
            var computing = vm.StartAsync();
            await vm.NewAsync(Presets.LShape());
            await computing;
            if (vm.Run.Config.Name != Presets.Names[2] || vm.Run.Time != 0)
                throw new Exception("Mở miền mới khi đang chạy nhận cập nhật từ worker cũ.");
            vm.Step();
            report.AppendLine("- PASS: snapshot slider, render PNG, reset, nạp miền L và tiến bước.");
            report.AppendLine("- PASS: reset khi đang tái tạo và mở miền mới khi đang chạy đều hủy/await worker cũ.");
            report.AppendLine("\nĐã chạy bằng cửa sổ WPF thật; đây là smoke tự động trong ứng dụng, chưa phải đánh giá thao tác chuột/thị giác thủ công toàn bộ màn hình.");
            Environment.ExitCode = 0;
        }
        catch (Exception ex) { report.AppendLine("- FAIL: " + ex); Environment.ExitCode = 1; }
        finally { File.WriteAllText("artifacts/gui-smoke-report.md", report.ToString()); closing = true; Close(); }
    }
}
