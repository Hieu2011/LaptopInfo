// Trang Tổng quan. Author: Nguyễn Trung Hiếu
using LaptopCare.Lite.Ui;
using LaptopCare.Services;
using static LaptopCare.Lite.Ui.Fmt;
using static LaptopCare.Lite.Ui.Kit;

namespace LaptopCare.Lite.Pages;

internal sealed class OverviewPage : Page
{
    private readonly Rpc<OverviewInfo> _objData;

    public OverviewPage(Api objApi, Canvas objCanvas) : base(objApi, objCanvas) => _objData = Every(5000, _ => Api.GetOverviewAsync());

    // Cảnh báo theo thói quen trong PLAN.md
    private static List<(Level Level, string Title, string Detail)> Alerts(OverviewInfo o)
    {
        var lst = new List<(Level, string, string)>();
        bool boolGaming = o.GamesRunning.Count > 0;
        Level lvCharge = Levels.Charge(o.Battery.Percent, o.GHelper.ChargeLimit, o.Battery.PowerOnline);
        if (lvCharge is Level.Warning or Level.Critical)
            lst.Add((lvCharge, $"Pin {Num(o.Battery.Percent)}% vượt giới hạn sạc", "Kéo giới hạn sạc sang mức khác rồi về 60% để áp lại. Lần sau mở máy rồi mới cắm sạc."));
        if (o.GHelper.ChargeLimit is int intLimit and not 60 && o.Battery.PowerOnline)
            lst.Add((Level.Warning, $"Giới hạn sạc đang {intLimit}%", "Đang cắm điện dài ngày thì nên để 60%."));
        if (o.Gpu.DgpuActive && !boolGaming)
            lst.Add((Level.Warning, "Card NVIDIA đang bật mà không có game", "Chuyển về Eco + Silent (nhớ thoát hẳn Riot Client trước)."));
        if (Levels.CpuTemp(o.Sensors.CpuTempC, boolGaming) == Level.Critical)
            lst.Add((Level.Critical, $"CPU {o.Sensors.CpuTempC}°C", boolGaming ? "Đang chơi game: kê cao đuôi máy, giới hạn 60 FPS." : "Làm việc nhẹ mà trên 70°C: kiểm tra app nặng, về Silent."));
        foreach (DiskState d in o.Disks)
            if (Levels.DiskFree(d.FreePercent) is var lv and not Level.Good)
                lst.Add((lv, $"Ổ {d.Name} chỉ còn {Num(d.FreePercent)}% trống", "Giữ trống ít nhất 15–20% mỗi ổ."));
        return lst;
    }

