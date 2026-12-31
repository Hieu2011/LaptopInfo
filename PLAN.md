# Plan dùng laptop bền 10 năm

Tài liệu gốc của repo LaptopInfo: tool quản lý thông số laptop để giữ máy bền 10 năm.
Chốt ngày 13/12/2026.

## 1. Máy và cách dùng

| Mục | Giá trị |
|---|---|
| Máy | ASUS TUF Gaming F16 FX608JMI, BIOS 313 |
| CPU / RAM | Intel Core i7-14650HX / 16 GB |
| GPU | Intel UHD (iGPU) + NVIDIA RTX 5060 Laptop (dGPU) |
| Ổ đĩa | 2 × NVMe 512 GB (WDC SN530, Samsung MZVL8512) |
| Pin | 70 Wh thiết kế |
| OS | Windows 11, cài 06/12/2026 |
| Công cụ | G-Helper (chế độ hiệu năng, GPU Mode, giới hạn sạc); LaptopCare (app trong repo này, xem mục 12) |

Lịch dùng:
- Thứ 2–6, 8h–16h30: làm ở công ty, chỉ dùng màn hình laptop.
- Tối khoảng 20h: ở nhà, làm thêm / coi phim / chơi game, màn rời 4K 60Hz qua Type-C (đi qua card Intel).
- Cắm điện gần như suốt; chỉ dùng pin khi đi chỗ không có điện.

## 2. Mục tiêu

1. Máy dùng bền 10 năm.
2. Mát nhất có thể.
3. Hạn chế bật card NVIDIA.
4. Tiết kiệm bộ nhớ, không để tiến trình chạy nền thừa.

## 3. Cài một lần

- **Pin:** Battery Charge Limit trong G-Helper về 60%.
- **CPU Boost (chốt 15/12):** G-Helper → Fans + Power → Silent chọn **Efficient Enabled** (trước đó máy để Aggressive, chưa từng Disabled); giữ bật ở Balanced. Không tick Apply Power Limits / Apply Fan Curve.
- **Windows Power Mode của Silent (đang thử từ 15/12):** Balanced thay cho Best Power Efficiency để bớt khựng khi có việc nặng đột ngột (vẫn giữ giới hạn công suất + quạt của Silent). Làm việc nhẹ vẫn quanh 50°C → giữ; thường xuyên nóng → quay lại Best Power Efficiency.
- **Chrome:** bật Memory Saver (Settings → Performance).
- **Game:** giới hạn 60 FPS (màn rời chỉ 60Hz).
- **Màn laptop:** G-Helper → Screen chọn 60Hz khi làm việc; chỉ bật 144Hz + OD khi chơi game trên màn laptop.
- **Startup:** chỉ để UniKey, Windows Security, LaptopCare (phần chạy nền) và G-Helper tự chạy. Khi LaptopCare điều khiển máy thì G-Helper tự tắt khỏi danh sách.
- **OneDrive (22/12):** không dùng, đã tắt 3 lịch tự chạy trong Task Scheduler (app vẫn còn cài).
- **Fast Startup (tắt từ 22/12):** Shut down là tắt hẳn. Lần tắt / mở đầu tiên sau khi tắt (18:02 → 20:18) sạch, không còn lỗi 29 / 41 / 6008.
- **Driver NVIDIA (chốt 21/12):** dùng bản ASUS kiểm định **591.91 (32.0.15.9191)**, tải từ trang hỗ trợ ASUS cho FX608JMI (bộ cài lưu ở `D:\Drivers\NVIDIA-ASUS-9191`). Bản 621.47 làm card báo lỗi 43 khi chuyển Eco → Standard. Đã gỡ NVIDIA App (chỉ còn NVDisplay.Container chạy nền). Đã chặn Windows Update tự cài driver (`SearchOrderConfig = 0`, policy `ExcludeWUDriversInQualityUpdate = 1`) → driver mọi thiết bị chỉ nâng tay, lấy từ ASUS / MyASUS, không lấy từ trang NVIDIA.

