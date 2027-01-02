// Nút, công tắc, nhãn trạng thái… và các hàm dựng nhanh. Author: Nguyễn Trung Hiếu
using static LaptopCare.Lite.Ui.Theme;

namespace LaptopCare.Lite.Ui;

internal enum Kind { Primary, Outline, Danger, Ghost }

internal sealed class Btn(string strId, string strText, Action fnClick, Kind enmKind = Kind.Outline, int intIcon = 0, bool boolSmall = false) : El
{
    public bool Enabled = true;
    public string? Tip;
    private double Size => boolSmall ? 13 : 14;

    public override int Natural(int intMax) => Measure(strText, Size, 500).Width + S(boolSmall ? 22 : 28) + (intIcon > 0 ? S(strText.Length > 0 ? 20 : 4) : 0);
    public override void Layout(int w) { W = w; H = S(boolSmall ? 28 : 34); }
    public override void Place(int x, int y, Scene s) { base.Place(x, y, s); s.Add(new Hit { Id = strId, Box = Box, Enabled = Enabled, Tip = Tip, Click = _ => fnClick() }); }

    public override void Paint(Painter p)
    {
        bool boolHot = Enabled && p.IsHot(strId);
        int r = S(8);
        Color objText = enmKind switch { Kind.Primary => CARD, Kind.Danger => DANGER, Kind.Ghost => boolHot ? TEXT : DIM, _ => TEXT };
        if (enmKind == Kind.Primary) p.Fill(Box, r, !Enabled ? Alpha(PRIMARY, .45) : boolHot ? Color.White : PRIMARY);
        else if (enmKind == Kind.Danger) p.Fill(Box, r, Alpha(DANGER, boolHot ? .3 : .18));
        else if (boolHot) p.Fill(Box, r, MUTED);
        if (enmKind == Kind.Outline) p.Stroke(Box, r, INPUT);
        if (p.IsFocus(strId)) p.Stroke(Box, r, RING, 2);
        if (!Enabled && enmKind != Kind.Primary) objText = Alpha255(objText, .5);
        int intText = Measure(strText, Size, 500).Width, intIco = intIcon > 0 ? S(strText.Length > 0 ? 20 : 14) : 0, x = Box.X + (W - intText - intIco) / 2;
        if (intIcon > 0) p.Icon(intIcon, new Rectangle(x, Box.Y, S(14), H), 14, objText);
        p.Text(strText, new Rectangle(x + intIco, Box.Y, Math.Min(intText + 2, Box.Right - x - intIco), H), Size, 500, objText);
    }

    // Chữ GDI không có độ trong → pha sẵn với nền thẻ
    internal static Color Alpha255(Color c, double d) => Color.FromArgb((int)(c.R * d + CARD.R * (1 - d)), (int)(c.G * d + CARD.G * (1 - d)), (int)(c.B * d + CARD.B * (1 - d)));
}

/// <summary>Nhóm nút chọn 1; hẹp quá thì tự xuống hàng.</summary>
internal sealed class Seg(string strId, int? intValue, (int Value, string Label)[] arr, Action<int> fnPick, bool boolEnabled = true) : El
{
    private readonly Rectangle[] _arrBox = new Rectangle[arr.Length]; // so với góc khối
    private int ItemW(int i) => Measure(arr[i].Label, 13.5, 500).Width + S(24);

    public override int Natural(int intMax) => Enumerable.Range(0, arr.Length).Sum(ItemW) + S(8) + S(2) * (arr.Length - 1);

    public override void Layout(int w)
    {
        int p = S(4), h = S(28), x = p, y = p, intRight = 0;
        for (int i = 0; i < arr.Length; i++)
        {
            int intW = Math.Min(ItemW(i), w - 2 * p);
            if (x > p && x + intW > w - p) { x = p; y += h + S(2); }
            _arrBox[i] = new Rectangle(x, y, intW, h);
            x += intW + S(2);
            intRight = Math.Max(intRight, x - S(2));
        }
        W = Math.Min(w, intRight + p);
        H = y + h + p;
    }

    private Rectangle At(int i) => new(Box.X + _arrBox[i].X, Box.Y + _arrBox[i].Y, _arrBox[i].Width, _arrBox[i].Height);

    public override void Place(int x, int y, Scene s)
    {
        base.Place(x, y, s);
        for (int i = 0; i < arr.Length; i++)
        {
            int v = arr[i].Value;
            s.Add(new Hit { Id = $"{strId}:{v}", Box = At(i), Enabled = boolEnabled, Click = _ => { if (v != intValue) fnPick(v); } });
        }
    }

