// Trang Nhiệt & điện: số đang đo, biểu đồ 3 phút và hôm nay. Author: Nguyễn Trung Hiếu
using LaptopCare.Lite.Ui;
using LaptopCare.Services;
using static LaptopCare.Lite.Ui.Fmt;
using static LaptopCare.Lite.Ui.Kit;

namespace LaptopCare.Lite.Pages;

internal sealed class RealtimePage : Page
{
    private const int LIVE_POINTS = 90; // 3 phút
    private readonly Rpc<LivePoint> _objLive;
    private readonly Rpc<TodayInfo> _objToday;
    private readonly Rpc<AppsAt> _objApps;
    private readonly List<LivePoint> _lstLive = [];
    private readonly HoverState[] _arrHover = [new(), new(), new(), new()];
    private string _strPicked = "";

    public RealtimePage(Api objApi, Canvas objCanvas) : base(objApi, objCanvas)
    {
        _objLive = Every(2000, () => Api.Report.GetLive());
        _objLive.Got = p =>
        {
            if (_lstLive.Count >= LIVE_POINTS) _lstLive.RemoveAt(0);
            _lstLive.Add(p);
        };
        _objToday = Every(60_000, () => Api.Report.GetToday());
        _objApps = Every(60_000, () => { string s = PickedTime; return Api.Apps.GetAt(s.Length < 5 ? 0 : int.Parse(s[..2]) * 60 + int.Parse(s[3..5]), 5); });
        _objToday.Got = _ => { if (_strPicked.Length == 0) _objApps.Restart(); }; // lần đầu có mốc mới nhất
    }

    private string PickedTime => _strPicked.Length > 0 ? _strPicked : _objToday.Data?.Points.LastOrDefault(d => d.WallW != null)?.Time ?? "";
    private static string GpuText(string s) => s switch { "off" => "Đã ngắt (Eco)", "sleep" => "Đang ngủ", _ => "Đang chạy" };

    public override El Build()
    {
        if (_objLive.Data is not { } p) return _objLive.Error is string s ? Error(s) : Loading("Nhiệt & điện");
        TodayInfo? t = _objToday.Data;
        List<DayPoint> lstDay = t?.Points ?? [];
        bool boolDay = lstDay.Count > 1;
        El Empty() => new Pad(new Txt("Chưa đủ số liệu hôm nay. Chờ khoảng 10 phút.", 13.5, 400, Theme.DIM) { Align = Align.Center }, 0, 80);
        void Pick(int i) { if (lstDay[i].WallW == null) return; _strPicked = lstDay[i].Time; _objApps.Restart(); Changed(); }

        return Cols(20,
            PageHead("Nhiệt & điện", "Số W là ước tính, lệch khoảng 10–15%, chưa gồm màn hình rời"),
            t is { AgentRunning: false } ? Notice(Level.Warning, "Phần chạy nền chưa bật nên không ghi được số liệu cả ngày.") : null,
            new Grid(4, 16, [
                Stat(Glyph.BOLT, p.Ac ? "Từ ổ cắm" : "Từ pin", Num(p.Ac ? p.WallW : p.DischargeW), "W", Level.Good, p.Ac ? "Cắm điện" : "Chạy pin",
                    Note($"CPU {Num(p.CpuW)} · GPU {Num(p.GpuW ?? 0)} · còn lại {Num(p.RestW)}{(p.ChargeW > 0 ? $" · sạc pin {Num(p.ChargeW)}" : "")} W")),
                Stat(Glyph.CPU, "CPU", Num(p.CpuC), "°C", Levels.CpuTemp(p.CpuC, p.Dgpu == "on"), null, Note($"Tải {Num(p.CpuLoad)}% · {Num(p.CpuW, 1)} W")),
                Stat(Glyph.GPU, "Card rời", Num(p.GpuC), p.GpuC == null ? null : "°C", p.GpuC == null ? Level.Good : Levels.GpuTemp(p.GpuC), p.GpuC == null ? GpuText(p.Dgpu) : null,
                    Note(GpuText(p.Dgpu) + (p.GpuW == null ? "" : $" · {Num(p.GpuW, 1)} W"))),
                Stat(Glyph.MONEY, "Điện hôm nay", Num(t?.Cost), "đ", Level.Good, Num(t?.Hours, 1) + " giờ",
                    Note($"{Num(t?.Kwh, 2)} kWh{(t == null ? "" : $" · ở nhà {Money(t.Cost - t.WorkCost)}")}{(t is { RestLearned: false } ? " · chạy pin vài phút để app đo chuẩn hơn" : "")}"))]) { MinCol = 225 },
            new Grid(2, 16, [
                Card(Head("Công suất 3 phút gần nhất", "Cập nhật mỗi 2 giây khi mở trang này"), Power(0, _lstLive.Select(d => d.Time), _lstLive.Select(d => (double?)d.WallW), true, null)),
                Card(Head("Nhiệt CPU và card rời 3 phút gần nhất", "Làm việc nên dưới 70°C, chơi game dưới 90°C"), Temp(1, _lstLive.Select(d => d.Time), _lstLive.Select(d => (double?)d.CpuC), _lstLive.Select(d => (double?)d.GpuC), null)),
                Card(Head("Công suất hôm nay", "Trung bình mỗi 5 phút · khoảng trống là lúc máy tắt hoặc ngủ"), boolDay ? Power(2, lstDay.Select(d => d.Time), lstDay.Select(d => d.WallW), false, Pick) : Empty()),
                Card(Head("Nhiệt CPU và card rời hôm nay", "Trung bình mỗi 5 phút"), boolDay ? Temp(3, lstDay.Select(d => d.Time), lstDay.Select(d => d.CpuC), lstDay.Select(d => d.GpuC), Pick) : Empty())]) { MinCol = 380 },
            boolDay ? AppsCard(lstDay) : null,
            t == null ? null : Note($"Tiền hôm nay {Money(t.Cost)} tính theo bậc giá chọn ở trang Báo cáo tiền điện."));
    }

