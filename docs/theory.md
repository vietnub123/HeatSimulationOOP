# Cơ sở vật lý và bộ giải

## Fourier và cân bằng năng lượng

Định luật Fourier cho mật độ dòng nhiệt:

$$
\mathbf q=-k\nabla T.
$$

`q` có đơn vị W/m², k là độ dẫn nhiệt W/(m·K). Dấu trừ biểu thị dòng nhiệt từ nóng đến lạnh. Tích phân cân bằng năng lượng trên thể tích V và dùng định lý phân kỳ dẫn đến:

$$
\rho c_p\frac{\partial T}{\partial t}=\nabla\cdot(k\nabla T)+s.
$$

ρ là khối lượng riêng, cp nhiệt dung riêng, s nguồn thể tích W/m³. Khi k không đổi, hệ số khuếch tán nhiệt là:

$$
\alpha=\frac{k}{\rho c_p}\quad[\mathrm{m^2/s}].
$$

Cách tích phân phương trình trên thể tích kiểm soát tương ứng với mô tả CC-FVM của [NIST FiPy](https://pages.nist.gov/fipy/en/3.4.5/numerical/discret.html). Công thức dưới đây là phép rời rạc cụ thể được cài trong HeatSim, dùng Euler hiện.

## Ô và mặt trong

Với bề dày b, mỗi ô hoạt động có:

$$
V_i=\Delta x\Delta y b,\qquad C_i=\rho c_p V_i.
$$

Mặt vuông góc x có diện tích `A=Δy b`, khoảng cách hai tâm `d=Δx`; mặt theo y đổi x/y. Công suất **đi vào** ô i từ ô j:

$$
G_{ij}=\frac{k A_{ij}}{d_{ij}},\qquad Q_{j\to i}=G_{ij}(T_j-T_i).
$$

`HeatSolver.Step` duyệt mỗi `InteriorFace` đúng một lần, cộng Q vào i và trừ cùng Q khỏi j. Nhờ đó tổng công suất nội bộ bằng 0 đến sai số làm tròn; không dựa vào hai lần tính riêng biệt để hy vọng triệt tiêu.

## Ba điều kiện biên

Mỗi mặt ngoài của miền lưới bậc thang có khoảng cách tâm–mặt `δ=Δx/2` hoặc `Δy/2`. **Không dùng khoảng cách đến đường biên đa giác gốc** trong hệ số này. Đa giác gốc chỉ dùng để xác định ô và chọn loại biên.

Biên cách nhiệt:

$$
G_b=0,\qquad Q_b=0.
$$

Biên nhiệt độ cố định Tb tại mặt:

$$
G_b=\frac{k A_b}{\delta},\qquad Q_b=G_b(T_b-T_i).
$$

Không ép nhiệt độ tâm ô biên bằng Tb. Tâm vẫn cách mặt nửa ô. Ô góc nhận riêng đóng góp từ từng mặt ngoài, có thể thuộc hai loại biên khác nhau.

Biên đối lưu với hệ số h và môi trường T∞: có điện trở dẫn từ tâm tới mặt và điện trở đối lưu từ mặt ra môi trường, mắc nối tiếp:

$$
R_{\rm cond}=\frac{\delta}{kA_b},\quad R_{\rm conv}=\frac{1}{hA_b},\quad
G_b=\frac{A_b}{\delta/k+1/h},\quad Q_b=G_b(T_\infty-T_i).
$$

h=0 được xử lý trực tiếp như cách nhiệt. h→∞ tiến tới biên nhiệt độ cố định. Q dương làm nóng ô; Q âm đưa năng lượng ra ngoài. Các công thức được cài qua `IBoundaryCondition.Conductance` và `TargetTemperature`, nên solver không cần phân nhánh theo tên loại biên.

## Nguồn hữu hạn và điều kiện đầu

Đĩa nguồn phải nằm trọn trong đa giác. Tập S gồm các ô hoạt động có tâm cách tâm nguồn không quá R. Nếu S rỗng, từ chối, kể cả nguồn đang tắt để không tạo cấu hình không thể bật về sau.

$$
P_i=\begin{cases}P/|S|,&i\in S\text{ và nguồn bật},\\0,&\text{còn lại}.
\end{cases}
\qquad \sum_i P_i=P.
$$

Ô cuối nhận phần dư `P − (|S|−1)(P/|S|)` để giảm sai số tổng do chia số thực. Đây là phân bố theo tâm ô, không tích phân diện tích giao đĩa–ô; khi di chuyển nguồn qua lưới thô, trường nguồn có thể thay đổi bậc thang. Tổng công suất thực vào tấm vẫn giữ P.

Điều kiện đầu: đồng đều T0; hoặc `T0+A` trong đĩa ban đầu, T0 ngoài đĩa; hoặc dạng sin tại tâm ô. A âm tạo vùng lạnh. Đĩa ban đầu chỉ là hàm nhiệt trên tấm và có thể bị tấm cắt, khác với ràng buộc nguồn gia nhiệt phải nằm trọn miền.

## Bước Euler và ổn định

Mỗi bước đọc toàn bộ nhiệt độ cũ và tạo mảng mới:

$$
T_i^{n+1}=T_i^n+\frac{\Delta t}{C_i}
\left[\sum_jG_{ij}(T_j^n-T_i^n)+\sum_bG_b(T_b^*-T_i^n)+P_i\right].
$$

Tb* là Tb hoặc T∞. Đặt tổng hệ số truyền nhiệt của ô i là:

$$
S_i=\sum_jG_{ij}+\sum_bG_b.
$$

Để hệ số của nhiệt độ cũ không âm, một điều kiện đủ cho tính đơn điệu và ổn định của Euler hiện là:

$$
\Delta t\le\Delta t_{\rm lim}=\min_{i:S_i>0}\frac{C_i}{S_i}.
$$

Nguồn được đặt độc lập nhiệt độ, không thêm vào Si. Ô cách nhiệt không có mặt truyền nhiệt không đặt hạn chế; trong lưới kết nối thông thường vẫn có mặt trong. Công thức ô trong quen thuộc chỉ là trường hợp riêng, không đủ cho ô góc có biên cố định. Ví dụ ô góc chữ nhật có hai hệ số biên `2kA/d` và hai mặt trong `kA/d`, tổng lớn hơn ô trong.

Chế độ tự động dùng `dt=SafetyFactor×dt_lim`, hệ số thuộc (0,1], mặc định 0.8. Nhập tay bị từ chối nếu vượt giới hạn. Tất cả giá trị mới phải hữu hạn trước khi trả `TemperatureGrid`; lỗi không trả mảng đang tính dở. `SimulationRun` chỉ gán lưới, thời gian, nguồn, con trỏ lệnh sau khi solver thành công.

## Mốc thời gian và thống kê

Một bước thực tế dừng tại mốc gần nhất trong: `time+dt`, lệnh kế tiếp, `nextSnapshot×interval`, kết thúc, hoặc mốc tái tạo kết quả. Không chờ vượt sự kiện rồi mới áp dụng. Thời gian được gán trực tiếp bằng mốc đã chọn. Sai số cộng số thực có thể tạo một bước cuối rất nhỏ; đây không phải bước vượt thời gian kết thúc.

Lệnh tại thời gian hiện tại được áp dụng trước bước; lệnh tại đầu cuối vừa chạm được ghi vào trạng thái nguồn, ảnh hưởng nhiệt bắt đầu từ bước sau. Các lệnh trùng thời điểm giữ thứ tự nhập; thao tác thêm sau các lệnh có cùng thời điểm nên thắng nếu sửa cùng thuộc tính. Tại t=0, snapshot đầu thể hiện cấu hình trước khi thực thi lệnh t=0.

Nhiệt độ trung bình theo thể tích:

$$
\overline T=\frac{\sum_i V_iT_i}{\sum_iV_i}.
$$

Các ô trong bản này bằng thể tích, nên `Average()` đúng bằng trung bình trọng số. Năng lượng hiển thị là biến thiên so cấu hình đầu, không phải năng lượng tuyệt đối tham chiếu Kelvin:

$$
\Delta E(t)=\sum_i C_i[T_i(t)-T_i(0)].
$$

Tấm cách nhiệt, nguồn tắt cần ΔE≈0; nguồn bật công suất P trong τ giây cần ΔE≈Pτ. Điểm đo lấy nhiệt độ tâm ô chứa tọa độ điểm, không nội suy không gian. So sánh lịch sử dùng nội suy tuyến tính giữa hai trường snapshot tại cùng t; không ngoại suy.

## Ba nguồn sai số khác nhau

1. **Thời gian:** Euler hiện bậc một, O(dt) khi giữ lưới. Báo cáo time so với nghiệm hệ bán rời rạc chính xác để tránh sai số lưới che lấp.
2. **Lưới:** sai phân mặt trong có sai số O(dx²+dy²) trên chữ nhật đều, biên trùng lưới, nghiệm trơn. So giá trị tại tâm, không so trung bình tích phân ô.
3. **Đường bao:** đa giác xiên/lõm được xấp xỉ bậc thang, làm thay đổi diện tích, độ dài cạnh, pháp tuyến và ánh xạ biên. Không suy ra hội tụ bậc hai trên mọi đa giác từ bảng chữ nhật. Nguồn chọn theo tâm cũng thêm sai số rời rạc không gian.

Độ ổn định chỉ ngăn mất ổn định, không bảo đảm đủ chính xác. Cần nghiên cứu độ mịn và bước thời gian cho từng bài mới.
