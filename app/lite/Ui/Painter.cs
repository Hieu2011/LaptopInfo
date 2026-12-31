// Vẽ 1 lượt: hình trước (GDI+), chữ sau (GDI, nét hơn). Toạ độ theo nội dung, tự trừ phần đã cuộn. Author: Nguyễn Trung Hiếu
using System.Drawing.Drawing2D;
using static LaptopCare.Lite.Ui.Theme;

namespace LaptopCare.Lite.Ui;

internal enum Align { Left, Center, Right }

internal sealed class Painter(Graphics g, Rectangle objClip, Canvas objCanvas)
{
    private readonly record struct TextCmd(string Text, IntPtr Font, int Color, RECT Box, uint Flags);

    private readonly List<TextCmd> _lstText = [];
    private readonly List<Action> _lstTop = [];
    public int OffsetY;
    public Graphics G => g;

    public bool Visible(Rectangle r) => r.Bottom + OffsetY >= objClip.Top && r.Top + OffsetY <= objClip.Bottom && r.Right >= objClip.Left && r.Left <= objClip.Right;
    public bool IsHot(string strId) => objCanvas.HotId == strId;
    public bool IsFocus(string strId) => objCanvas.FocusId == strId;
    /// <summary>Chuột đang nằm trong vùng này (kể cả trên nút con).</summary>
    public bool IsOver(Rectangle r) => objCanvas.HotId != null && r.Contains(objCanvas.Mouse.X, objCanvas.Mouse.Y - OffsetY);

    /// <summary>Vẽ sau cùng, nằm trên chữ (chú thích biểu đồ).</summary>
    public void Top(Action fn) { int y = OffsetY; _lstTop.Add(() => { OffsetY = y; fn(); }); }

    private Rectangle Shift(Rectangle r) => new(r.X, r.Y + OffsetY, r.Width, r.Height);
    public PointF At(double x, double y) => new((float)x, (float)y + OffsetY);

    public void Fill(Rectangle r, int intRadius, Color c)
    {
        r = Shift(r);
        if (r.Width <= 0 || r.Height <= 0) return;
        r.Intersect(new Rectangle(r.X, objClip.Top - 64, r.Width, objClip.Height + 128)); // khối dài hơn màn thì chỉ tô phần thấy
        if (r.Height <= 0) return;
        using var objBrush = new SolidBrush(c);
        int d = intRadius;
        if (d > 0 && (r.Width < 4 * d || r.Height < 3 * d))
        {
            using GraphicsPath objPath = Round(r, intRadius);
            g.FillPath(objBrush, objPath);
            return;
        }
        // Ruột tô vuông (nhanh hơn nhiều), chỉ 4 góc mới cần làm mịn
        g.SmoothingMode = SmoothingMode.None;
        g.FillRectangle(objBrush, r.X, r.Y + d, r.Width, r.Height - 2 * d);
        if (d > 0)
        {
            g.FillRectangle(objBrush, r.X + d, r.Y, r.Width - 2 * d, d);
            g.FillRectangle(objBrush, r.X + d, r.Bottom - d, r.Width - 2 * d, d);
        }
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (d <= 0) return;
        g.FillPie(objBrush, r.X, r.Y, 2 * d, 2 * d, 180, 90);
        g.FillPie(objBrush, r.Right - 2 * d, r.Y, 2 * d, 2 * d, 270, 90);
        g.FillPie(objBrush, r.Right - 2 * d, r.Bottom - 2 * d, 2 * d, 2 * d, 0, 90);
        g.FillPie(objBrush, r.X, r.Bottom - 2 * d, 2 * d, 2 * d, 90, 90);
    }

    public void Stroke(Rectangle r, int intRadius, Color c, float dblWidth = 1, bool boolDash = false)
    {
        r = Shift(r);
        using var objPen = new Pen(c, dblWidth);
        if (boolDash) objPen.DashStyle = DashStyle.Dash;
        using GraphicsPath objPath = Round(new RectangleF(r.X + .5f, r.Y + .5f, r.Width - 1, r.Height - 1), intRadius);
        g.DrawPath(objPen, objPath);
    }

    public void Line(double x1, double y1, double x2, double y2, Color c, float dblWidth = 1, bool boolDash = false)
    {
        if (dblWidth <= 1 && !boolDash && (x1 == x2 || y1 == y2)) // kẻ thẳng 1 px: tô vuông cho nét
        {
            Fill(new Rectangle((int)Math.Min(x1, x2), (int)Math.Min(y1, y2), Math.Max(1, (int)Math.Abs(x2 - x1)), Math.Max(1, (int)Math.Abs(y2 - y1))), 0, c);
            return;
        }
        using var objPen = new Pen(c, dblWidth);
        if (boolDash) { objPen.DashStyle = DashStyle.Custom; objPen.DashPattern = [4, 4]; }
        g.DrawLine(objPen, At(x1, y1), At(x2, y2));
    }

