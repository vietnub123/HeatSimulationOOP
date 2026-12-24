# Kiểm chứng, kết quả và giới hạn

## Bằng chứng có thể lặp lại

```powershell
dotnet build HeatSim.slnx -c Release
dotnet test HeatSim.slnx -c Release --no-build --logger "trx;LogFileName=tests.trx"
dotnet run --project src/HeatSim.Cli -c Release --no-build -- validate artifacts/validation
dotnet run --project src/HeatSim.App -c Release --no-build -- --smoke
npm --prefix docs/diagrams run render
```

Báo cáo số liệu thật được CLI sinh tại [artifacts/validation/report.md](../artifacts/validation/report.md), [convergence.csv](../artifacts/validation/convergence.csv), [checks.json](../artifacts/validation/checks.json). Dữ liệu năng lượng và miền L có JSON kết quả cùng CSV đi kèm. Không cần tin các con số tóm tắt dưới đây: chạy lại lệnh để tạo lại toàn bộ bảng.

## Các bài vật lý

| Bài | Kỳ vọng | Kết quả thực thi tiêu biểu |
|---|---|---|
| Đồng đều 20 °C, biên cố định/đối lưu cũng 20 °C, nguồn tắt | Không thay đổi | Sai số 0 °C |
| Cách nhiệt, vùng tròn nóng ban đầu, nguồn tắt | ΔE=0 | Sai số khoảng 1.07×10⁻¹³ J |
| Cách nhiệt, nguồn 13 W, chuyển tâm t=0.237 s, tắt t=0.853 s | ΔE=11.089 J | Sai số khoảng 3.55×10⁻¹⁵ J |
| Hai lệnh cùng t=0, công suất 1 rồi 3 W, chạy 1.37 s | Lệnh sau thắng, ΔE=4.11 J | Sai số khoảng 2.66×10⁻¹⁵ J |
| Phát lại cùng cấu hình và lịch lệnh | Trường nhiệt trùng | Sai số 0 trong lần kiểm tra này |
| JSON roundtrip | Mảng nhiệt không đổi | Sai số 0 |

Ngưỡng cho sai số năng lượng là 10⁻⁸ J, cân bằng 10⁻¹² °C. Tổng năng lượng so tương đối với trường đầu để tránh trừ hai tổng lớn không cần thiết. Các ngưỡng này dành cho kích thước bài mẫu, không phải bảo đảm tuyệt đối với mọi cỡ miền và thông số.

## Nghiệm sin và hội tụ

Miền chữ nhật `Lx=Ly=0.1 m`, Tb=20 °C, A=50 °C, k=205, ρ=2700, cp=900, b=0.002 m, nguồn tắt, mọi cạnh giữ Tb. So **giá trị tại tâm ô**, không phải trung bình tích phân ô:

$$
T(x,y,t)=T_b+A\sin(\pi x/L_x)\sin(\pi y/L_y)
\exp[-\alpha\pi^2(L_x^{-2}+L_y^{-2})t].
$$

Sai số tại t=1 s:

$$
e_i=T_i-T_{\mathrm{exact}}(x_i,y_i,t),\qquad
E_{\mathrm{RMS}}=\sqrt{\frac{\sum_i V_i e_i^2}{\sum_iV_i}},\qquad
E_\infty=\max_i|e_i|.
$$

Các ô bằng thể tích nên RMS trong code là `sqrt(Average(e²))`. Bậc thực nghiệm khi chia đôi h hoặc dt:

$$
p=\log_2(E_{\rm coarse}/E_{\rm fine}).
$$

**Tách sai số lưới:** giữ dt=0.00005 s nhỏ, tăng N=10,20,40,80, so nghiệm PDE ở trên.

| N | RMS (°C) | Bậc so mức trước |
|---:|---:|---:|
| 10 | 0.02889788146 | — |
| 20 | 0.007227614076 | 1.9994 |
| 40 | 0.001796783621 | 2.0081 |
| 80 | 0.0004382465265 | 2.0356 |

