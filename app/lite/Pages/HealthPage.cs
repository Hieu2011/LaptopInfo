// Trang Sức khoẻ máy: lần mở máy, lỗi card, SSD, app tự chạy. Author: Nguyễn Trung Hiếu
using System.Globalization;
using System.Text.RegularExpressions;
using LaptopCare.Lite.Ui;
using LaptopCare.Services;
using static LaptopCare.Lite.Ui.Fmt;
using static LaptopCare.Lite.Ui.Kit;

namespace LaptopCare.Lite.Pages;

internal sealed partial class HealthPage : Page
{
    private const int MAX_BOOTS = 15, SHORT = 10;
    private readonly Rpc<HealthInfo> _objData;
    private bool _boolAll;

    public HealthPage(Api objApi, Canvas objCanvas) : base(objApi, objCanvas) => _objData = Every(0, () => Api.Health.Get());

    private static string Sec(double? d) => d == null ? "—" : Num(d, 1) + " s";
    private static bool Within(string s, int intDays) => DateTime.TryParseExact(s, "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime dt) && (DateTime.Now - dt).TotalDays <= intDays;

    public override El Build()
    {
        if (_objData.Data is not { } h) return _objData.Error is string s ? Error(s) : Loading("Sức khoẻ máy");
        BootInfo? objLast = h.Boots.Find(b => b.Kind == "full");
        int intHard = h.Boots.Count(b => b.Unclean && !b.FastFailed), intWeek = h.GpuErrors.Count(e => Within(e.Time, 7));
        double? dblBios = objLast?.FirmwareSec;

        return Cols(20,
            PageHead("Sức khoẻ máy", $"{h.Days} ngày gần nhất · đọc lúc {h.GeneratedAt}", new Btn("refresh", _objData.Loading ? "Đang đọc…" : "Đọc lại", () => _objData.Refresh(), Kind.Outline, Glyph.REFRESH)),
            Cells(2,
                Stat(Glyph.POWER, "Mở máy từ đầu, lần gần nhất", Num(dblBios + objLast?.WindowsSec), "giây", dblBios == null ? Level.Unknown : dblBios <= 15 ? Level.Good : Level.Warning,
                    dblBios == null ? null : dblBios <= 15 ? "BIOS bình thường" : "BIOS chậm hơn mốc", Note($"BIOS {Sec(dblBios)} · Windows nạp {Sec(objLast?.WindowsSec)} · chưa tính lúc gõ mật khẩu")),
                Stat(Glyph.WARN, "Tắt đột ngột", Num(intHard), "lần", intHard == 0 ? Level.Good : Level.Warning, null, Note("Mất điện, treo hoặc giữ nút nguồn. Không tính lỗi báo nhầm của Fast Startup.")),
                Stat(Glyph.GPU, "Lỗi card đồ hoạ", Num(intWeek), "lần / 7 ngày", intWeek == 0 ? Level.Good : intWeek <= 10 ? Level.Warning : Level.Critical, null,
                    Note($"{(h.GpuErrors.Count > 0 ? $"Lần cuối {Time(h.GpuErrors[0].Time)} · " : "")}{h.Days} ngày: {h.GpuErrors.Count} lần · đã bỏ dòng Windows ghi lặp")),
                Stat(Glyph.BOLT, "Fast Startup", h.FastStartupOn switch { null => "—", true => "Đang bật", _ => "Đã tắt" }, null, h.FastStartupOn switch { null => Level.Unknown, true => Level.Warning, _ => Level.Good }, h.FastStartupOn == true ? "Nên tắt" : null,
                    Note($"Lỗi {h.Boots.Count(b => b.FastFailed)} lần trong {h.Days} ngày{(h.FastStartupOn == false ? " · các lần này sẽ dừng tăng từ khi tắt" : "")}"))),
            Card(Head("Độ mòn SSD", "% tuổi thọ ghi đã dùng, do ổ tự báo · tới 90% thì tính chuyện thay ổ", Glyph.DISK), new Grid(2, 24, h.Ssds.Select(SsdBlock))),
            new Grid(5, 16, [BootCard(h.Boots).Span(3), ErrorCard(h.GpuErrors).Span(2)]) { MinCol = 160 },
            StartupCard(h.Startups));
    }

    private static El SsdBlock(SsdInfo d)
    {
        Level lv = Levels.Ssd(d.UsedPercent, d.CriticalWarning || d.MediaErrors > 0);
        return Cols(8,
            Between(Cols(1, T(d.Letters.Length > 0 ? d.Letters : $"Ổ {d.Index}", 14, 600), Dim(d.Model)), Badge.Of(lv)),
            new Value(Num(d.UsedPercent) + "%", "đã mòn", 24), new Meter(d.UsedPercent ?? 0, lv),
            Line("Đã ghi", Num(d.WrittenTB, 1) + " TB"), Line("Giờ hoạt động", Num(d.PowerOnHours) + " giờ"), Line("Nhiệt độ", Num(d.TempC) + "°C"),
            Line("Lỗi đọc/ghi", Num(d.MediaErrors)), Line("Mất nguồn đột ngột (từ lúc mới)", Num(d.UnsafeShutdowns) + " lần"));
        static El Line(string a, string b) => Between(Dim(a, 12.5), T(b, 12.5));
    }

    private static Pad BootCard(List<BootInfo> lst) => Card(
        Head("Các lần mở máy", $"{Math.Min(MAX_BOOTS, lst.Count)} lần gần nhất", Glyph.POWER),
        Table([1.1, 1.3, -.8, -.9, 1.7], ["Lúc", "Kiểu", "BIOS", "Windows", "Trạng thái"], lst.Take(MAX_BOOTS).Select(b => new El[]
        {
            T(Time(b.Time), 13.5), Dim(b.Kind switch { "full" => "Từ đầu", "fast" => "Fast Startup", _ => "Thức từ ngủ đông" }, 13.5), Right(Sec(b.FirmwareSec)), Right(Sec(b.WindowsSec)),
            new Pad(b.Unclean && !b.FastFailed ? Badge.Of(Level.Critical, "Tắt đột ngột") : b.FastFailed ? Badge.Of(Level.Warning, "Fast Startup lỗi") : Badge.Of(Level.Good, "Bình thường"), 6, 0)
        }), 5));

    private Pad ErrorCard(List<GpuErrorInfo> lst) => Card(
        Head("Lỗi card đồ hoạ", "Mỗi dòng là một lần lỗi thật", Glyph.GPU),
        lst.Count == 0 ? new Row(0, [Badge.Of(Level.Good, "Không có lỗi")])
            : new Col(0, lst.Take(_boolAll ? int.MaxValue : SHORT).SelectMany((e, i) => new El?[] { i > 0 ? new Divider() : null, new Pad(Between(T(Time(e.Time), 13.5), Dim("mã " + e.Code, 13.5)), 2, 7) })),
        lst.Count > SHORT ? new Row(0, [new Btn("all", _boolAll ? "Thu gọn" : $"Xem cả {lst.Count} lần", () => { _boolAll = !_boolAll; Changed(); }, Kind.Ghost, 0, true)]) : null);

    private static Pad StartupCard(List<StartupItem> lst)
    {
        int intExtra = lst.Count(i => i.Enabled && !i.Expected);
        string[] arrOff = lst.Where(i => !i.Enabled).Select(i => HashTail().Replace(i.Name, "")).ToArray();
        return Card(
            Head("App tự chạy khi mở máy", intExtra == 0 ? "Đúng như PLAN" : $"{intExtra} app đang bật mà không có trong PLAN", Glyph.ROCKET),
            new Grid(2, 24, lst.Where(i => i.Enabled).Select(i => Cols(8, Between(Cols(1, T(i.Name, 14, 600), Dim(i.Source)), Badge.Of(i.Expected ? Level.Good : Level.Warning, i.Expected ? "Trong PLAN" : "Ngoài PLAN")), new Divider()))),
            arrOff.Length > 0 ? Note($"Đã tắt ({arrOff.Length}): {string.Join(", ", arrOff)}") : null);
    }

    [GeneratedRegex("_[0-9A-F]{32}$", RegexOptions.IgnoreCase)] private static partial Regex HashTail();
}
