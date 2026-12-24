# HeatSim — Mô phỏng dẫn nhiệt 2D

Ứng dụng C# / WPF cho môn OOP, CLI, kiểm thử và hướng dẫn tự xây lại. Giao diện tiếng Việt; số nhập dùng dấu chấm thập phân. Vật liệu mẫu là **dữ liệu minh họa**, không dùng để thiết kế thiết bị thực tế.

## Nội dung 

| Thành phần | Nơi đọc |
|---|---|
| Phạm vi, SI, giả thiết, giới hạn | [requirements](docs/requirements.md) |
| Phương trình và công thức  | [theory](docs/theory.md) |
| OOP, sở hữu dữ liệu, luồng thực thi | [architecture](docs/architecture.md) |
| Tự xây lại theo từng mốc | [rebuild-guide](docs/rebuild-guide.md) |
| Báo cáo LaTeX/PDF: kiến thức, ý tưởng và cách triển khai | [PDF](docs/latex/HeatSim-QuyTrinh.pdf), [nguồn và cách compile](docs/latex/README.md) |
| Kết quả, cách lặp lại, đối chiếu ngoài | [validation](docs/validation.md) |
| Báo cáo CLI đã sinh | [report](artifacts/validation/report.md) |
| Nguồn Mermaid và SVG | [diagrams](docs/diagrams/README.md) |
| Trạng thái công việc | [progress](docs/progress.md) |

Lịch sử được giới hạn bằng số snapshot và số byte ước lượng dữ liệu số, giữ t=0 và các mẫu mới nhất. Khi xem giữa hai mẫu, so sánh nội suy tuyến tính theo thời gian; nội suy qua khoảng lớn sau khi loại mẫu có thể thiếu chi tiết. Tài liệu [validation](docs/validation.md) phân biệt các bước đã chạy và các giới hạn chưa xác minh.

## Một thí nghiệm từ đầu đến cuối

1. Nạp preset **Cách nhiệt – bật rồi tắt nguồn**. Trong các tab bên trái, nhập k, ρ, cp, bề dày, Nx/Ny và thời gian kết thúc. Bấm **Tạo / áp dụng**. Preset có lệnh tắt nguồn lúc 2.35 s; có thể xóa lịch trong tab Nguồn để tự điều khiển.
2. Bấm **Bắt đầu / tiếp tục**, sau đó **Tạm dừng**. Chờ dòng trạng thái xác nhận đã dừng. Nhãn `dt` là giây mô phỏng; chu kỳ hiển thị là mili giây thực, điều chỉnh trong tab Bộ giải.
3. Trong tab Nguồn, đổi tâm thành `(0.035;0.035)` m, bán kính `0.012` m, công suất `15` W, bật nguồn rồi bấm **Ghi lệnh nguồn tại thời gian hiện tại**. Hoặc chọn chế độ Đặt nguồn và bấm bản đồ. Nguồn mới chỉ tác động từ bước kế tiếp.
4. **Tiến một bước**, kiểm tra thời gian và năng lượng, rồi chạy tiếp. Di chuột/bấm ô để xem tọa độ và nhiệt độ. Khi dừng, kéo thanh snapshot để xem lịch sử; đồ thị dưới bản đồ là nhiệt độ tại các điểm đo cố định.
5. **Lưu kết quả**, **Xuất CSV**, **Ghim lần chạy A**. Có thể **Mở kết quả** vừa lưu: ứng dụng phát lại lịch lệnh để tái tạo trạng thái, rồi cho tiếp tục nếu chưa đến thời gian kết thúc. Lưu cấu hình lưu bản đang soạn; lưu kết quả lưu cấu hình thực sự đã chạy và toàn bộ lịch lệnh.
6. Reset hoặc nạp thí nghiệm khác, tạo/chạy B và **Ghim lần chạy B**. Sang tab So sánh, nhập thời gian nằm trong khoảng lịch sử chung, bấm **So sánh**. Hai bản đồ dùng cùng thang màu; hiệu A−B chỉ xuất hiện khi miền/lưới tương thích.
7. Với đa giác mới, nhập các dòng `x;y` ở tab Miền hoặc dùng chế độ Thêm đỉnh / Di chuyển đỉnh gần nhất trên bản đồ. **Xóa đỉnh soạn thảo** trước khi vẽ một đa giác mới. Khung tọa độ canvas lấy từ miền hiện tại; dùng nhập tọa độ để mở rộng ra ngoài khung. Bấm Đồng bộ các cạnh, đặt điều kiện từng cạnh, điều chỉnh nguồn/điểm đo cho nằm trong miền rồi **Tạo / áp dụng**.

Mọi chỉnh sửa cấu hình ngoài nguồn cần tạo lại lần chạy. Reset dùng cấu hình khởi tạo của lần chạy đó. Bản soạn và lần chạy có vòng đời riêng để tránh vô tình thay đổi vật lý giữa chừng.


## Chạy nhanh trên Windows

Cần .NET SDK **10.0.402** hoặc bản vá tương thích nhánh 10.0.4xx; Windows Desktop Runtime 10 đi kèm SDK Windows. Node.js chỉ cần khi render sơ đồ. Môi trường đã kiểm tra: Windows 10.0.26300, .NET SDK 10.0.402, runtime 10.0.13, Node 24.19.0, npm 11.17.0. Mã Core/CLI/Tests không phụ thuộc Windows.

Từ thư mục chứa `HeatSim.slnx`:

```powershell
dotnet restore HeatSim.slnx
dotnet build HeatSim.slnx -c Release --no-restore
dotnet test HeatSim.slnx -c Release --no-build --logger "trx;LogFileName=tests.trx"
dotnet run --project src/HeatSim.App -c Release --no-build
```

Lần restore đầu cần truy cập NuGet để tải xUnit và test SDK. App, Core, Infrastructure, CLI chỉ dùng thư viện chuẩn .NET, không có thư viện thương mại. Không cần workload MAUI.

```powershell
dotnet run --project src/HeatSim.Cli -- step 0 artifacts/one-step
dotnet run --project src/HeatSim.Cli -- presets examples
dotnet run --project src/HeatSim.Cli -- run 1 artifacts/insulated
dotnet run --project src/HeatSim.Cli -- run examples/preset-2.json artifacts/l-shape
dotnet run --project src/HeatSim.Cli -- replay artifacts/insulated.json artifacts/replayed
dotnet run --project src/HeatSim.Cli -- compare artifacts/insulated.json artifacts/replayed.json 1.2 artifacts/difference.csv
dotnet run --project src/HeatSim.Cli -- validate artifacts/validation
npm --prefix docs/diagrams ci
npm --prefix docs/diagrams run render
```

CLI trả exit code 1 nếu dữ liệu sai hoặc kiểm chứng thất bại. Mỗi lệnh `run`, `step`, `replay` xuất JSON và CSV theo tiền tố đường dẫn. `validate` sinh số liệu thật, không đọc bảng điền sẵn. Trong môi trường không có WPF, chạy riêng `dotnet test tests/HeatSim.Tests` và CLI; build toàn solution cần Windows targeting pack.