    public override void Paint(Painter p)
    {
        p.Fill(Box, S(8), MUTED);
        for (int i = 0; i < arr.Length; i++)
        {
            string strItem = $"{strId}:{arr[i].Value}";
            bool boolOn = arr[i].Value == intValue, boolHot = boolEnabled && p.IsHot(strItem);
            if (boolOn) p.Fill(At(i), S(6), boolEnabled ? BLUE : Alpha(BLUE, .5));
            else if (boolHot) p.Fill(At(i), S(6), Color.FromArgb(20, 255, 255, 255));
            if (p.IsFocus(strItem)) p.Stroke(At(i), S(6), TEXT, 1.6f);
            p.Text(arr[i].Label, At(i), 13.5, boolOn ? 600 : 400, boolOn ? boolEnabled ? Color.White : Hex(0xC8C8C8) : boolHot ? TEXT : boolEnabled ? DIM : Hex(0x7E7E7E), Align.Center);
        }
    }
}

internal sealed class Toggle(string strId, bool boolOn, Action<bool> fnPick, bool boolEnabled = true) : El
{
    public override int Natural(int intMax) => S(44);
    public override void Layout(int w) { W = S(44); H = S(24); }
    public override void Place(int x, int y, Scene s) { base.Place(x, y, s); s.Add(new Hit { Id = strId, Box = Box, Enabled = boolEnabled, Click = _ => fnPick(!boolOn) }); }

    public override void Paint(Painter p)
    {
        double a = boolEnabled ? 1 : .5;
        p.Fill(Box, H / 2, boolOn ? Alpha(BLUE, a) : INPUT);
        int d = S(20), m = S(2);
        p.Fill(new Rectangle(boolOn ? Box.Right - d - m : Box.X + m, Box.Y + m, d, d), d / 2, Btn.Alpha255(Color.White, boolEnabled ? 1 : .55));
        if (p.IsFocus(strId)) p.Stroke(Box, H / 2, TEXT, 1.6f);
    }
}

/// <summary>Ô tick; strId = null thì chỉ vẽ (cả dòng chứa nó đã bấm được).</summary>
internal sealed class Check(string? strId, bool boolOn, string strLabel, Action<bool>? fnPick = null, bool boolEnabled = true) : El
{
    public override int Natural(int intMax) => S(18) + (strLabel.Length > 0 ? S(8) + Measure(strLabel, 14, 400).Width : 0);
    public override void Layout(int w) { W = w; H = S(22); }
    public override void Place(int x, int y, Scene s) { base.Place(x, y, s); if (strId != null) s.Add(new Hit { Id = strId, Box = Box, Enabled = boolEnabled, Click = _ => fnPick?.Invoke(!boolOn) }); }

    public override void Paint(Painter p)
    {
        var r = new Rectangle(Box.X, Box.Y + (H - S(18)) / 2, S(18), S(18));
        if (boolOn) p.Fill(r, S(4), boolEnabled ? BLUE : Alpha(BLUE, .5));
        else p.Stroke(r, S(4), boolEnabled ? Color.FromArgb(110, 255, 255, 255) : INPUT, 1.4f);
        if (boolOn) p.Icon(Glyph.CHECK, r, 12, Color.White);
        if (strId != null && p.IsFocus(strId)) p.Stroke(r, S(4), TEXT, 2);
        p.Text(strLabel, new Rectangle(r.Right + S(8), Box.Y, W, H), 14, 400, boolEnabled ? TEXT : DIM);
    }
}

/// <summary>Ô chọn: bấm ra menu có sẵn của Windows, không tốn thêm khung nào.</summary>
internal sealed class Drop(string strId, int intValue, (int Value, string Label)[] arr, Action<int> fnPick, bool boolEnabled = true) : El
{
    public string? Text; // chữ hiện thay cho mục đang chọn
    public Action<Point>? Open; // tự mở menu riêng
    private string Label => Text ?? arr.FirstOrDefault(a => a.Value == intValue).Label ?? "—";

    public override int Natural(int intMax) => (arr.Length == 0 ? Measure(Label, 13.5, 400).Width : arr.Max(a => Measure(a.Label, 13.5, 400).Width)) + S(42);
    public override void Layout(int w) { W = w; H = S(32); }

    public override void Place(int x, int y, Scene s)
    {
        base.Place(x, y, s);
        s.Add(new Hit { Id = strId, Box = Box, Enabled = boolEnabled, Click = _ => Show() });
    }

