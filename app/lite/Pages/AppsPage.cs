// Trang App đang chạy: xem app ăn máy, tắt app. Author: Nguyễn Trung Hiếu
using System.Runtime.InteropServices;
using System.Text;
using LaptopCare.Lite.Ui;
using LaptopCare.Services;
using static LaptopCare.Lite.Ui.Fmt;
using static LaptopCare.Lite.Ui.Kit;

namespace LaptopCare.Lite.Pages;

internal sealed class AppsPage : Page
{
    private enum Step { Ask, Busy, Stuck }
    private const int COL = 120, ICON = 20;
    private static readonly string[] ARR_COL = ["Tên", "CPU", "RAM", "Đọc/ghi"];

    private readonly Rpc<AppsInfo> _objData;
    private readonly TextBox _objFind;
    private readonly Dictionary<string, Image?> _dicIcon = [];
    private string _strOpen = "", _strNote = "";
    private int _intKind, _intSort = 1;
    private bool _boolFlip;
    private List<string>? _lstFrozen; // đang rê chuột → giữ nguyên thứ tự
    private List<string> _lstShown = [];
    private AppItem? _objAsk;
    private Step _enmStep;
    private (Level Level, string Text)? _objDone;

    public AppsPage(Api objApi, Canvas objCanvas) : base(objApi, objCanvas)
    {
        _objData = Every(3000, () => Api.Apps.Get(_strOpen));
        _objData.Got = LoadIcons;
        _objFind = Input.Create("find", "Tìm app", Changed);
    }

    // Icon chỉ hỏi 1 lần cho mỗi app
    private async void LoadIcons(AppsInfo a)
    {
        string[] arr = a.Apps.Select(i => i.Name).Where(s => !_dicIcon.ContainsKey(s)).ToArray();
        if (arr.Length == 0) return;
        foreach (string s in arr) _dicIcon[s] = null;
        int intSize = Theme.S(ICON);
        try
        {
            var dic = await Task.Run(() => Api.Apps.GetIcons(arr).Where(p => p.Value.Length > 0).ToDictionary(p => p.Key, p => Decode(p.Value, intSize)));
            foreach ((string k, Image v) in dic) _dicIcon[k] = v;
            Changed();
        }
        catch (Exception ex) when (ex is ArgumentException or FormatException or ExternalException) { } // thiếu icon vẫn dùng bình thường
    }

    private static Image Decode(string strPng, int intSize)
    {
        using var objMs = new MemoryStream(Convert.FromBase64String(strPng));
        using var objFull = new Bitmap(objMs);
        return new Bitmap(objFull, intSize, intSize);
    }

    private static string Io(double? d) => d is null or < .05 ? "0" : Num(d, d < 100 ? 1 : 0) + " MB/s";

    // Bỏ dấu để gõ "trinh duyet" vẫn ra
    private static string Plain(string s)
    {
        var arr = new char[s.Length * 4 + 1];
        int n = s.Length == 0 ? 0 : FoldStringW(0x40, s, s.Length, arr, arr.Length); // MAP_COMPOSITE
        var sb = new StringBuilder(n);
        for (int i = 0; i < n; i++) if (arr[i] is < '\u0300' or > '\u036F') sb.Append(arr[i] is 'đ' or 'Đ' ? 'd' : char.ToLowerInvariant(arr[i]));
        return sb.ToString();
    }

    private int Compare(AppItem a, AppItem b)
    {
        int i = _intSort switch
        {
            0 => string.CompareOrdinal(Plain(a.Title), Plain(b.Title)),
            1 => (b.Cpu ?? 0).CompareTo(a.Cpu ?? 0),
            2 => b.MemMB.CompareTo(a.MemMB),
            _ => (b.IoMB ?? 0).CompareTo(a.IoMB ?? 0)
        };
        return (i != 0 ? i : b.MemMB.CompareTo(a.MemMB)) * (_boolFlip ? -1 : 1);
    }