## 4. Hằng ngày

| Lúc | Cách dùng |
|---|---|
| Mở máy (công ty / nhà) | Bấm nguồn chạy pin → đợi icon G-Helper (hoặc LaptopCare) hiện ở khay hệ thống → rồi mới cắm sạc. |
| Công ty 8h–16h30 | Silent + Eco, màn laptop 60Hz, cắm sạc (code, build thường vẫn để Silent). Nghỉ trưa bấm Win + L, để yên 5 phút (cắm sạc) là máy tự Sleep. |
| Rebuild cả solution / build liên tục thấy chậm | Chuyển Balanced (giữ Eco), xong về Silent. |
| Tan làm, bỏ balo | Shut down hẳn, chờ quạt dừng rồi mới cất. |
| Nhà, làm thêm / coi phim | Silent + Eco, màn rời qua Type-C. Mở nắp, kê cao đuôi máy 2–3 cm. |
| Nhà, chơi game | Chuyển Standard + Balanced rồi mới mở game. |
| Chơi xong | Thoát game và Riot Client, rồi mới chuyển về Eco + Silent. |
| Đi ngủ | Shut down. |

**Nguyên tắc không được phá:** không chuyển GPU Mode khi game, Riot Client hoặc lệnh `nvidia-smi` ghi log còn đang chạy (đã từng làm treo card, phải restart).

**Giới hạn sạc:** firmware ASUS chỉ có ngưỡng ngừng, không giữ giới hạn khi máy tắt hoặc trước lúc G-Helper chạy. Cắm sạc trước rồi mới mở máy sẽ lọt 2–3% mỗi lần (15/12: 61% → 66%). Pin lên quá 70% khi đang cắm điện thì kéo giới hạn sang mức khác rồi về 60% để áp lại.

Khi sắp đi chỗ không có điện: kéo giới hạn sạc lên 100% trước khoảng một tiếng; về thì kéo lại 60%.

## 5. Bộ nhớ

- Chỉ mở Docker Desktop / WSL khi cần, xong thì thoát.
- Tắt extension VS Code không dùng cho repo đang mở.
- Giữ trống ít nhất 15–20% mỗi ổ đĩa.

## 6. Ngưỡng theo dõi

| Thông số | Tốt | Cần xử lý |
|---|---|---|
| Nhiệt CPU khi làm việc nhẹ | 45–55°C | Thường xuyên trên 70°C |
| Nhiệt GPU khi chơi game | Dưới 75°C | Thường xuyên trên 80°C → hạ 1440p / giảm đồ hoạ; trên 85°C → vệ sinh quạt |
| Dung lượng pin so với thiết kế | Trên 80% | Dưới 60% → thay pin; pin phồng → ngưng dùng ngay |
| Giới hạn sạc | 60% | Khác 60% khi đang cắm điện dài ngày |
| Ổ đĩa trống | Trên 20% | Dưới 15% |
| BIOS POST | Khoảng 7,6 giây | Tăng rõ rệt so với mốc |
| Thời gian boot Windows | 23–27 giây | Trên 35 giây lặp lại |
| Lỗi Fast Startup (Kernel-Boot 29) | 0 | Có lại dù chỉ 1 lần (Fast Startup đã tắt → kiểm tra Windows có tự bật lại không) |
| Lỗi đồ hoạ (LiveKernelEvent 1b0) | Chỉ xuất hiện lúc chuyển GPU Mode | Xuất hiện khi không chuyển, hoặc kèm khựng hình |

## 7. Bảo dưỡng định kỳ

- **Mỗi tuần:** Restart một lần để Windows cài xong bản cập nhật.
- **Mỗi tháng:** rút sạc, dùng pin xuống khoảng 30% rồi cắm lại; kiểm pin, SSD và lỗi trong log.
- **Mỗi 6 tháng:** thổi bụi các khe tản nhiệt từ bên ngoài.
- **Mỗi năm:** mở đáy vệ sinh quạt.
- **Từ năm thứ 2–3:** thay keo tản nhiệt khi máy nóng và ồn hơn trước ở cùng tác vụ.

