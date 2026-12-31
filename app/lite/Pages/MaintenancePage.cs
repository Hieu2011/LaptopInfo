// Trang Bảo dưỡng: lịch theo PLAN, phiên bản BIOS và driver. Author: Nguyễn Trung Hiếu
using LaptopCare.Lite.Ui;
using LaptopCare.Services;
using static LaptopCare.Lite.Ui.Fmt;
using static LaptopCare.Lite.Ui.Kit;

namespace LaptopCare.Lite.Pages;

internal sealed class MaintenancePage : Page
{
    private const int SOON_DAYS = 7;
    private readonly Rpc<MaintInfo> _objData;
    private bool _boolBusy;
    private string? _strError;

    public MaintenancePage(Api objApi, Canvas objCanvas) : base(objApi, objCanvas) => _objData = Every(60_000, _ => Api.GetMaintAsync());

    private static Badge Due(MaintItem i) => i.DaysLeft < 0 ? Badge.Of(Level.Critical, $"Trễ {-i.DaysLeft} ngày") : i.DaysLeft == 0 ? Badge.Of(Level.Warning, "Tới hạn hôm nay")
        : Badge.Of(i.Days > SOON_DAYS && i.DaysLeft <= SOON_DAYS ? Level.Warning : Level.Good, $"Còn {i.DaysLeft} ngày");

    // Registry ghi kiểu Mỹ MM/dd/yyyy hoặc M-d-yyyy
    private static string UsDate(string? s) => s?.Split('/', '-') is { Length: 3 } a ? $"{a[1].PadLeft(2, '0')}/{a[0].PadLeft(2, '0')}/{a[2]}" : "—";

    public override El Build()
    {
        if (_objData.Data is not { } m) return _objData.Error is string s ? Error(s) : Loading("Bảo dưỡng");
        int intDue = m.Items.Count(i => i.DaysLeft <= 0);
        string strToday = DateTime.Today.ToString("yyyy-MM-dd");
        El ItemRow(MaintItem i)
        {
            bool boolToday = i.LastDate == strToday;
            El objAction = i.Auto ? Dim("Tự động") : new Btn("mark:" + i.Id, boolToday ? "Bỏ đánh dấu" : "Đã làm", () => Mark(i.Id, !boolToday), Kind.Outline, 0, true) { Enabled = !_boolBusy };
            return new Pad(Rows(16, Cols(2, new Txt(i.Title, 14, 600) { Wrap = true }, Note(i.Hint)).Flex(),
                Cols(1, Right("Hạn " + Day(i.DueDate, true), Theme.DIM, 12), Right(i.LastDate != null ? "Lần cuối " + Day(i.LastDate, true) : "Chưa ghi lần nào", Theme.DIM, 12)).Wide(140),
                new Row(0, [Due(i)]) { AlignEnd = true }.Wide(146), new Row(0, [objAction]) { AlignEnd = true }.Wide(104)), 2, 11);
        }

        return Cols(20,
            PageHead("Bảo dưỡng", intDue > 0 ? $"{intDue} việc tới hạn" : "Chưa có việc nào tới hạn"),
            _strError != null ? Notice(Level.Critical, _strError) : null,
            Card(Head("Lịch theo PLAN", "Làm xong bấm \"Đã làm\", app tính lại hạn từ hôm đó. Tới hạn thì icon khay nhắc mỗi ngày 1 lần", Glyph.CALENDAR),
                new Col(0, m.Items.SelectMany((i, n) => new El?[] { n > 0 ? new Divider() : null, ItemRow(i) }))),
            Card(Head("BIOS và driver đồ hoạ", "Đối chiếu với trang hỗ trợ ASUS FX608JMI khi tới hạn kiểm tra", Glyph.CPU),
                Table([1.6, 1, 1], ["Thành phần", "Phiên bản", "Ngày phát hành"],
                    m.Drivers.Prepend(new DriverInfo("BIOS", m.BiosVersion ?? "—", m.BiosDate)).Select(d => new El[] { T(d.Name, 13.5), T(d.Version, 13.5), T(UsDate(d.Date), 13.5) }))));
    }

    private async void Mark(string strId, bool boolDone)
    {
        _boolBusy = true;
        Changed();
        MaintInfo? m = null;
        _strError = await TryRun(() => { m = Api.SetMaint(strId, boolDone); });
        _boolBusy = false;
        if (m != null) _objData.Override(m); else Changed();
    }
}