    private void Show()
    {
        var objAt = new Point(Box.X, Box.Bottom + S(2));
        if (Open != null) { Open(objAt); return; }
        int i = NativeMenu.Show(objAt, W, arr.Select(a => (a.Label, a.Value == intValue)).ToArray());
        if (i >= 0 && arr[i].Value != intValue) fnPick(arr[i].Value);
    }

    public override void Paint(Painter p)
    {
        Color c = boolEnabled ? TEXT : Hex(0x7E7E7E);
        p.Fill(Box, S(8), boolEnabled && p.IsHot(strId) ? HOVER : CARD);
        p.Stroke(Box, S(8), p.IsFocus(strId) ? RING : INPUT, p.IsFocus(strId) ? 2 : 1);
        p.Text(Label, new Rectangle(Box.X + S(10), Box.Y, W - S(36), H), 13.5, 400, c);
        p.Icon(Glyph.DOWN, new Rectangle(Box.Right - S(26), Box.Y, S(20), H), 10, boolEnabled ? DIM : c);
    }
}

internal sealed class Swatch(string strId, Color objColor, Action<Point> fnClick, bool boolEnabled) : El
{
    public string Tip = "Màu đèn phím";
    public override int Natural(int intMax) => S(40);
    public override void Layout(int w) { W = S(40); H = S(32); }
    public override void Place(int x, int y, Scene s) { base.Place(x, y, s); s.Add(new Hit { Id = strId, Box = Box, Enabled = boolEnabled, Click = _ => fnClick(new Point(Box.X, Box.Bottom + S(2))), Tip = Tip }); }

    public override void Paint(Painter p)
    {
        p.Stroke(Box, S(8), p.IsFocus(strId) ? RING : INPUT, p.IsFocus(strId) ? 2 : 1);
        p.Fill(Rectangle.Inflate(Box, -S(5), -S(5)), S(4), boolEnabled ? objColor : Alpha(objColor, .4));
    }
}

/// <summary>Nhãn trạng thái: luôn có icon + chữ, không chỉ dựa vào màu.</summary>
internal sealed class Badge(string strText, Color c, int intIcon = 0) : El
{
    public override int Natural(int intMax) => Measure(strText, 12, 500).Width + S(16) + (intIcon > 0 ? S(18) : 0);
    public override void Layout(int w) { W = Math.Min(w, Natural(w)); H = S(24); }

    public override void Paint(Painter p)
    {
        bool boolPlain = intIcon == 0;
        if (!boolPlain) p.Fill(Box, H / 2, Alpha(c, .10));
        p.Stroke(Box, boolPlain ? S(6) : H / 2, boolPlain ? INPUT : Alpha(c, .38));
        int x = Box.X + S(8);
        if (intIcon > 0) { p.Icon(intIcon, new Rectangle(x, Box.Y, S(14), H), 13, c); x += S(18); }
        p.Text(strText, new Rectangle(x, Box.Y, Box.Right - x, H), 12, 500, c);
    }

    public static Badge Of(Level lv, string? strText = null) => new(strText ?? Levels.TEXT_OF[(int)lv], Levels.ColorOf(lv), lv switch { Level.Good => Glyph.OK, Level.Warning => Glyph.WARN, Level.Critical => Glyph.BAD, _ => Glyph.UNKNOWN });
}

internal sealed class Meter(double dblPercent, Level lv, double dblHeight = 6) : El
{
    public override int Natural(int intMax) => intMax;
    public override void Layout(int w) { W = w; H = S(dblHeight); }

    public override void Paint(Painter p)
    {
        p.Fill(Box, H / 2, MUTED);
        int w = (int)(W * Math.Clamp(dblPercent, 0, 100) / 100);
        if (w > 0) p.Fill(new Rectangle(Box.X, Box.Y, Math.Max(w, H), H), H / 2, Levels.ColorOf(lv));
    }
}

/// <summary>Hàm dựng nhanh, dùng bằng "using static".</summary>
internal static class Kit
{
    public static T Flex<T>(this T e, double d = 1) where T : El { e.Flex = d; return e; }
    public static T Wide<T>(this T e, int intFix) where T : El { e.Fix = intFix; return e; }
    public static T Span<T>(this T e, int i) where T : El { e.Span = i; return e; }

    public static Txt T(string s, double dblSize = 14, int intWeight = 400, Color? c = null) => new(s, dblSize, intWeight, c);
    public static Txt Bold(string s) => new(s, 14, 600);
    /// <summary>Chữ phụ nhỏ, tự xuống dòng.</summary>
    public static Txt Note(string s) => new(s, 12, 400, DIM) { Wrap = true };
    public static Txt Dim(string s, double dblSize = 12) => new(s, dblSize, 400, DIM);
    public static Txt Right(string s, Color? c = null, double dblSize = 13.5, int intWeight = 400) => new(s, dblSize, intWeight, c) { Align = Align.Right };

