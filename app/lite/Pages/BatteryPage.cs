// Trang Pin: độ khoẻ, lịch sử, checklist giữ pin bền. Author: Nguyễn Trung Hiếu
using System.Globalization;
using LaptopCare.Lite.Ui;
using LaptopCare.Services;
using static LaptopCare.Lite.Ui.Fmt;
using static LaptopCare.Lite.Ui.Kit;

namespace LaptopCare.Lite.Pages;

internal sealed class BatteryPage : Page
{
    private enum State { Done, Todo, Alert }
    private const int DRAIN_DAYS = 31, SHORT = 10;
    private readonly Rpc<BatteryInfo> _objData;
    private readonly Rpc<CareInfo> _objCare;
    private readonly HoverState _objHover = new();
    private bool _boolAll, _boolBusy;
    private string? _strError;

    public BatteryPage(Api objApi, Canvas objCanvas) : base(objApi, objCanvas)
    {
        _objData = Every(15_000, b => Api.Battery.GetInfoAsync(b));
        _objCare = Every(30_000, _ => Api.GetCareAsync());
    }

    public override El Build()
    {
        if (_objData.Data is not { } b) return _objData.Error is string s ? Error(s) : Loading("Pin");
        BatteryLive o = b.Live;
        double? dblHealth = o.HealthPercent;
        List<BatteryHistoryPoint> lst = b.Report?.History ?? [];
        // Đang sạc: W vào pin · chạy pin: W cả máy đang kéo
        (string strFlow, string strHint) = o.ChargeW > 0 ? ($"Sạc {Num(o.ChargeW, 1)} W", "Cắm điện · công suất sạc vào pin")
            : o.DischargeW > 0 ? ($"Xả {Num(o.DischargeW, 1)} W", "Chạy pin · tổng điện cả máy đang dùng")
            : o.PowerOnline ? ("Đang giữ", "Cắm điện · pin chạm giới hạn, không sạc (0 W)") : ("Chạy pin", "Đang chạy pin");
        Level lv = Levels.BatteryHealth(dblHealth);

        return Cols(20,
            PageHead("Pin", $"Báo cáo Windows lúc {b.Report?.GeneratedAt ?? "—"} · thay pin khi độ khoẻ dưới 60%", new Btn("refresh", _objData.Loading ? "Đang đọc…" : "Đọc lại báo cáo", () => _objData.Refresh(true), Kind.Outline, Glyph.REFRESH)),
            new Grid(3, 16, [
                Card(Dim("Độ khoẻ pin", 13.5), Rows(12, new Value(Num(dblHealth, 1), "%", 44), Badge.Of(lv)), new Meter(Math.Min(100, dblHealth ?? 0), lv, 8),
                    new Grid(2, 8, [Cols(2, Dim("Độ chai"), T(Num(dblHealth == null ? null : Math.Max(0, 100 - dblHealth.Value), 1) + "%", 14, 600)), Cols(2, Dim("Dự kiến thay"), new Txt(b.ReplaceEstimate ?? "—", 14, 600) { Wrap = true })]) { MinCol = 60 },
                    Note("Pin mới hay nhỉnh hơn 100% thiết kế; PLAN dự kiến thay khoảng năm thứ 4–5.")),
                new Grid(2, 16, [
                    Tile("Mức pin hiện tại", Num(o.Percent) + "%", Num(o.RemainingMWh) + " mWh", Glyph.BATTERY),
                    Tile("Công suất sạc / xả", strFlow, strHint, Glyph.BOLT),
                    Tile("Dung lượng đầy / thiết kế", $"{Num((o.FullMWh ?? 0) / 1000.0, 1)} / {Num((o.DesignMWh ?? 0) / 1000.0, 1)} Wh", null, Glyph.GAUGE),
                    Tile("Chu kỳ sạc", Num(o.CycleCount), "Pin Li-ion thường bền 500–1000 chu kỳ", Glyph.REFRESH)]) { MinCol = 180 }.Span(2)]),
            Card(Head("Độ khoẻ theo thời gian", "% dung lượng đầy so với thiết kế · vạch vàng 80% (chú ý), vạch đỏ 60% (thay pin)"),
                lst.Count < 2 ? Dim("Chưa đủ dữ liệu lịch sử.", 13.5) : HealthChart(lst)),
            new Grid(5, 16, [
                Card(Head("Lịch sử theo ngày", "Giờ dùng cắm điện / chạy pin mỗi kỳ (Windows ghi)", Glyph.HISTORY),
                    Table([1, -1.2, -1, -.9, -1.1, -1.1], ["Từ ngày", "Đầy (mWh)", "Khoẻ", "Chu kỳ", "Cắm điện", "Chạy pin"],
                        lst.AsEnumerable().Reverse().Take(_boolAll ? int.MaxValue : SHORT).Select(p => new El[] { T(Day(p.Date), 13.5), Right(Num(p.FullMWh)), Right(Num(p.HealthPercent, 1) + "%"), Right(p.CycleCount.ToString()), Right(Num(p.AcHours, 1) + " h"), Right(Num(p.DcHours, 1) + " h") })),
                    lst.Count > SHORT ? new Row(0, [new Btn("all", _boolAll ? "Thu gọn" : $"Xem cả {lst.Count} kỳ", () => { _boolAll = !_boolAll; Changed(); }, Kind.Ghost, 0, true)]) : null).Span(3),
                CareCard().Span(2)]) { MinCol = 160 });
    }

