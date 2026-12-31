// Khối giao diện: trang dựng lại cây này mỗi khi số liệu đổi, chỉ có 1 cửa sổ Windows thật nên nhẹ. Author: Nguyễn Trung Hiếu
using static LaptopCare.Lite.Ui.Theme;

namespace LaptopCare.Lite.Ui;

/// <summary>Vùng nhận chuột / phím. Toạ độ điểm tính từ góc vùng.</summary>
internal sealed class Hit
{
    public required string Id;
    public Rectangle Box;
    public bool Enabled = true, Fixed;
    public string? Tip;
    public Action<Point>? Click, Move, Drag;
    public Action? Leave;
    public Func<Keys, bool>? Key;
    public Cursor? Cursor;
    public bool IsActive => Click != null || Move != null || Drag != null;
    public bool IsFocusable => Enabled && (Click != null && Move == null || Key != null);
}

internal sealed record Zone(string Id, Rectangle Box, Action<bool> Changed);

internal sealed class Scene
{
    public readonly List<Hit> Hits = [];
    public readonly List<Zone> Zones = [];
    public readonly List<(Control Control, Rectangle Box)> Hosts = [];
    public bool Fixed;
    public void Add(Hit obj) { obj.Fixed = Fixed; Hits.Add(obj); }
}

internal abstract class El
{
    public Rectangle Box;
    public int Span = 1, Fix;   // số cột trong lưới · bề rộng cố định (chưa phóng)
    public double Flex;         // chia phần còn lại của hàng
    protected int OffX, OffY;   // vị trí so với khối cha

    public int W { get => Box.Width; set => Box.Width = value; }
    public int H { get => Box.Height; set => Box.Height = value; }

    /// <summary>Tính chiều cao theo bề rộng cho trước.</summary>
    public abstract void Layout(int w);
    public abstract int Natural(int intMax);
    public abstract void Paint(Painter p);
    public virtual void Place(int x, int y, Scene s) => Box.Location = new Point(x, y);

    internal void Put(int x, int y) => (OffX, OffY) = (x, y);
    internal int Left => OffX;
    internal int Top => OffY;
}

internal abstract class Stack(IEnumerable<El?> arr) : El
{
    protected readonly List<El> Items = arr.Where(e => e != null).ToList()!;

    public override void Place(int x, int y, Scene s)
    {
        base.Place(x, y, s);
        foreach (El e in Items) e.Place(x + e.Left, y + e.Top, s);
    }

    public override void Paint(Painter p)
    {
        foreach (El e in Items) if (p.Visible(e.Box)) e.Paint(p);
    }
}

/// <summary>Xếp dọc.</summary>
internal sealed class Col(double dblGap, IEnumerable<El?> arr) : Stack(arr)
{
    public override int Natural(int intMax) => Items.Count == 0 ? 0 : Items.Max(e => e.Fix > 0 ? S(e.Fix) : e.Natural(intMax));

    public override void Layout(int w)
    {
        W = w;
        int y = 0;
        foreach (El e in Items)
        {
            e.Layout(e.Fix > 0 ? Math.Min(w, S(e.Fix)) : w);
            e.Put(0, y);
            y += e.H + S(dblGap);
        }
        H = Math.Max(0, y - (Items.Count > 0 ? S(dblGap) : 0));
    }
}

/// <summary>Xếp ngang: Fix cố định, Flex chia phần còn lại, còn lại rộng vừa đủ.</summary>
internal sealed class Row(double dblGap, IEnumerable<El?> arr) : Stack(arr)
{
    public bool AlignTop, Wrap, AlignEnd;

    public override int Natural(int intMax) => Items.Sum(e => e.Fix > 0 ? S(e.Fix) : e.Natural(intMax)) + S(dblGap) * Math.Max(0, Items.Count - 1);

    public override void Layout(int w)
    {
        W = w;
        int intGap = S(dblGap);
        if (Wrap) { LayoutWrap(w, intGap); return; }
        double dblFlex = Items.Sum(e => e.Flex);
        int intLeft = w - intGap * Math.Max(0, Items.Count - 1);
        var arrW = new int[Items.Count];
        for (int i = 0; i < arrW.Length; i++)
            if (Items[i].Flex <= 0) intLeft -= arrW[i] = Math.Min(Math.Max(0, intLeft), Items[i].Fix > 0 ? S(Items[i].Fix) : Items[i].Natural(intLeft));
        for (int i = 0; i < arrW.Length; i++)
            if (Items[i].Flex > 0) arrW[i] = (int)(Math.Max(0, intLeft) * Items[i].Flex / dblFlex);
        for (int i = 0; i < arrW.Length; i++) Items[i].Layout(arrW[i]);
        H = Items.Count == 0 ? 0 : Items.Max(e => e.H);
        int x = AlignEnd ? w - arrW.Sum() - intGap * Math.Max(0, arrW.Length - 1) : 0;
        for (int i = 0; i < arrW.Length; i++)
        {
            Items[i].Put(x, AlignTop ? 0 : (H - Items[i].H) / 2);
            x += arrW[i] + intGap;
        }
    }

