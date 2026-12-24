# Cấu hình chạy ngay

Các file được tạo bởi `dotnet run --project src/HeatSim.Cli -- presets examples`, cùng schema với file do WPF lưu.

| File | Nội dung |
|---|---|
| preset-0.json | Vùng nóng 100 °C giữa tấm, nền và mép 20 °C, nguồn tắt |
| preset-1.json | Cách nhiệt, nguồn 10 W từ t=0 đến 2.35 s; ΔE cuối 23.5 J |
| preset-2.json | Miền L, biên hỗn hợp, nguồn 8 W di chuyển lúc 2.15 và 4.2 s, tắt lúc 7 s |
| sine.json | Nghiệm sin kiểm chứng trên lưới 40×40, t kết thúc 1 s |

```powershell
dotnet run --project src/HeatSim.Cli -- run examples/preset-2.json artifacts/my-l-run
```

Trong WPF chọn Mở cấu hình JSON rồi chọn một trong các file trên. Nguồn/vật liệu là dữ liệu minh họa. Cạnh đánh số theo thứ tự đỉnh từ 0; tọa độ SI, số thập phân dùng dấu chấm. Lệnh có cùng thời điểm xử lý theo thứ tự trong mảng.