    private List<AppItem> Filter(AppsInfo a)
    {
        string strWant = Plain(_objFind.Text.Trim());
        List<AppItem> lst = a.Apps.Where(i => (_intKind == 0 || i.Mine == (_intKind == 1)) && (strWant.Length == 0 || Plain(i.Title + " " + i.Name).Contains(strWant, StringComparison.Ordinal))).ToList();
        lst.Sort(Compare);
        if (_lstFrozen is { } lstOld)
        {
            var dic = lstOld.Select((s, n) => (s, n)).ToDictionary(p => p.s, p => p.n); // app mới mở nằm cuối, xếp theo tên
            lst = lst.OrderBy(i => dic.GetValueOrDefault(i.Name, lstOld.Count)).ThenBy(i => dic.ContainsKey(i.Name) ? "" : i.Name, StringComparer.Ordinal).ToList();
        }
        _lstShown = lst.Select(i => i.Name).ToList();
        return lst;
    }

    public override El Build()
    {
        if (_objData.Data is not { } a) return _objData.Error is string s ? Error(s) : Loading("App đang chạy");
        List<AppItem> lst = Filter(a);
        string[] arrGpu = a.Apps.Where(i => i.Gpu).Select(i => i.Title).ToArray();
        string strGpu = a.GpuState switch
        {
            "off" => "Card rời đang ngắt (Eco)",
            "sleep" => "Card rời đang ngủ, không app nào dùng",
            _ => arrGpu.Length > 0 ? "Card rời đang được dùng bởi: " + string.Join(", ", arrGpu) : "Card rời đang bật, không app nào của anh dùng"
        };

        var arrRow = new List<El?> { HeadRow(a), new Divider() };
        foreach (AppItem i in lst)
        {
            if (arrRow.Count > 2) arrRow.Add(new Divider());
            arrRow.Add(AppRow(i));
            if (i.Name == _strOpen) arrRow.Add(Detail(i));
        }
        if (lst.Count == 0) arrRow.Add(new Pad(new Txt("Không có app nào khớp", 14, 400, Theme.DIM) { Align = Align.Center }, 0, 44));

        return Cols(16,
            PageHead("App đang chạy", strGpu),
            _objDone is { } objDone ? Notice(objDone.Level, objDone.Text) : null,
            Wrap(12, new Input(_objFind, Glyph.SEARCH).Wide(280), new Seg("kind", _intKind, [(0, "Tất cả"), (1, "App của anh"), (2, "Windows")], v => { _intKind = v; Changed(); }),
                Dim($"{lst.Count} app · {(_lstFrozen != null ? "đang giữ thứ tự khi rê chuột" : "cập nhật mỗi 3 giây")}")),
            new Pad(new Watch("apps", new Col(0, arrRow), b => { _lstFrozen = b ? _lstShown : null; Changed(); }), 0, 0) { Fill = Theme.CARD, Line = Theme.BORDER });
    }

    // Tổng cả máy, không đổi theo ô tìm / bộ lọc
    private El HeadRow(AppsInfo a)
    {
        string[] arrTotal =
        [
            "Cả máy",
            a.CpuGHz == null ? Cpu(a.Cpu) : $"{Num(a.CpuGHz, 1)}{(a.CpuMaxGHz > 0 ? "/" + Num(a.CpuMaxGHz, 1) : "")} GHz",
            $"{Num(a.UsedGB, 1)}/{Num(a.TotalGB, 1)} GB",
            Io(a.Apps.Sum(i => i.IoMB ?? 0))
        ];
        string[] arrPct = ["", a.CpuGHz == null ? "" : " · " + Cpu(a.Cpu), a.TotalGB > 0 ? $" · {Num(100 * a.UsedGB / a.TotalGB)}%" : "", ""];
        El Cell(int i)
        {
            bool boolOn = _intSort == i;
            string strArrow = !boolOn ? "" : i == 0 != _boolFlip ? "  ↑" : "  ↓";
            Align enm = i == 0 ? Align.Left : Align.Right;
            var obj = new Pad(Cols(1, new Txt(arrTotal[i], 15.5, 600) { Align = enm }, new Txt(ARR_COL[i] + arrPct[i] + strArrow, 12, boolOn ? 600 : 400, boolOn ? Theme.TEXT : Theme.DIM) { Align = enm }), 8, 6)
            {
                Id = "sort:" + i, HoverFill = true, Radius = 6, Tip = "Bấm để xếp theo " + ARR_COL[i],
                Click = () => { (_boolFlip, _intSort) = (boolOn && !_boolFlip, i); if (_lstFrozen != null) _lstFrozen = null; Changed(); }
            };
            return i == 0 ? obj.Flex() : obj.Wide(COL);
        }
        return new Pad(Rows(4, Cell(0), Cell(1), Cell(2), Cell(3), new Space().Wide(136)), 16, 5);
    }