    private void LayoutWrap(int w, int intGap)
    {
        int x = 0, y = 0, intRow = 0, intStart = 0;
        for (int i = 0; i < Items.Count; i++)
        {
            El e = Items[i];
            int intW = Math.Min(w, e.Fix > 0 ? S(e.Fix) : e.Natural(w));
            if (x > 0 && x + intW > w) { Center(intStart, i); y += intRow + intGap; (x, intRow, intStart) = (0, 0, i); }
            e.Layout(intW);
            e.Put(x, y);
            x += intW + intGap;
            intRow = Math.Max(intRow, e.H);
        }
        Center(intStart, Items.Count);
        H = y + intRow;
        void Center(int a, int b) { for (int i = a; i < b; i++) Items[i].Put(Items[i].Left, y + (intRow - Items[i].H) / 2); }
    }
}

/// <summary>Lưới cột đều; màn hẹp tự giảm số cột.</summary>
internal sealed class Grid(int intCols, double dblGap, IEnumerable<El?> arr) : Stack(arr)
{
    public int MinCol = 240;
    public override int Natural(int intMax) => intMax;

    public override void Layout(int w)
    {
        W = w;
        int intGap = S(dblGap), n = intCols;
        while (n > 1 && (w - intGap * (n - 1)) / n < S(MinCol)) n--;
        double dblCol = (w - intGap * (n - 1)) / (double)n;
        int c = 0, y = 0;
        var lstRow = new List<El>();
        foreach (El e in Items)
        {
            int intSpan = n < intCols && e.Span > 1 ? n : Math.Min(e.Span, n); // đã giảm cột thì khối rộng chiếm cả hàng
            if (c + intSpan > n) Next();
            int x = (int)(c * (dblCol + intGap)), intRight = (int)((c + intSpan) * (dblCol + intGap)) - intGap;
            e.Layout(intRight - x);
            e.Put(x, y);
            lstRow.Add(e);
            c += intSpan;
        }
        Next();
        H = Math.Max(0, y - intGap);

        void Next()
        {
            if (lstRow.Count == 0) return;
            int h = lstRow.Max(e => e.H);
            foreach (El e in lstRow) e.H = h;
            y += h + intGap;
            c = 0;
            lstRow.Clear();
        }
    }
}

/// <summary>Khung có lề, nền, viền; bấm được nếu có Click.</summary>
internal sealed class Pad(El objChild, double dblX, double dblY) : El
{
    public Color? Fill, Line;
    public int Radius = 12;
    public string? Id, Tip;
    public Action? Click;
    public bool Enabled = true, Dash, HoverFill, Over;

    public override int Natural(int intMax) => objChild.Natural(intMax) + 2 * S(dblX);

    public override void Layout(int w)
    {
        W = w;
        objChild.Layout(w - 2 * S(dblX));
        objChild.Put(S(dblX), S(dblY));
        H = objChild.H + 2 * S(dblY);
    }

    public override void Place(int x, int y, Scene s)
    {
        base.Place(x, y, s);
        if (Click != null) s.Add(new Hit { Id = Id!, Box = Box, Enabled = Enabled, Tip = Tip, Click = _ => Click() });
        objChild.Place(x + objChild.Left, y + objChild.Top, s);
    }

    public override void Paint(Painter p)
    {
        if (Fill is Color f) p.Fill(Box, S(Radius), f);
        if (Enabled && (HoverFill && p.IsHot(Id!) || Over && p.IsOver(Box))) p.Fill(Box, S(Radius), Color.FromArgb(14, 255, 255, 255));
        if (Line is Color l) p.Stroke(Box, S(Radius), l, 1, Dash);
        if (Id != null && p.IsFocus(Id)) p.Stroke(Box, S(Radius), RING, 2);
        objChild.Paint(p);
    }
}

internal sealed class Txt(string strText, double dblSize = 14, int intWeight = 400, Color? objColor = null) : El
{
    public bool Wrap;
    public Align Align;


    public override int Natural(int intMax) => Measure(strText, dblSize, intWeight).Width + 1;

    public override void Layout(int w)
    {
        W = w;
        H = Measure(strText, dblSize, intWeight, Wrap ? Math.Max(1, w) : 0).Height;
    }

    public override void Place(int x, int y, Scene s)
    {
        base.Place(x, y, s);
        string? strTip = !Wrap && Natural(0) > W + 1 ? strText : null; // bị cắt → rê chuột hiện đủ chữ
        if (strTip != null) s.Add(new Hit { Id = "tip:" + strText, Box = Box, Tip = strTip });
    }