    private Chart HealthChart(List<BatteryHistoryPoint> lst)
    {
        double dblMin = Math.Floor(Math.Min(55, lst.Min(p => p.HealthPercent))), dblMax = Math.Ceiling(Math.Max(105, lst.Max(p => p.HealthPercent)));
        return new Chart("health", _objHover, lst.Select(p => Day(p.Date)).ToArray(), [new Series("Độ khoẻ", Theme.BLUE, lst.Select(p => (double?)p.HealthPercent).ToArray())], d => Num(d, 1) + "%")
        {
            Min = dblMin, Max = dblMax, Ticks = Enumerable.Range(0, 20).Select(i => i * 10.0).Where(d => d >= dblMin && d <= dblMax).ToArray(), FormatY = d => Num(d) + "%",
            Refs = [(80, Theme.WARNING), (60, Theme.CRITICAL)], Dots = lst.Count <= 60, Height = 250, Titles = lst.Select(p => Day(p.Date, true)).ToArray()
        };
    }

    // ---- Checklist ----

    private static int? DaysAgo(string? s) => DateTime.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime dt) ? (int)(DateTime.Today - dt).TotalDays : null;

    private static (string Id, string Title, string Detail, State State, bool Manual)[] Items(CareInfo c)
    {
        bool boolLeak = c.PowerOnline && c.Percent > (c.ChargeLimit ?? 60) + 2;
        string? strPlug = c.Done.GetValueOrDefault("plugAfterBoot"), strDrain = c.Done.GetValueOrDefault(Api.CARE_DRAIN), strTravel = c.Done.GetValueOrDefault("travel100");
        int? intAgo = DaysAgo(strDrain);
        return
        [
            ("limit60", "Giới hạn sạc 60%", c.ChargeLimit == null ? "Không đọc được giới hạn sạc" : $"Đang để {c.ChargeLimit}%", c.ChargeLimit == 60 ? State.Done : State.Alert, false),
            ("noLeak", "Không lọt sạc quá giới hạn",
                !c.PowerOnline ? "Đang chạy pin" : boolLeak ? $"Pin {Num(c.Percent)}% > giới hạn → kéo giới hạn sang mức khác rồi về 60%" : $"Pin {Num(c.Percent)}%, đúng giới hạn",
                boolLeak ? c.Percent > 70 ? State.Alert : State.Todo : State.Done, false),
            ("plugAfterBoot", "Mở máy rồi mới cắm sạc", strPlug != null ? $"Tick lần cuối {Day(strPlug, true)}" : "Windows không ghi được → anh tự tick", strPlug != null ? State.Done : State.Todo, true),
            (Api.CARE_DRAIN, "Mỗi tháng xả xuống ~30%",
                intAgo == null ? "Chưa thấy lần nào" + (c.RecentMinPercent == null ? "" : $" · 7 ngày qua thấp nhất {Num(c.RecentMinPercent)}%")
                    : intAgo > DRAIN_DAYS ? $"Lần cuối {Day(strDrain, true)} ({intAgo} ngày) → đến hạn xả" : $"Lần cuối {Day(strDrain, true)} · còn {DRAIN_DAYS - intAgo} ngày",
                intAgo <= DRAIN_DAYS ? State.Done : State.Todo, true),
            ("travel100", "Đi xa: sạc 100% trước ~1 tiếng, về kéo lại 60%", strTravel != null ? $"Lần cuối {Day(strTravel, true)}" : "Chỉ khi cần mang máy đi xa", strTravel != null ? State.Done : State.Todo, true)
        ];
    }

    private Pad CareCard()
    {
        if (_objCare.Data is not { } c) return Card(Head("Giữ pin bền (theo PLAN)", _objCare.Error ?? "Đang tải…", Glyph.CHECKLIST), new Space(200));
        var arr = Items(c);
        return Card(
            Head("Giữ pin bền (theo PLAN)", _strError != null ? "Lỗi lưu: " + _strError : $"Đạt {arr.Count(i => i.State == State.Done)}/{arr.Length} · mục \"Tự động\" app tự dò, còn lại anh bấm để tick", Glyph.CHECKLIST),
            new Col(2, arr.Select(i => new Pad(new Row(12, [
                i.State switch { State.Done => new Ico(Glyph.OK, 18, Theme.GOOD), State.Alert => new Ico(Glyph.WARN, 18, Theme.CRITICAL), _ => new Ring() },
                Cols(1, new Txt(i.Title, 14, 600) { Wrap = true }, Note(i.Detail)).Flex(),
                new Badge(i.Manual ? "Tự tick" : "Tự động", Theme.DIM)]) { AlignTop = true }, 8, 8)
            { Id = "care:" + i.Id, HoverFill = true, Radius = 8, Enabled = !_boolBusy, Click = i.Manual ? () => Tick(i.Id, i.State != State.Done) : null })));
    }

    private async void Tick(string strId, bool boolDone)
    {
        _boolBusy = true;
        CareInfo? c = null;
        _strError = await TryRun(async () => c = await Api.SetCareAsync(strId, boolDone));
        _boolBusy = false;
        if (c != null) _objCare.Override(c); else Changed();
    }

    private sealed class Ring : El
    {
        public override int Natural(int intMax) => Theme.S(20);
        public override void Layout(int w) { W = w; H = Theme.S(20); }
        public override void Paint(Painter p) => p.Stroke(new Rectangle(Box.X + Theme.S(1), Box.Y + Theme.S(1), Theme.S(18), Theme.S(18)), Theme.S(9), Theme.DIM, 1.3f);
    }
}