    private El AppRow(AppItem i)
    {
        bool boolOpen = i.Name == _strOpen;
        El objIcon = _dicIcon.GetValueOrDefault(i.Name) is Image objImage ? new Pic(objImage, ICON) : new Ico(Glyph.APPS, 18, Theme.DIM);
        El objAction = i.Action == null
            ? new Pad(new Ico(Glyph.LOCK, 14, Theme.DIM), 14, 6) { Id = "lock:" + i.Name, Tip = "Không tắt được: " + i.Reason, Click = () => { } }
            : new Btn("close:" + i.Name, i.Action == "restart" ? "Khởi động lại" : "Tắt", () => Ask(i), Kind.Outline, 0, true);
        return new Pad(Rows(4,
            Rows(9, new Ico(boolOpen ? Glyph.DOWN : Glyph.RIGHT, 10, Theme.DIM), objIcon, new Name(i.Title, i.Count > 1 ? i.Count.ToString() : "", i.Gpu, $"{i.Title} ({i.Name})").Flex()).Flex(),
            Cell(Cpu(i.Cpu), i.Cpu is null or 0), Cell(MB(i.MemMB)), Cell(Io(i.IoMB), i.IoMB is null or < .05),
            new Row(0, [objAction]) { AlignEnd = true }.Wide(136)), 16, 4)
        {
            Id = "app:" + i.Name, Over = true, Fill = boolOpen ? Theme.HOVER : null, Radius = 0,
            Click = () => { _strOpen = boolOpen ? "" : i.Name; _objData.Restart(); Changed(); }
        };
        static El Cell(string s, bool boolDim = false) => new Pad(Right(s, boolDim ? Theme.DIM : null), 8, 0).Wide(COL);
    }

    // Từng tiến trình + nơi cài + lý do bị khoá
    private static El Detail(AppItem i)
    {
        El Cell(string s) => new Pad(Right(s, Theme.DIM, 12), 8, 0).Wide(COL);
        El Text(string s) => Rows(0, new Space().Wide(48), Note(s).Flex());
        var arr = new List<El?> { i.Path == null ? null : Text(i.Path), i.Reason == null ? null : Text("Không tắt từ đây: " + i.Reason), i.Procs == null ? Text("Đang đọc…") : null };
        foreach (AppProc p in i.Procs ?? [])
            arr.Add(Rows(4, new Space().Wide(44), Dim($"{p.Name} · PID {p.Pid}").Flex(), Cell(Cpu(p.Cpu)), Cell(MB(p.MemMB)), Cell(Io(p.IoMB)), new Space().Wide(136)));
        return new Pad(new Col(6, arr), 16, 8) { Fill = Color.FromArgb(10, 255, 255, 255), Radius = 0 };
    }

    // ---- Hộp hỏi tắt app ----

    private void Ask(AppItem i)
    {
        (_objAsk, _enmStep, _strNote, _objDone) = (i, Step.Ask, "", null);
        Changed();
    }

    public override void CancelDialog() { if (_enmStep != Step.Busy) { _objAsk = null; Changed(); } }

