// Trang Báo cáo tiền điện. Author: Nguyễn Trung Hiếu
using LaptopCare.Lite.Ui;
using LaptopCare.Services;
using static LaptopCare.Lite.Ui.Fmt;
using static LaptopCare.Lite.Ui.Kit;

namespace LaptopCare.Lite.Pages;

internal sealed class ReportsPage : Page
{
    private const int SHORT = 10;
    private readonly Rpc<ReportInfo> _objData;
    private readonly HoverState _objHover = new();
    private int _intDays = 30;
    private bool _boolAll;
    private string? _strError;

    public ReportsPage(Api objApi, Canvas objCanvas) : base(objApi, objCanvas) => _objData = Every(0, () => Api.Report.GetReport(_intDays));

    public override El Build()
    {
        if (_objData.Data is not { } r) return _objData.Error is string s ? Error(s) : Loading("Báo cáo tiền điện");
        var objPick = new Seg("days", _intDays, [(7, "7 ngày"), (30, "30 ngày"), (90, "90 ngày")], v => { _intDays = v; _objHover.Index = -1; _objData.Restart(); });

        return Cols(20,
            PageHead("Báo cáo tiền điện", "Số W là ước tính, lệch khoảng 10–15%, chưa gồm màn hình rời. Số liệu giữ 90 ngày", objPick),
            _strError != null ? Notice(Level.Critical, _strError) : null,
            r.AgentRunning ? null : Notice(Level.Warning, "Phần chạy nền chưa bật nên đang không ghi thêm số liệu."),
            new Grid(4, 16, [
                Tile("Tiền điện ở nhà", Money(r.HomeCost), $"Công ty {Money(r.WorkCost)} · tổng {Money(r.Cost)}", 0, 23),
                Tile("Điện đã dùng", Num(r.Kwh, 2) + " kWh", $"{Money(r.PricePerKwh)} mỗi kWh, đã gồm VAT {r.VatNow}%", 0, 23),
                Tile("Trung bình mỗi ngày", Money(r.AvgCostPerDay), $"Cả nhà và công ty, {r.Days.Count} ngày có mở máy", 0, 23),
                Tile("Thời gian dùng máy", Num(r.Hours, 1) + " giờ", $"Card rời chạy {Num(r.Days.Sum(d => d.DgpuHours), 1)} giờ", 0, 23)]) { MinCol = 210 },
            Card(Head("Tiền điện theo ngày", "Công ty là Thứ 2–6, 8h–16h30, trừ lễ 1/1, 30/4, 1/5, 2/9. Ngày nghỉ phép và Tết vẫn tính là công ty"),
                r.Days.Count == 0 ? new Pad(new Txt("Chưa có số liệu. App bắt đầu ghi từ lúc phần chạy nền được bật.", 13.5, 400, Theme.DIM) { Align = Align.Center }, 0, 60)
                    : new Chart("cost", _objHover, r.Days.Select(d => Day(d.Date)).ToArray(),
                        [new Series("Ở nhà", Theme.BLUE, r.Days.Select(d => (double?)d.HomeCost).ToArray()), new Series("Công ty", Theme.ORANGE, r.Days.Select(d => (double?)d.WorkCost).ToArray())], d => Money(d))
                    { Bars = true, Height = 250, AxisWidth = 66, Titles = r.Days.Select(d => $"{Day(d.Date, true)} · {Money(d.Cost)}").ToArray() }),
            new Grid(3, 16, [
                Card(Head("Chi tiết từng ngày"),
                    Table([.8, -1, -.9, -.8, -1, -1, -1, -.9, -.9], ["Ngày", "Dùng máy", "Chạy pin", "kWh", "Ở nhà", "Công ty", "W TB", "CPU max", "GPU max"],
                        r.Days.AsEnumerable().Reverse().Take(_boolAll ? int.MaxValue : SHORT).Select(d => new El[]
                        {
                            T(Day(d.Date), 13), Right(Num(d.Hours, 1) + " h", null, 13), Right(Num(d.BatteryHours, 1) + " h", null, 13), Right(Num(d.Kwh, 2), null, 13), Right(Money(d.HomeCost), null, 13), Right(Money(d.WorkCost), null, 13),
                            Right(Num(d.AvgW) + " W", null, 13), Right(d.MaxCpuC == null ? "—" : $"{d.MaxCpuC}°C", null, 13), Right(d.MaxGpuC == null ? "—" : $"{d.MaxGpuC}°C", null, 13)
                        })),
                    r.Days.Count > SHORT ? new Row(0, [new Btn("all", _boolAll ? "Thu gọn" : $"Xem cả {r.Days.Count} ngày", () => { _boolAll = !_boolAll; Changed(); }, Kind.Ghost, 0, true)]) : null).Span(2),
                Card(Head("Giá điện EVN", $"Giá sinh hoạt áp dụng từ {r.TariffFrom}, chưa VAT. Chọn bậc cao nhất nhà mình hay chạm tới trong tháng"),
                    new Drop("tier", r.Tier, r.Tariffs.Select(t => (t.Tier, $"Bậc {t.Tier}: {t.Range}, {Num(t.Price)} đ")).ToArray(), v => SetTariff(v, r.Vat)),
                    Cols(6, T("Thuế VAT", 14, 500), new Seg("vat", r.Vat, [(0, "Tự động"), (8, "8%"), (10, "10%")], v => SetTariff(r.Tier, v)),
                        Note(r.Vat == 0 ? "Tự động: tới 31/12/2026 là 8%, sau đó 10%" : $"Đang tính mọi ngày theo {r.Vat}%")))]) { MinCol = 220 });
    }

    private async void SetTariff(int intTier, int intVat)
    {
        ReportInfo? r = null;
        _strError = await TryRun(() => { PowerReportService.SetTariff(intTier, intVat); r = Api.Report.GetReport(_intDays); });
        if (r != null) _objData.Override(r); else Changed();
    }
}