    public static Col Cols(double dblGap, params El?[] arr) => new(dblGap, arr);
    public static Row Rows(double dblGap, params El?[] arr) => new(dblGap, arr);
    public static Row Between(El a, El b) => new(12, [a.Flex(), b]);
    public static Row Wrap(double dblGap, params El?[] arr) => new(dblGap, arr) { Wrap = true };
    public static Grid Cells(int intCols, params El?[] arr) => new(intCols, 16, arr);

    public static Pad Card(params El?[] arr) => new(new Col(14, arr), 20, 18) { Fill = CARD, Line = BORDER };
    public static El Head(string strTitle, string? strNote = null, int intIcon = 0) => Cols(4,
        intIcon > 0 ? Rows(8, new Ico(intIcon), T(strTitle, 15, 600).Flex()) : T(strTitle, 15, 600),
        strNote == null ? null : new Txt(strNote, 13, 400, DIM) { Wrap = true });

    public static El PageHead(string strTitle, string? strNote, El? objAction = null)
    {
        Col objText = Cols(4, T(strTitle, 24, 600), strNote == null ? null : new Txt(strNote, 13.5, 400, DIM) { Wrap = true });
        return objAction == null ? objText : Between(objText, objAction);
    }

    public static Pad Stat(int intIcon, string strTitle, string strValue, string? strUnit, Level lv, string? strLevel, params El?[] arr) =>
        new(new Col(9, [Rows(8, new Ico(intIcon, 16, DIM), Dim(strTitle, 13.5).Flex(), Badge.Of(lv, strLevel)), new Value(strValue, strUnit), .. arr]), 20, 18) { Fill = CARD, Line = BORDER };

    public static Pad Tile(string strLabel, string strValue, string? strHint, int intIcon = 0, double dblSize = 20) =>
        new(Cols(4, intIcon > 0 ? Rows(7, new Ico(intIcon, 13, DIM), Dim(strLabel, 12.5).Flex()) : Dim(strLabel, 12.5), T(strValue, dblSize, 600), strHint == null ? null : Note(strHint)), 16, 12) { Fill = CARD, Line = BORDER };

    /// <summary>1 dòng cài đặt: tên + giải thích bên trái, nút bên phải.</summary>
    public static El Setting(string strTitle, string? strHint, El objControl)
    {
        Col objText = Cols(2, T(strTitle, 14, 500), strHint == null ? null : Note(strHint));
        return new Pad(Rows(20, objText.Flex(), objControl), 0, 7);
    }

    public static El Notice(Level lv, El objBody) =>
        new Pad(new Row(10, [new Ico(lv == Level.Good ? Glyph.OK : Glyph.WARN, 16, Levels.ColorOf(lv)), objBody.Flex()]) { AlignTop = true }, 14, 11) { Fill = Alpha(Levels.ColorOf(lv), .08), Line = Alpha(Levels.ColorOf(lv), .4), Radius = 8 };
    public static El Notice(Level lv, string strText) => Notice(lv, new Txt(strText, 13.5) { Wrap = true });
    public static El Error(string strText) => Notice(Level.Critical, "Không đọc được dữ liệu: " + strText);
    public static El Loading(string strTitle) => Cols(20, PageHead(strTitle, "Đang tải…"), new Pad(new Space(180), 20, 20) { Fill = CARD, Line = BORDER });
    public static El Busy(string strText) => Rows(8, new Ico(Glyph.BUSY, 14), T(strText, 13.5).Flex());

    /// <summary>Bảng: arrCol âm = canh phải; trị tuyệt đối = tỉ lệ bề rộng.</summary>
    public static El Table(double[] arrCol, string[] arrHead, IEnumerable<El[]> lst, double dblPad = 7)
    {
        var arr = new List<El?> { Line(arrHead.Select((s, i) => (El)new Txt(s, 12, 500, DIM) { Align = arrCol[i] < 0 ? Align.Right : Align.Left }).ToArray()), new Divider() };
        int n = 0;
        foreach (El[] arrRow in lst)
        {
            if (n++ > 0) arr.Add(new Divider());
            arr.Add(Line(arrRow));
        }
        return new Col(0, arr);

        El Line(El[] a)
        {
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] is Txt t && arrCol[i] < 0) t.Align = Align.Right;
                a[i].Flex = Math.Abs(arrCol[i]);
            }
            return new Pad(new Row(12, a), 2, dblPad);
        }
    }
}
