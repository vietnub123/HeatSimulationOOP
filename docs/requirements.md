# Phạm vi và hợp đồng sử dụng

## Mô hình vật lý

Một tấm mỏng, đồng nhất, đẳng hướng; k, ρ, cp không đổi theo nhiệt độ và không gian. Nhiệt độ đồng đều theo chiều dày, không có chuyển pha hay bức xạ. **Bỏ qua trao đổi nhiệt qua hai mặt lớn của tấm**, chỉ xét truyền nhiệt qua các cạnh ngoài. Nguồn gia nhiệt là công suất thực nhận bởi tấm, không phải công suất điện trước tổn hao.

| Đại lượng | Đơn vị nhập |
|---|---|
| Tọa độ, bán kính, bề dày | m |
| Thời gian vật lý, dt, lịch lệnh | s |
| Nhiệt độ, chênh nhiệt | °C; chênh 1 °C tương đương 1 K |
| k | W/(m·K) |
| ρ | kg/m³ |
| cp | J/(kg·K) |
| h | W/(m²·K) |
| P | W |
| ΔE so trạng thái đầu | J |

Thông số nhôm `205;2700;900`, bề dày `0.002` m là **minh họa**, không công bố là số đo hay bảng vật liệu được chứng nhận. Người dùng có thể nhập vật liệu khác. Công suất P ≥ 0; vùng lạnh khởi tạo bằng biên độ âm. Không mô phỏng nguồn hút nhiệt công suất âm trong phiên bản này.

## Hình học

- Một đa giác đơn, một miền liên thông, không lỗ; chiều liệt kê đỉnh tùy ý. Không lặp đỉnh đầu ở cuối danh sách. Cạnh i nối đỉnh i với `(i+1) mod n`, bắt đầu từ 0.
- Kiểm tra số hữu hạn, cạnh bằng 0, diện tích suy biến, tự giao/chạm và cạnh kề chồng nhau. Tolerance hình học bằng `max(width,height) × 10⁻¹⁰`.
- Chia hộp bao thành Nx × Ny. Chỉ ô có tâm thuộc đa giác được dùng; ô biên vẫn có toàn bộ thể tích chữ nhật. Đây là miền bậc thang, không phải cut-cell.
- Mặt biên được gán cho cạnh gốc gần **trung điểm mặt** nhất theo khoảng cách Euclid đến đoạn thẳng. Hòa khoảng cách chọn chỉ số nhỏ hơn theo thứ tự liệt kê. Không lấy một điều kiện biên chung cho toàn đa giác.
- BFS kiểm tra ô hoạt động liên thông qua mặt. Nếu một đoạn gốc không nhận mặt lưới nào, từ chối lưới và yêu cầu tăng độ mịn. Các kiểm tra này phát hiện lưới quá thô, không chứng minh chính xác diện tích hoặc đường biên ở mọi độ mịn.
- Nguồn tròn cần tâm trong đa giác và khoảng cách đến **mọi** đoạn biên ≥ bán kính. Cách này phát hiện đĩa cắt qua góc lõm dù tâm vẫn nằm trong tấm. Nguồn tiếp xúc biên được chấp nhận theo tolerance.

## Chức năng và điều kiện chấp nhận

| Nhóm | Hành vi cần đạt | Kiểm tra |
|---|---|---|
| Khởi tạo | Chữ nhật, đa giác lõm L; đều/tròn/sin; biên từng cạnh | Unit test + GUI smoke |
| Bộ giải | Euler hiện, bảo toàn mặt trong, giới hạn dt gồm biên | Tests + CLI hội tụ |
| Nguồn | Chọn tâm ô trong đĩa, bảo toàn tổng P, lỗi nguồn quá nhỏ | Tests + CLI năng lượng |
| Điều khiển | Ready → Running → Paused/Completed/Faulted, bước đơn, reset | Core tests + worker WPF |
| Di chuyển | Chỉ khi Ready/Paused; lệnh tại thời gian hiện tại; áp dụng bước kế | Replay test + GUI smoke |
| Lưu | JSON cấu hình/kết quả có schemaVersion; snapshot độc lập | Roundtrip + dữ liệu hỏng |
| Xem | Heatmap/legend °C, inspect, min/max/TB/ΔE, probes, history | WPF + ảnh smoke |
| So sánh | Cùng t, chung thang; nội suy; chặn hiệu lưới khác | Tests + WPF smoke |
| Bàn giao | Build/test/CLI/render, hướng dẫn Việt và SVG | Lệnh trong progress |

## Giới hạn tài nguyên và dữ liệu

Mặc định hộp lưới tối đa 200000 ô, mỗi chiều 2–1000; cấu hình cho phép MaxCells đến 1000000. Đỉnh tối đa 1000, điểm đo tối đa 100. Mặc định 2000000 bước, 2000 snapshot, 128 MiB dữ liệu lịch sử. Có thể cấu hình lịch sử đến 2 GiB; đây là số byte ước lượng `nSnapshots × (nCells×8 + nProbes×8 + 256)`, không gồm overhead CLR, bản sao phục vụ hiển thị và chuỗi JSON. Tăng giới hạn phải cân nhắc RAM thực.

Khi lịch sử đầy, bỏ mẫu cũ nhất trừ t=0. Luôn lưu trạng thái cuối hiện có trong `GetResult()`. File JSON đọc/ghi giới hạn 256 MiB; lưu bị từ chối rõ ràng nếu vượt giới hạn, không ghi đè file đích. Chọn số snapshot/độ mịn phù hợp trước khi chạy, vì văn bản JSON lớn hơn dữ liệu số nhị phân. Trong UI, khung hiển thị tính tối đa số bước cấu hình hoặc khoảng 35 ms tính toán, rồi nhường Dispatcher. Nên bắt đầu với 40×40; khả năng phản hồi với miền hàng triệu ô chưa được đo.

Lệnh trùng thời điểm áp dụng theo thứ tự nhập: lệnh cuối quyết định trạng thái nguồn. Lệnh có thể nằm ở t=0 hoặc t=kết thúc; lệnh cuối cùng ở t=kết thúc không tạo thêm nhiệt. Lịch lệnh đã được ghi chứa cả thao tác tương lai của preset để có thể phát lại.

Tạm dừng và lưu/mở/reset phải hủy yêu cầu nền rồi **await worker**. Core có hợp đồng một tác vụ ghi; không tự tạo thread và không hỗ trợ nhiều người ghi cùng một `SimulationRun`. Mỗi lần chạy khác có dữ liệu riêng, được phép dùng ở các tác vụ khác nhau.