    public override El Build()
    {
        if (_objData.Data is not { } o) return _objData.Error is string s ? Error(s) : Loading("Tổng quan");
        bool boolGaming = o.GamesRunning.Count > 0, boolGpu = o.Gpu.DgpuActive && o.Sensors.GpuTempC != null;
        BatteryLive b = o.Battery;
        Level lvCharge = Levels.Charge(b.Percent, o.GHelper.ChargeLimit, b.PowerOnline), lvRam = Levels.Ram(o.Memory.UsedPercent);
        El FanLine(int? intRpm, string strRight) => Rows(5, new Ico(Glyph.FAN, 14, Theme.DIM), Dim($"{Num(intRpm)} RPM").Flex(), Dim(strRight));

        var arrAlert = Alerts(o);
        El objAlert = arrAlert.Count == 0
            ? new Pad(Rows(12, Badge.Of(Level.Good, "Mọi thứ ổn"), Dim("Không có gì lệch so với plan.", 13.5).Flex()), 16, 20) { Line = Theme.INPUT, Dash = true, Radius = 8 }
            : new Col(8, arrAlert.Select(a => new Pad(new Row(12, [Badge.Of(a.Level), Cols(2, new Txt(a.Title, 14, 600) { Wrap = true }, Note(a.Detail)).Flex()]) { AlignTop = true }, 12, 10) { Line = Theme.BORDER, Radius = 8 }));

        return Cols(20,
            PageHead("Tổng quan", $"Cập nhật {o.Time} · mỗi 5 giây khi cửa sổ đang mở", new Btn("refresh", "Làm mới", () => _objData.Refresh(), Kind.Outline, Glyph.REFRESH)),
            Cells(3,
                Stat(Glyph.CPU, "Nhiệt CPU", Num(o.Sensors.CpuTempC), "°C", Levels.CpuTemp(o.Sensors.CpuTempC, boolGaming), null,
                    FanLine(o.Sensors.CpuFanRpm, $"Tải {Num(o.CpuLoadPercent)}%"), Note(boolGaming ? "Ngưỡng khi chơi game: dưới 80°C" : "Ngưỡng làm việc nhẹ: 45–55°C")),
                Stat(Glyph.GPU, "Nhiệt GPU (NVIDIA)", boolGpu ? Num(o.Sensors.GpuTempC) : o.Gpu.DgpuActive ? "Nghỉ" : "Tắt", boolGpu ? "°C" : null,
                    boolGpu ? Levels.GpuTemp(o.Sensors.GpuTempC) : Level.Good, boolGpu ? null : o.Gpu.DgpuActive ? "Đang ngủ" : "Eco",
                    FanLine(o.Sensors.GpuFanRpm, $"iGPU Intel {Num(o.Power.IgpuW, 1)} W"),
                    Note(boolGpu ? "Ngưỡng: dưới 75°C tốt, trên 85°C nóng" : o.Gpu.DgpuActive ? "Không app nào dùng card, app không đọc để khỏi đánh thức" : "Card đang tắt (Eco), không đọc để khỏi đánh thức card")),
                Stat(Glyph.BOLT, "Công suất CPU", Num(o.Power.CpuPackageW, 1), "W", o.Power.CpuPackageW == null ? Level.Unknown : Level.Good, o.Power.CpuPackageW == null ? null : "Đo trực tiếp",
                    Between(Dim($"Nhân CPU {Num(o.Power.CpuCoresW, 1)} W"), Dim(b.ChargeW > 0 ? $"Sạc vào pin {Num(b.ChargeW, 1)} W" : b.DischargeW > 0 ? $"Cả máy {Num(b.DischargeW, 1)} W" : b.PowerOnline ? "Pin đang giữ, không sạc" : "—")),
                    Note("Bộ đếm Intel RAPL của Windows · W cả máy xem ở trang Nhiệt & điện")),
                Stat(b.PowerOnline ? Glyph.CHARGING : Glyph.BATTERY, "Pin", Num(b.Percent), "%", lvCharge, lvCharge == Level.Good ? "Đúng giới hạn" : null,
                    new Meter(b.Percent ?? 0, lvCharge), Note($"{(b.PowerOnline ? "Đang cắm điện" : "Đang chạy pin")} · giới hạn {o.GHelper.ChargeLimit?.ToString() ?? "—"}% · khoẻ {Num(b.HealthPercent, 1)}%")),
                Stat(Glyph.RAM, "RAM", Num(o.Memory.UsedGB, 1), $"/ {Num(o.Memory.TotalGB, 1)} GB", lvRam, null, new Meter(o.Memory.UsedPercent, lvRam), Note($"Đang dùng {Num(o.Memory.UsedPercent)}%")),
                Stat(Glyph.LAPTOP, "Chế độ máy", o.Gpu.DgpuActive ? "Standard" : "Eco", null, o.Gpu.DgpuActive && !boolGaming ? Level.Warning : Level.Good,
                    o.Gpu.DgpuActive ? boolGaming ? "Đang chơi" : "NVIDIA bật" : "NVIDIA tắt",
                    Note($"Chế độ {o.GHelper.PerformanceMode ?? "—"} · GPU Mode {o.GHelper.GpuModeSetting ?? "—"}"), boolGaming ? Dim("Game: " + string.Join(", ", o.GamesRunning)) : null)),
            new Grid(5, 16, [
                Card(Head("Cần để ý", "Đối chiếu thói quen và ngưỡng trong PLAN.md"), objAlert).Span(3),
                Card([Head("Ổ đĩa", "Giữ trống trên 20%", Glyph.DISK), .. o.Disks.Select(d => Cols(6,
                    Between(Rows(6, T(d.Name, 14, 600), Dim(d.Label ?? "", 13).Flex()), Dim($"trống {Num(d.FreeGB)} / {Num(d.TotalGB)} GB", 13)),
                    new Meter(100 - d.FreePercent, Levels.DiskFree(d.FreePercent))))]).Span(2)]) { MinCol = 160 });
    }
}