Đây là xu hướng gần bậc hai cho chữ nhật, chưa chứng minh bậc hai ở biên đa giác bậc thang. dt vẫn hữu hạn nên không gọi là sai số không gian thuần túy tuyệt đối.

**Tách sai số Euler:** giữ N=40; so với nghiệm chính xác của hệ **bán rời rạc cùng lưới**, có trị riêng:

$$
\lambda_h=4\alpha\left[\frac{\sin^2(\pi/(2N_x))}{\Delta x^2}+\frac{\sin^2(\pi/(2N_y))}{\Delta y^2}\right].
$$

Thay hệ số suy giảm trong nghiệm sin bằng `exp(−λh t)`. Vì dạng sin là eigenmode của ma trận rời rạc cell-centered cùng quy tắc biên nửa ô, cách này loại sai số không gian khỏi phép đo thời gian.

| dt (s) | RMS với nghiệm bán rời rạc (°C) | Bậc |
|---:|---:|---:|
| 0.002 | 0.0005864826349 | — |
| 0.001 | 0.0002932108060 | 1.0002 |
| 0.0005 | 0.0001465977765 | 1.0001 |
| 0.00025 | 0.00007329698179 | 1.0000 |

CLI yêu cầu tỷ lệ lỗi mới/cũ ≤0.4 cho nghiên cứu space và ≤0.6 cho time. Số bước có thể dư một bước rất nhỏ vì biểu diễn nhị phân của dt; thời gian cuối vẫn được gán chính xác bằng mốc kết thúc.

## Unit test và thử WPF

19 test xUnit có ý nghĩa nằm trong `tests/HeatSim.Tests/CoreTests.cs`: cân bằng, năng lượng, nguồn di động, giới hạn dt ở góc, đối lưu nối tiếp, góc lõm, hình học sai, nguồn quá nhỏ, lệnh trùng và replay, snapshot/config/run độc lập, lỗi bước không công bố một phần, lịch sử giới hạn, so sánh/nội suy/khác lưới, JSON roundtrip/version sai, nghiệm sin, lưới mất cạnh/mất kết nối, mốc thời gian chính xác, trạng thái Running/cancel, giới hạn tài nguyên và file kết quả bị sửa/hỏng.

GUI smoke mở **cửa sổ WPF thật**, thực hiện Start/Pause, áp dụng nguồn mới sau dừng, Step, save/open/replay/resume, CSV, so sánh, kéo history bằng giá trị điều khiển, reset và nạp L. Báo cáo tại [gui-smoke-report.md](../artifacts/gui-smoke-report.md); PNG cửa sổ và tab so sánh sinh vào `artifacts/gui-smoke/`. Thư mục này được gitignore để tránh đưa file tạm lớn vào phiên bản. Smoke gọi button events và API ViewModel; không thay cho thao tác chuột/bàn phím thủ công toàn bộ màn hình.

## Hướng dẫn đối chiếu bằng phần mềm ngoài