    public override El? Dialog
    {
        get
        {
            if (_objAsk is not { } i) return null;
            bool boolShell = i.Action == "restart", boolStuck = _enmStep == Step.Stuck, boolBusy = _enmStep == Step.Busy;
            string[] arrText = boolShell ? ["Taskbar biến mất vài giây rồi hiện lại. Các cửa sổ thư mục đang mở sẽ đóng, file đang chép dở sẽ dừng."]
                : boolStuck ? [_strNote, "Buộc tắt thì phần chưa lưu sẽ mất."]
                : [$"{i.Count} tiến trình, đang dùng {MB(i.MemMB)} RAM. Tắt hết mọi cửa sổ của app này.", "App được đóng như bấm dấu X. Nhớ lưu việc đang làm trước."];
            return new Pad(new Col(10, [
                new Txt(boolShell ? "Khởi động lại taskbar?" : boolStuck ? $"Buộc tắt {i.Title}?" : $"Tắt {i.Title}?", 16, 600) { Wrap = true },
                .. arrText.Select(s => new Txt(s, 13.5, 400, Theme.DIM) { Wrap = true }),
                new Space(4),
                new Row(8, [
                    new Btn("dlg:no", boolStuck ? "Để yên" : "Thôi", CancelDialog) { Enabled = !boolBusy },
                    new Btn("dlg:yes", boolBusy ? "Đang chờ app đóng" : boolShell ? "Khởi động lại" : boolStuck ? "Buộc tắt" : "Tắt", () => Close(i, boolShell, boolStuck), Kind.Danger, boolBusy ? Glyph.BUSY : 0) { Enabled = !boolBusy }]) { AlignEnd = true }]), 24, 22)
            { Fill = Theme.CARD, Line = Theme.INPUT };
        }
    }

    private async void Close(AppItem i, bool boolShell, bool boolKill)
    {
        _enmStep = Step.Busy;
        Changed();
        AppCloseResult? r = null;
        string? strError = await TryRun(async () => r = boolShell ? await Api.Apps.RestartShellAsync(default) : boolKill ? await Api.Apps.KillAsync(i.Name, default) : await Api.Apps.CloseAsync(i.Name, default));
        if (r == null) _objDone = (Level.Warning, strError ?? "Không tắt được");
        else if (r.Left == 0) _objDone = (Level.Good, boolShell ? "Đã khởi động lại taskbar." : $"Đã tắt {i.Title}.");
        else if (r.Denied || boolShell || boolKill) _objDone = (Level.Warning, $"{i.Title} còn {r.Left} tiến trình chưa tắt được, có thể đang chạy quyền admin. Mở Task Manager để tắt.");
        else
        {
            _strNote = r.HadWindow ? $"Còn {r.Left} tiến trình chưa tắt. Có thể app đang hỏi lưu file, hoặc còn chạy ẩn ở khay." : "App này chạy ẩn, không có cửa sổ để đóng nhẹ nhàng.";
            _enmStep = Step.Stuck;
            Changed();
            return;
        }
        _objAsk = null;
        _enmStep = Step.Ask;
        _objData.Restart();
        Changed();
    }

    public override void Hide() { base.Hide(); (_objAsk, _objDone, _lstFrozen) = (_enmStep == Step.Busy ? _objAsk : null, null, null); }

    // Tên + số tiến trình + nhãn card rời, tên dài thì cắt
    private sealed class Name(string strName, string strCount, bool boolGpu, string strTip) : El
    {
        public override int Natural(int intMax) => intMax;
        public override void Layout(int w) { W = w; H = Theme.S(24); }
        public override void Place(int x, int y, Scene s) { base.Place(x, y, s); s.Add(new Hit { Id = "tip:" + strName, Box = Box, Tip = strTip }); }
        public override void Paint(Painter p)
        {
            int intCount = strCount.Length > 0 ? Theme.Measure(strCount, 12, 400).Width + Theme.S(8) : 0, intTag = boolGpu ? Theme.Measure("Card rời", 11.5, 500).Width + Theme.S(24) : 0;
            int w = Math.Min(Theme.Measure(strName, 14, 500).Width + 1, W - intCount - intTag);
            p.Text(strName, new Rectangle(Box.X, Box.Y, w, H), 14, 500, Theme.TEXT);
            p.Text(strCount, new Rectangle(Box.X + w + Theme.S(8), Box.Y, intCount, H), 12, 400, Theme.DIM);
            if (!boolGpu) return;
            var r = new Rectangle(Box.X + w + intCount + Theme.S(8), Box.Y + Theme.S(2), intTag - Theme.S(8), H - Theme.S(4));
            p.Stroke(r, Theme.S(6), Theme.INPUT);
            p.Text("Card rời", r, 11.5, 500, Theme.TEXT, Align.Center);
        }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern int FoldStringW(uint intFlags, string strIn, int intLen, [Out] char[] arrOut, int intSize);
}