Dự kiến thay trong 10 năm:
- **Pin:** khoảng năm thứ 4–5.
- **Quạt:** khi kêu rè hoặc rung.
- **SSD, RAM:** nâng cấp khi thiếu.

## 8. Vận chuyển và điện

- Balo có ngăn chống sốc, không để sạc đè lên nắp máy.
- Ở nhà cắm qua ổ chống sét lan truyền, dùng sạc gốc.
- Sao lưu source và tài liệu quan trọng ra ngoài máy.

## 9. Số đo mốc (13/12/2026)

| Thông số | Giá trị |
|---|---|
| Pin | 70.933 / 70.002 mWh (101%), 0 chu kỳ |
| BIOS POST | 7,6 giây |
| Boot Windows (Diagnostics-Performance, Id 100) | 23–27,5 giây; hôm nay 26,4 giây |
| Bấm nguồn → desktop dùng được | Khoảng 31–35 giây |
| Fast Startup thất bại (0xC00000D4) | 6 lần / 14 ngày, so với 13 lần thành công |
| Lỗi đồ hoạ 1b0 | Ghi 13 dòng log trong ngày, nhưng phần lớn là báo cáo cũ bị Windows ghi lại (xem dòng 14–21/12) |
| CPU / GPU lúc mở client game, Balanced | 66°C / 52°C |
| dGPU ở Standard, chỉ client game giữ | 4,4 W |
| RAM | Chrome 6,3 GB, VS Code 2,5 GB trên tổng 16 GB |
| Driver | NVIDIA 32.0.16.2147 (mới hơn bản ASUS kiểm định 32.0.15.9191), Intel 32.0.101.7088. 21/12: quay về NVIDIA 32.0.15.9191 |
| Lỗi đồ hoạ 30 ngày tới 22/12 (đếm lại) | Thật sự 10 lần: 9 lần 1b0 + 1 lần 193 (05/12), lần cuối 21/12 10:00, đều ở driver 621.47. Số 40–103 lần / ngày ghi trước đây sai vì đếm cả báo cáo cũ bị ghi lại |
| Lỗi đồ hoạ 1b0, driver 591.91 (21/12) | 0 lỗi mới. 9 dòng log sau khi khởi động lại lúc 10:14 là báo cáo cũ được ghi lại |
| CPU lúc làm việc nhẹ, Silent + Efficient Enabled (15/12) | Khoảng 48°C, quạt 36% / 41% |
| CPU lúc ở client game, Balanced (14/12) | Gần 70°C; GPU 52°C, 5,3 W, P8 |
| Build solution .NET, Silent (15/12) | 92 giây (Aggressive, nghi build nguội) → 9,8 giây (Efficient Enabled) |

## 10. Cách lấy số liệu

| Thông số | Nguồn | Cần admin |
|---|---|---|
| Sức khoẻ pin, chu kỳ | `powercfg /batteryreport /xml` | Không |
| BIOS POST | Registry `HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\Power`, giá trị `FwPOSTTime` | Không |
| Thời gian boot, app làm chậm | Event log `Microsoft-Windows-Diagnostics-Performance/Operational`, Id 100–110 | Có |
| Loại boot, Fast Startup lỗi | System log, `Microsoft-Windows-Kernel-Boot` Id 27 / 29 | Không |
| Tắt máy bất thường | System log, Kernel-Power Id 41 | Không |
| Lỗi đồ hoạ | Application log, `Windows Error Reporting`, LiveKernelEvent | Không |
| Nhiệt / công suất / tải dGPU | `nvidia-smi --query-gpu=timestamp,temperature.gpu,power.draw,utilization.gpu --format=csv -l 5 -f <file>` | Không (chỉ chạy được khi không ở Eco) |
| App đang dùng dGPU | `nvidia-smi` | Không |
| dGPU có thật sự tắt ở Eco | `Get-PnpDevice -Class Display`: RTX 5060 = Unknown là đã ngắt. "GPU Fan" trong G-Helper chỉ là quạt thứ 2, không phải dGPU bật | Không |
| Độ mòn, nhiệt SSD | `Get-PhysicalDisk \| Get-StorageReliabilityCounter` | Có |
| Nhiệt CPU | G-Helper (đọc qua ASUS ACPI) | Có nếu đọc bằng WMI |
| App tự chạy | Registry `...\Explorer\StartupApproved\Run` (02/06 = bật, 03/07 = tắt) | Không |