**Chưa chạy đối chiếu FiPy/COMSOL/ANSYS trong phiên này. Không có kết quả phần mềm ngoài để công bố.** Phần dưới là quy trình tái lập đề xuất với [FiPy của NIST](https://pages.nist.gov/fipy/en/stable/generated/examples.diffusion.mesh1D.html), phần mềm thể tích hữu hạn độc lập. Tài liệu chính thức minh họa `TransientTerm == ExplicitDiffusionTerm` và ràng buộc giá trị mặt. Python/FiPy là công cụ kiểm tra ngoài, không phải dependency của ứng dụng C#.

1. Sinh cấu hình mẫu: `dotnet run --project src/HeatSim.Cli -- presets examples`. Trong bản sao `examples/sine.json`, đặt `manualDt` thành `0.00025`, giữ Nx=Ny=40, endTime=1 và snapshotInterval=1.
2. Chạy `dotnet run --project src/HeatSim.Cli -- run examples/sine.json artifacts/sine40`, sau đó `dotnet run --project src/HeatSim.Cli -- field artifacts/sine40.json 1 artifacts/sine40-field.csv` để xuất tọa độ tâm và nhiệt độ.
3. Trong môi trường Python riêng, cài FiPy theo tài liệu NIST. Tạo Grid2D(40×40, dx=dy=0.0025 m), cell-centered, khởi tạo cùng sin, constrain T=20 trên exteriorFaces. Dùng `alpha=205/(2700*900)` và bước hiện dt=0.00025 s trong 4000 bước. Không thêm mất nhiệt qua hai mặt lớn, không nguồn.

Mã tham khảo để tự chạy, **chưa thực thi ở đây**:

```python
import numpy as np
from fipy import Grid2D, CellVariable, TransientTerm, ExplicitDiffusionTerm

mesh = Grid2D(nx=40, ny=40, dx=0.0025, dy=0.0025)
x, y = np.asarray(mesh.cellCenters)
temperature = CellVariable(mesh=mesh, value=20 + 50*np.sin(np.pi*x/0.1)*np.sin(np.pi*y/0.1))
temperature.constrain(20, mesh.exteriorFaces)
equation = TransientTerm() == ExplicitDiffusionTerm(coeff=205/(2700*900))
for _ in range(4000):
    equation.solve(var=temperature, dt=0.00025)
heat = np.genfromtxt('artifacts/sine40-field.csv', delimiter=',', names=True)
assert np.allclose(heat['x_m'], x) and np.allclose(heat['y_m'], y)
error = np.asarray(temperature) - heat['temperature_C']
print('RMS C:', np.sqrt(np.mean(error**2)), 'max C:', np.max(np.abs(error)))
np.savetxt('artifacts/fipy-field.csv', np.column_stack((x, y, temperature)), delimiter=',')
```

4. Ghi phiên bản Python/FiPy, cấu hình, dt thực tế và định dạng dữ liệu. Xác nhận thứ tự ô bằng tọa độ trước khi lấy hiệu. Nếu khác thứ tự, ánh xạ theo cặp x/y, không trừ mảng index tùy ý. Đề xuất ngưỡng bắt đầu 10⁻⁶ °C cho cùng thuật toán/bước; nếu khác ngưỡng, khảo sát biên và thời gian trước khi kết luận.
5. Chỉ cập nhật tài liệu thành “đã đối chiếu” sau khi lưu kết quả thật của FiPy và bảng sai lệch. Nếu dùng solver ẩn, cần khảo sát dt riêng; không kỳ vọng khớp Euler hiện cùng bước.

## Hạn chế và chưa xác minh

- Đã chạy build/test/CLI, WPF smoke và render SVG; trạng thái cuối các lệnh được ghi ở progress. Chưa có đánh giá thủ công toàn bộ GUI, nhiều DPI, nhiều màn hình hoặc phiên Windows khác.
- Chưa benchmark ở giới hạn một triệu ô, 100000 lệnh, file gần 256 MiB hoặc RAM gần giới hạn. Sao chép frame/result làm tăng bộ nhớ ngoài ngân sách số liệu lịch sử.
- Đường bao bậc thang, ánh xạ cạnh gần nhất và nguồn theo tâm ô chưa có nghiên cứu hội tụ riêng trên đa giác xiên. Những quy tắc này là giới hạn mô hình đã ghi rõ, không phải nghiệm chính xác của đa giác gốc.
- Hiệu từng ô dùng tiêu chí tương thích bảo thủ, không hỗ trợ nội suy không gian giữa lưới khác nhau.
- Không lỗ, không nhiều vật liệu, không hệ số phụ thuộc nhiệt, không bức xạ/chuyển pha/mất nhiệt mặt lớn. Không có đối chiếu phần mềm ngoài đã thực thi.