    public void Text(string strText, Rectangle r, double dblSize, int intWeight, Color c, Align enmAlign = Align.Left, bool boolWrap = false)
    {
        if (strText.Length == 0 || !Visible(r)) return;
        r = Shift(r);
        if (!boolWrap && Measure(strText, dblSize, intWeight) is var objSize && objSize.Width <= r.Width)
        {
            // Vừa chỗ: tự tính vị trí từ cỡ đã nhớ, khỏi để Windows đo lại
            int x = enmAlign == Align.Left ? r.X : enmAlign == Align.Center ? r.X + (r.Width - objSize.Width) / 2 : r.Right - objSize.Width;
            _lstText.Add(new TextCmd(strText, Font(dblSize, intWeight), c.R | c.G << 8 | c.B << 16, new RECT { Left = x, Top = r.Y + (r.Height - objSize.Height) / 2 }, 0));
            return;
        }
        uint intFlags = 0x800 | (boolWrap ? 0x10u : 0x8024u) | (enmAlign == Align.Center ? 1u : enmAlign == Align.Right ? 2u : 0);
        _lstText.Add(new TextCmd(strText, Font(dblSize, intWeight), c.R | c.G << 8 | c.B << 16, new RECT { Left = r.Left, Top = r.Top, Right = r.Right, Bottom = r.Bottom }, intFlags));
    }

    public void Icon(int intGlyph, Rectangle r, double dblSize, Color c)
    {
        if (intGlyph == Glyph.FAN) Fan(Shift(r), S(dblSize), c);
        else if (intGlyph > 0) Text(((char)intGlyph).ToString(), r, dblSize, ICON, c, Align.Center);
    }

    // Phông icon của Windows không có hình quạt
    private void Fan(Rectangle r, int intSize, Color c)
    {
        GraphicsState objState = g.Save();
        g.TranslateTransform(r.X + r.Width / 2f, r.Y + r.Height / 2f);
        using var objPen = new Pen(c, Math.Max(1, Scale * 1.1f));
        for (int i = 0; i < 3; i++)
        {
            g.DrawEllipse(objPen, -intSize * .16f, -intSize * .5f, intSize * .36f, intSize * .42f);
            g.RotateTransform(120);
        }
        g.Restore(objState);
    }

    public void Flush()
    {
        FlushText();
        foreach (Action fn in _lstTop.ToArray()) { fn(); FlushText(); }
        _lstTop.Clear();
    }

    private void FlushText()
    {
        if (_lstText.Count == 0) return;
        IntPtr ptrDc = g.GetHdc();
        try
        {
            SetBkMode(ptrDc, 1);
            foreach (TextCmd t in _lstText)
            {
                SelectObject(ptrDc, t.Font);
                SetTextColor(ptrDc, t.Color);
                if (t.Flags == 0) { TextOutW(ptrDc, t.Box.Left, t.Box.Top, t.Text, t.Text.Length); continue; }
                RECT r = t.Box;
                DrawTextW(ptrDc, t.Text, t.Text.Length, ref r, t.Flags);
            }
        }
        finally { g.ReleaseHdc(ptrDc); }
        _lstText.Clear();
    }

    internal static GraphicsPath Round(RectangleF r, int intRadius)
    {
        var objPath = new GraphicsPath();
        float d = Math.Min(intRadius * 2, Math.Min(r.Width, r.Height));
        if (d <= 0) { objPath.AddRectangle(r); return objPath; }
        objPath.AddArc(r.X, r.Y, d, d, 180, 90);
        objPath.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        objPath.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        objPath.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        objPath.CloseFigure();
        return objPath;
    }
}

/// <summary>Icon có sẵn của Windows 11 (Segoe Fluent Icons).</summary>
internal static class Glyph
{
    public const int FAN = 1, DASHBOARD = 0xF246, SLIDERS = 0xE9E9, APPS = 0xECAA, BATTERY = 0xEBAA, CHARGING = 0xE83E, HEALTH = 0xE95E, BROOM = 0xEA99, GAUGE = 0xEC4A, MONEY = 0xE9F9,
        CALENDAR = 0xE787, RAM = 0xEEA0, CPU = 0xEEA1, GPU = 0xF211, DISK = 0xEDA2, BOLT = 0xE945, REFRESH = 0xE72C, SEARCH = 0xE721, LOCK = 0xE72E, RIGHT = 0xE76C, DOWN = 0xE70D,
        OK = 0xE930, WARN = 0xE783, BAD = 0xEA39, UNKNOWN = 0xE9CE, KEYBOARD = 0xE765, SCREEN = 0xE7F4, EDIT = 0xE70F, ADD = 0xE710, CLOCK = 0xE823, POWER = 0xE7E8, ROCKET = 0xE768,
        UP_ARROW = 0xE74A, DOWN_ARROW = 0xE74B, CHECKLIST = 0xE9D5, CHECK = 0xE73E, LAPTOP = 0xE7F8, BUSY = 0xF16A, HISTORY = 0xE81C;
}