## 11. Còn chờ kiểm chứng

- Nhiệt GPU thực tế lúc đang trong trận (chưa có log).
- Nhiệt CPU lúc build ở Silent + Efficient Enabled (lúc nhẹ đã có: ~48°C).
- Thời gian build đầu tiên buổi sáng (build nguội) ở Silent + Efficient Enabled: ~10–20 giây → công của Efficient Enabled; ~1,5 phút → do build nguội.
- Nhiệt CPU khi vào trận (G-Helper) kèm log GPU bằng `nvidia-smi`.
- Fast Startup đã tắt: theo dõi thêm 1–2 tuần xem còn tắt máy lỗi không.
- Driver 591.91 (từ 21/12): xem trang Sức khoẻ máy còn lỗi đồ hoạ mới không (tới 22/12: 0); chuyển Eco ↔ Standard còn hiện ⚠ / lỗi 43 không.

## 12. App LaptopCare

- **Cài / cập nhật:** sửa code xong chạy `powershell -ExecutionPolicy Bypass -File app\update.ps1` (build cửa sổ `lite` → phần chạy nền `agent` rồi cài; `host` là phần dùng chung; app vẫn mở được lúc build, build lỗi thì bản đang dùng giữ nguyên). Gỡ: `app\install.ps1 -Uninstall`. App nằm ở `%LocalAppData%\Programs\LaptopCare`, số liệu ở `%LocalAppData%\LaptopCare` (nhật ký giữ 90 ngày).
- **Quyền điều khiển:** mặc định chỉ xem, G-Helper vẫn điều khiển. Bấm "Dùng LaptopCare" ở trang Điều khiển máy thì app thoát G-Helper và tắt tự chạy của nó; bấm "Trả lại G-Helper" để quay về. Không bao giờ để 2 app cùng ghi.
- **Thử 1–2 tuần, giữ G-Helper còn cài.** Ổn hết (phím Fn, sạc 60%, Eco ↔ Standard, sau Sleep) mới tính chuyện gỡ G-Helper.
- **Số W và tiền điện là ước tính** (lệch khoảng 10–15%, chưa gồm màn rời), giá EVN 5 bậc từ 01/11/2026.
- **Quạt (23/12):** thẻ Quạt ở trang Điều khiển máy, chọn riêng từng chế độ: Theo hãng (mặc định), Mát hơn, Tự chỉnh. Khuyên dùng: Silent để Theo hãng, Balanced dùng Mát hơn khi build / chơi game. App chỉ gửi đường quạt 8 điểm qua driver ASUS (cùng lệnh G-Helper dùng), không nạp hay sửa BIOS, không cho thấp hơn mức sàn của BIOS.
- **Canh quạt:** khi dùng quạt không theo hãng, phần chạy nền đo mỗi 15 giây. Từ 75°C mà quạt đứng im 2 lần liền → tự về quạt hãng, khoá phần chỉnh quạt và báo. Tắt phần chạy nền thì quạt cũng về hãng; mở lại app là phần chạy nền tự bật.
- **Cần thử trên máy thật:** quạt có đổi tốc độ khi chọn Mát hơn; đổi Eco ↔ Standard xong quạt còn quay (máy ASUS khác từng kẹt 0 vòng/phút).
