# Thiết kế OOP và luồng dữ liệu

## Trách nhiệm và dependency

| Project | Trách nhiệm | Phụ thuộc |
|---|---|---|
| HeatSim.Core | Hình học, lưới, vật lý, solver, run, snapshot, comparison, preset | .NET chuẩn |
| HeatSim.Infrastructure | JSON có phiên bản, kiểm tra file, ghi nguyên tử, CSV | Core |
| HeatSim.Cli | Lệnh run/step/replay/compare/presets, báo cáo kiểm chứng | Infrastructure, Core |
| HeatSim.App | WPF, ViewModel, worker, heatmap và đồ thị | Infrastructure, Core |
| HeatSim.Tests | xUnit về vật lý, hình học, vòng đời, lưu trữ | Infrastructure, Core |

Core không biết WPF, Dispatcher, đường dẫn file, JSON hay CSV. Tên trường JSON và converter chỉ nằm trong Infrastructure. Không dùng repository/service/interface rỗng chỉ để tăng số lớp.

## Các lớp thực tế

- `PlateGeometry`: kiểm tra đa giác, Contains/ContainsCircle, khoảng cách đến đoạn biên. `GridBuilder.Build` là thuật toán tạo dữ liệu; `GridDomain` chứa ô/mặt và ánh xạ tọa độ→ô.
- `Material`, `Heater`, `InitialCondition`, `HeaterCommand`, `Probe`: record bất biến chứa dữ liệu vật lý.
- `SimulationConfig`: record cấu hình; đầu vào có thể được soạn bằng `with`. Khi tạo run, `Freeze()` sao danh sách và hình học, chỉ nhận ba kiểu biên bất biến đã hỗ trợ. `ValidateAndBuild()` kiểm tra vật lý, hình học, nguồn, probes và giới hạn.
- `IBoundaryCondition`: hợp đồng hệ số W/K và nhiệt độ đích. `InsulatedBoundary`, `FixedTemperatureBoundary`, `ConvectionBoundary` triển khai khác nhau. Solver gọi đa hình tại từng mặt.
- `TemperatureGrid`: mảng private, indexer chỉ đọc; constructor và `ToArray()` sao chép. Không có getter trả trực tiếp mảng nội bộ.
- `HeatSolver`: chuẩn bị nhiệt dung và giới hạn dt, `Step(old,heater,dt)` tính đúng một bước, không sở hữu vòng lặp hay thời gian.
- `SimulationRun`: sở hữu trạng thái nhiệt, nguồn, thời gian, con trỏ lệnh và lịch sử. Chỉ công bố bước hoàn chỉnh. `RunStatus` mô tả vòng đời.
- `RunSnapshot`: bản sao trường nhiệt, nguồn, thống kê và probes tại một thời điểm. `RunResult`: ảnh chụp cấu hình/lịch lệnh/lịch sử và trạng thái; không giữ liên kết tới danh sách đang tăng của run.
- `RunComparison`: chọn/interpolate trường nhiệt tại cùng t, kiểm tra tương thích trước khi tính hiệu.
- `SimulationFiles`: chuyển đổi các DTO riêng với `schemaVersion=1`, kiểm tra file và export. Không serialize `SimulationRun` đang chạy.
- `SimulationViewModel`: bản soạn cấu hình, điều khiển worker, xuất bản frame bất biến trên Dispatcher. `MainWindow` chỉ xử lý điều khiển WPF, hộp thoại và nối heatmap/chart.

## Đóng gói, đa hình và sở hữu

Đóng gói thể hiện ở `TemperatureGrid.values`, `SimulationRun.commandIndex/snapshots`, các setter private của thời gian và trạng thái. Người dùng không thể thay phần tử nhiệt độ qua API công khai. Không chỉ dựa vào tên biến `readonly` trong khi vẫn lộ mảng mutable.

Đa hình được dùng đúng tại `IBoundaryCondition.Conductance`; ba công thức khác nhau cùng được solver dùng không cần `switch` trong vòng tính biên. `switch` khi lưu/đọc ở Infrastructure phục vụ định dạng file, không thay thế đa hình vật lý.

Composition: run có cấu hình đã freeze, solver, miền, nhiệt độ hiện tại và lịch sử của chính nó. Hai run dùng chung cấu hình đầu vào vẫn không chia sẻ mảng nhiệt/nguồn có thể sửa. Geometry, Material, Heater và các record biên là bất biến nên có thể chia sẻ giá trị an toàn; các danh sách đầu vào được sao lại. `RunResult` có thể chia sẻ `RunSnapshot` vì snapshot và các thành phần của nó đều chỉ đọc.

## Một Step()