    private Chart Power(int i, IEnumerable<string> arrTime, IEnumerable<double?> arrValue, bool boolLive, Action<int>? fnPick) =>
        new("chart:" + i, _arrHover[i], arrTime.ToArray(), [new Series("Điện từ ổ cắm", Theme.BLUE, arrValue.ToArray(), true)], d => Num(d) + " W") { Connect = boolLive, Pick = fnPick };

    private Chart Temp(int i, IEnumerable<string> arrTime, IEnumerable<double?> arrCpu, IEnumerable<double?> arrGpu, Action<int>? fnPick)
    {
        double?[] arr = arrGpu.ToArray();
        var lst = new List<Series> { new("CPU", Theme.ORANGE, arrCpu.ToArray()) };
        if (arr.Any(d => d != null)) lst.Add(new Series("Card rời", Theme.GREEN, arr)); // card ngủ cả buổi → chỉ còn 1 đường
        return new Chart("chart:" + i, _arrHover[i], arrTime.ToArray(), lst.ToArray(), d => Num(d) + "°C") { Min = 20, Max = 100, Ticks = [20, 40, 60, 80, 100], FormatY = d => Num(d) + "°", Pick = fnPick };
    }

    // App ăn máy tại 1 mốc trong biểu đồ hôm nay
    private Pad AppsCard(List<DayPoint> lstDay)
    {
        AppsAt? r = _objApps.Data;
        string[] arrTime = lstDay.Where(d => d.WallW != null).Select(d => d.Time).ToArray();
        void Open(Point p)
        {
            int i = NativeMenu.ShowGroups(p, arrTime.Select((s, n) => (s, n)).GroupBy(a => a.s[..2]).Select(g => (g.Key + " giờ", g.Select(a => (a.n, a.s)).ToArray())));
            if (i < 0) return;
            _strPicked = arrTime[i];
            _objApps.Restart();
            Changed();
        }
        El List(string strTitle, List<AppPeak> lst, Func<double, string> fn) => new Col(0, [
            Dim(strTitle, 12.5), new Space(4), lst.Count == 0 ? new Pad(Dim("Máy đang rảnh", 13.5), 0, 8) : null,
            .. lst.SelectMany((i, n) => new El?[] { n > 0 ? new Divider() : null, new Pad(Between(T(i.Title, 13.5), T(fn(i.Value), 13.5, 600)), 0, 8) })]);
        return Card(
            Head("Lúc đó app nào ăn máy", "Bấm vào biểu đồ hôm nay hoặc chọn giờ. Số ghi là mức cao nhất trong 5 phút đó", Glyph.CLOCK),
            Rows(12, new Drop("time", 0, [], _ => { }) { Text = PickedTime, Open = Open }.Wide(96), r?.MemPct == null ? null : Dim($"RAM dùng {Num(r.MemPct)}%", 13.5)),
            _objApps.Error != null ? Notice(Level.Warning, _objApps.Error) : r == null ? null : r.MemPct == null ? Dim("Chưa ghi app ở mốc này.", 13.5)
                : new Grid(2, 40, [List("Ăn CPU nhất", r.Cpu, d => Cpu(d)), List("Ăn RAM nhất", r.Mem, MB)]));
    }
}