    public override void Paint(Painter p) => p.Text(strText, Box, dblSize, intWeight, objColor ?? TEXT, Align, Wrap);
}

/// <summary>Số lớn + đơn vị nhỏ, cùng chân chữ.</summary>
internal sealed class Value(string strValue, string? strUnit, double dblSize = 30) : El
{
    private const double UNIT = 14;
    private int NumW => Measure(strValue, dblSize, 600).Width;
    public override int Natural(int intMax) => NumW + (strUnit == null ? 0 : S(5) + Measure(strUnit, UNIT, 400).Width);
    public override void Layout(int w) { W = w; H = Measure("0", dblSize, 600).Height; }

    public override void Paint(Painter p)
    {
        p.Text(strValue, Box, dblSize, 600, TEXT);
        if (strUnit == null) return;
        int h = Measure("0", UNIT, 400).Height, intBase = S(.251 * (dblSize - UNIT));
        p.Text(strUnit, new Rectangle(Box.X + NumW + S(5), Box.Bottom - intBase - h, Math.Max(0, W - NumW - S(5)), h), UNIT, 400, DIM);
    }
}

internal sealed class Ico(int intGlyph, double dblSize = 16, Color? objColor = null) : El
{
    public override int Natural(int intMax) => S(dblSize + 2);
    public override void Layout(int w) { W = w; H = S(dblSize + 2); }
    public override void Paint(Painter p) => p.Icon(intGlyph, Box, dblSize, objColor ?? TEXT);
}

internal sealed class Pic(Image objImage, int intSize) : El
{
    public override int Natural(int intMax) => S(intSize);
    public override void Layout(int w) { W = w; H = S(intSize); }
    public override void Paint(Painter p) => p.G.DrawImage(objImage, new Rectangle(Box.X, Box.Y + p.OffsetY, S(intSize), S(intSize)));
}

internal sealed class Space(double dblHeight = 0) : El
{
    public override int Natural(int intMax) => 0;
    public override void Layout(int w) { W = w; H = S(dblHeight); }
    public override void Paint(Painter p) { }
}

internal sealed class Divider : El
{
    public override int Natural(int intMax) => 0;
    public override void Layout(int w) { W = w; H = 1; }
    public override void Paint(Painter p) => p.Fill(Box, 0, BORDER);
}

/// <summary>Vùng báo chuột vào / ra.</summary>
internal sealed class Watch(string strId, El objChild, Action<bool> fnChanged) : El
{
    public override int Natural(int intMax) => objChild.Natural(intMax);
    public override void Layout(int w) { objChild.Layout(w); W = w; H = objChild.H; }
    public override void Place(int x, int y, Scene s) { base.Place(x, y, s); s.Zones.Add(new Zone(strId, Box, fnChanged)); objChild.Place(x, y, s); }
    public override void Paint(Painter p) => objChild.Paint(p);
}

/// <summary>Ô gõ chữ thật của Windows (gõ tiếng Việt bình thường).</summary>
internal sealed class Input(TextBox objBox, int intIcon = 0, bool boolBad = false) : El
{
    public override int Natural(int intMax) => S(200);
    public override void Layout(int w) { W = w; H = S(34); }

    public override void Place(int x, int y, Scene s)
    {
        base.Place(x, y, s);
        int intLeft = S(intIcon > 0 ? 34 : 10), h = objBox.PreferredHeight;
        s.Hosts.Add((objBox, new Rectangle(x + intLeft, y + (H - h) / 2, W - intLeft - S(8), h)));
        s.Add(new Hit { Id = "input:" + objBox.Name, Box = Box, Move = _ => { }, Click = _ => objBox.Focus(), Cursor = Cursors.IBeam });
    }

    public override void Paint(Painter p)
    {
        p.Fill(Box, S(8), CARD);
        p.Stroke(Box, S(8), boolBad ? CRITICAL : objBox.Focused ? RING : INPUT, objBox.Focused ? 1.6f : 1);
        if (intIcon > 0) p.Icon(intIcon, new Rectangle(Box.X + S(8), Box.Y, S(20), H), 14, DIM);
    }

    public static TextBox Create(string strName, string strHint, Action fnChanged, int intMax = 60)
    {
        var obj = new TextBox { Name = strName, PlaceholderText = strHint, BorderStyle = BorderStyle.None, BackColor = CARD, ForeColor = TEXT, MaxLength = intMax, TabStop = true };
        obj.TextChanged += (_, _) => fnChanged();
        obj.GotFocus += (_, _) => obj.Parent?.Invalidate();
        obj.LostFocus += (_, _) => obj.Parent?.Invalidate();
        return obj;
    }
}