1. Kiểm tra trạng thái và MaxSteps. Completed trả false; Faulted yêu cầu reset.
2. Sao con trỏ lệnh và nguồn sang biến cục bộ; xử lý lệnh tại t hiện tại theo thứ tự.
3. Chọn mốc gần nhất để không vượt lệnh/snapshot/kết thúc.
4. Solver tính công suất mặt trong một lần, thêm biên và nguồn vào mảng công suất; tính mảng nhiệt mới; kiểm tra hữu hạn.
5. Chỉ sau thành công: cập nhật lưới, thời gian, số bước, dt thực, nguồn và con trỏ lệnh. Xử lý nguồn tại mốc vừa chạm để bước tiếp theo dùng.
6. Lưu snapshot đúng lịch hoặc khi kết thúc; cập nhật Paused khi tiến bước từ Ready. Lỗi đặt Faulted/Error, giữ trường nhiệt và thời gian cũ.

`AdvanceTo(target)` dùng cùng thuật toán nhưng thêm một mốc dừng để tái tạo kết quả giữa hai lịch snapshot. CLI dùng `RunToEnd`; WPF dùng Step trong vòng lặp nền.

## Pause, MoveHeater và reset

Core là single-writer: không gọi Step/Pause/MoveHeater cùng lúc từ nhiều thread. WPF giữ một `worker` và `CancellationTokenSource`. Start đặt Running, worker tính theo batch, xuất bản snapshot trên Dispatcher rồi nghỉ theo chu kỳ hiển thị. Dispatcher xử lý frame trong lúc worker đang await, nên nhãn trạng thái không đọc đồng thời với bước đang ghi.

Pause yêu cầu cancel và await worker. Worker kiểm tra token giữa các bước, kết thúc bước hiện tại rồi đặt Paused; sau await mới bật lại nhập liệu. `MoveHeater` kiểm tra Ready/Paused, đĩa và ô nguồn rồi thêm `HeaterCommand(Time,newHeater)`; chưa đổi nhiệt độ hay thời gian. Thay đổi có hiệu lực từ Step kế tiếp.

Reset/mở mới trước hết await worker cũ; chỉ sau đó thay reference run. Vì không còn callback worker cũ khi reset hoàn tất, không có frame cũ cập nhật nhầm run mới. Đóng cửa sổ cũng đợi worker. Bản đồ không truy cập mảng đang viết; chỉ đọc `RunSnapshot` đã xuất bản.

## Lưu và mở

Config file chứa loại `config`, version và cấu hình; kết quả chứa loại `result`, cấu hình, mọi lệnh theo thời gian, snapshot, thống kê, probes, status/steps/error. JSON dùng số invariant và enum dạng chuỗi. Geometry lưu mảng các điểm; biên lưu `kind=insulated/fixed/convection`, `temperature`, `h`. Các trường cấu hình vật lý chính phải hiện diện; giới hạn tài nguyên có mặc định nếu thiếu. Trường JSON lạ bị từ chối.

Đọc file kiểm tra version/loại/kích thước, dựng và kiểm tra Core, thời gian snapshot tăng nghiêm ngặt, kích thước lưới/probes, số hữu hạn, số bước, giới hạn lịch sử, thống kê khớp nhiệt độ và nhiệt tại probes. Đây là kiểm tra cấu trúc/nhất quán; không phải chữ ký chống sửa file hay chứng minh file đã giải PDE đúng. Lỗi dữ liệu được bọc thành thông báo tiếng Việt.

Ghi JSON qua file tạm trong cùng thư mục rồi `File.Move(overwrite:true)`; cleanup file tạm khi lỗi, từ chối dữ liệu vượt 256 MiB trước khi thay file đích. Không serialize trạng thái worker. Mở kết quả trong WPF phát lại lịch lệnh đến thời gian cuối trên worker có thể hủy để tái tạo run có thể tiếp tục, rồi hiển thị snapshot đã lưu. Reset/mở khác trong lúc tái tạo cũng hủy và await worker này. Với file do ứng dụng sinh, phép phát lại được kiểm thử. File kết quả ngoài nguồn tin cậy cần kiểm chứng vật lý riêng.

## So sánh và hiệu

`RunComparison.At` không ngoại suy. Khi t nằm giữa hai snapshot, nội suy tuyến tính từng ô. Lịch sử có thể đã loại mẫu giữa; cần xem khoảng thời gian thực của hai mẫu trước khi diễn giải biến thiên nhanh. Hai bản đồ có thể khác miền/lưới, nhưng dùng chung min/max màu. Hiệu chỉ tạo khi cùng Nx/Ny, bề dày và cùng danh sách đỉnh theo thứ tự. Kiểm tra này bảo thủ: đa giác tương đương nhưng đảo thứ tự đỉnh vẫn bị xem là không tương thích.

Xem [sơ đồ nguồn và SVG](diagrams/README.md). `design.md` chỉ là trang chuyển tiếp từ bản nháp cũ tới tài liệu kiến trúc này.
