// Khung vẽ duy nhất của cửa sổ: thanh bên cố định, nội dung cuộn, hộp thoại đè lên. Author: Nguyễn Trung Hiếu
using static LaptopCare.Lite.Ui.Theme;

namespace LaptopCare.Lite.Ui;

internal sealed class Canvas : Control
{
    private const int SIDE = 240, MAX_WIDTH = 1280, BAR = 10;
    private readonly ToolTip _objTip = new() { InitialDelay = 450, ReshowDelay = 100, AutoPopDelay = 12000 };
    private readonly HashSet<string> _setZone = [];
    private Scene _objScene = new(), _objTopScene = new();
    private El? _objSide, _objPage, _objDialog;
    private int _intScroll, _intHeight, _intBarGrab = -1;
    private string? _strTip, _strDown;
    private bool _boolQueued, _boolKeyboard;

    public Func<El>? BuildSide, BuildPage;
    public Func<El?>? BuildDialog;
    public Action? CancelDialog;

    public string? HotId { get; private set; }
    public string? FocusId => _boolKeyboard ? _strFocus : null;
    private string? _strFocus;
    public Point Mouse { get; private set; } = new(-1, -1);
    public int ScrollShift => -_intScroll;

    public Canvas()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Opaque | ControlStyles.Selectable, true);
        Dock = DockStyle.Fill;
        BackColor = BG;
        NativeMenu.Owner = this;
    }

    /// <summary>Gộp nhiều thay đổi thành 1 lần dựng lại.</summary>
    public void Changed()
    {
        if (_boolQueued || !IsHandleCreated) return;
        _boolQueued = true;
        BeginInvoke(() => { _boolQueued = false; Rebuild(); });
    }

    public void ScrollTop() { _intScroll = 0; _strFocus = null; }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); SetScale(DeviceDpi / 96f); Rebuild(); }
    protected override void OnDpiChangedAfterParent(EventArgs e) { base.OnDpiChangedAfterParent(e); SetScale(DeviceDpi / 96f); Rebuild(); }
    protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); if (IsHandleCreated && ClientSize.Width > S(SIDE)) Rebuild(); }

    public void Rebuild()
    {
        if (BuildPage == null || BuildSide == null || ClientSize.Width <= S(SIDE)) return;
        var s = new Scene();
        El objPage = BuildPage();
        int intView = ClientSize.Width - S(SIDE), intW = Math.Min(S(MAX_WIDTH), intView) - 2 * S(32);
        objPage.Layout(intW);
        objPage.Place(S(SIDE) + (intView - intW) / 2, S(28), s);
        s.Fixed = true;
        El objSide = BuildSide();
        objSide.Layout(S(SIDE));
        objSide.H = ClientSize.Height;
        objSide.Place(0, 0, s);

        var objTop = new Scene { Fixed = true };
        El? objDialog = BuildDialog?.Invoke();
        if (objDialog != null)
        {
            int w = Math.Min(S(448), ClientSize.Width - S(32));
            objDialog.Layout(w);
            objDialog.Place((ClientSize.Width - w) / 2, Math.Max(S(16), (ClientSize.Height - objDialog.H) / 2), objTop);
        }
        (_objPage, _objSide, _objDialog, _objScene, _objTopScene) = (objPage, objSide, objDialog, s, objTop);
        _intHeight = objPage.H + 2 * S(28);
        _intScroll = Math.Clamp(_intScroll, 0, MaxScroll);
        SyncHosts();
        UpdateHot();
        Invalidate();
    }

    private int MaxScroll => Math.Max(0, _intHeight - ClientSize.Height);
    private Scene Active => _objDialog != null ? _objTopScene : _objScene;
    private Rectangle ToScreen(Hit h) => h.Fixed ? h.Box : new Rectangle(h.Box.X, h.Box.Y - _intScroll, h.Box.Width, h.Box.Height);
    private Hit? Find(string? strId) => strId == null ? null : Active.Hits.Find(h => h.Id == strId && h.IsActive);

    // Ô gõ chữ là cửa sổ thật nên phải dời theo nội dung
    private void SyncHosts()
    {
        foreach (Control c in Controls.Cast<Control>().Where(c => !_objScene.Hosts.Exists(h => h.Control == c)).ToArray()) { if (c.Focused) Focus(); Controls.Remove(c); }
        foreach ((Control c, Rectangle r) in _objScene.Hosts)
        {
            int intSize = S(14);
            if (c.Tag is not int i || i != intSize) { c.Font = new Font("Segoe UI", intSize, GraphicsUnit.Pixel); c.Tag = intSize; }
            c.Bounds = new Rectangle(r.X, r.Y - _intScroll, r.Width, r.Height);
            if (c.Parent != this) Controls.Add(c);
            c.Visible = _objDialog == null;
        }
    }

    // ---- Vẽ ----

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(BG);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half; // toạ độ nguyên = mép điểm ảnh → viền nét
        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
        var p = new Painter(g, e.ClipRectangle, this) { OffsetY = -_intScroll };
        _objPage?.Paint(p);
        p.OffsetY = 0;
        _objSide?.Paint(p);
        if (MaxScroll > 0) p.Fill(BarBox(), S(4), Color.FromArgb(_intBarGrab >= 0 || Mouse.X >= Width - S(BAR + 4) ? 110 : 56, 255, 255, 255));
        p.Flush();
        if (_objDialog == null) return;
        p.Fill(ClientRectangle, 0, Color.FromArgb(165, 0, 0, 0));
        _objDialog.Paint(p);
        p.Flush();
    }

    private Rectangle BarBox()
    {
        int intTrack = ClientSize.Height - S(8), h = Math.Max(S(40), (int)((long)intTrack * ClientSize.Height / Math.Max(1, _intHeight)));
        return new Rectangle(ClientSize.Width - S(BAR), S(4) + (int)((long)(intTrack - h) * _intScroll / Math.Max(1, MaxScroll)), S(6), h);
    }

    // Chỉ vẽ lại dải ngang có thay đổi
    private void InvalidateHit(Hit? h)
    {
        if (h == null) return;
        Rectangle r = ToScreen(h);
        Invalidate(new Rectangle(0, r.Y - S(8), Width, r.Height + S(16)));
    }

    // ---- Chuột ----

    private void ScrollTo(int intY)
    {
        intY = Math.Clamp(intY, 0, MaxScroll);
        if (intY == _intScroll) return;
        _intScroll = intY;
        SyncHosts();
        UpdateHot();
        Invalidate();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (_objDialog == null) ScrollTo(_intScroll - e.Delta * S(100) / 120);
    }

    private Hit? HitAt(Func<Hit, bool> fnOk) => Active.Hits.FindLast(h => fnOk(h) && ToScreen(h).Contains(Mouse));

    private void UpdateHot()
    {
        Hit? objHot = HitAt(h => h.IsActive);
        if (objHot?.Id != HotId)
        {
            Hit? objOld = Find(HotId);
            HotId = objHot?.Id;
            objOld?.Leave?.Invoke();
            InvalidateHit(objOld);
            InvalidateHit(objHot);
            Cursor = objHot is { Enabled: true } ? objHot.Cursor ?? Cursors.Hand : Cursors.Default;
        }
        string? strTip = HitAt(h => h.Tip != null)?.Tip;
        if (strTip != _strTip) { _strTip = strTip; _objTip.SetToolTip(this, strTip); }
        foreach (Zone z in _objScene.Zones)
        {
            bool boolIn = _objDialog == null && z.Box.Contains(Mouse.X, Mouse.Y + _intScroll);
            if (boolIn == _setZone.Contains(z.Id)) continue;
            if (boolIn) _setZone.Add(z.Id); else _setZone.Remove(z.Id);
            z.Changed(boolIn);
        }
    }

    private Point Local(Hit h) { Rectangle r = ToScreen(h); return new Point(Mouse.X - r.X, Mouse.Y - r.Y); }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        bool boolBar = Mouse.X >= Width - S(BAR + 4) != e.X >= Width - S(BAR + 4);
        Mouse = e.Location;
        if (_intBarGrab >= 0)
        {
            int intTrack = ClientSize.Height - S(8) - BarBox().Height;
            ScrollTo((int)((long)(e.Y - S(4) - _intBarGrab) * MaxScroll / Math.Max(1, intTrack)));
            return;
        }
        if (boolBar) Invalidate(new Rectangle(Width - S(BAR), 0, S(BAR), Height));
        if (_strDown != null && Find(_strDown) is { Drag: { } fnDrag } objDrag) { fnDrag(Local(objDrag)); return; }
        UpdateHot();
        if (Find(HotId) is { Enabled: true, Move: { } fnMove } h) { fnMove(Local(h)); InvalidateHit(h); }
    }

    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); Mouse = new Point(-1, -1); UpdateHot(); Invalidate(new Rectangle(Width - S(BAR), 0, S(BAR), Height)); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Mouse = e.Location;
        UpdateHot(); // app vừa được đưa lên thì có thể chưa có MouseMove
        Focus();
        if (_boolKeyboard) { _boolKeyboard = false; Invalidate(); }
        if (e.Button != MouseButtons.Left) return;
        if (_objDialog == null && MaxScroll > 0 && e.X >= Width - S(BAR + 4))
        {
            Rectangle r = BarBox();
            _intBarGrab = e.Y >= r.Top && e.Y < r.Bottom ? e.Y - r.Top : r.Height / 2;
            OnMouseMove(e);
            return;
        }
        if (Find(HotId) is not { Enabled: true } h) return;
        _strDown = _strFocus = h.Id;
        h.Drag?.Invoke(Local(h));
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left) return;
        Mouse = e.Location;
        if (_intBarGrab >= 0) { _intBarGrab = -1; Invalidate(); return; }
        string? strDown = _strDown;
        _strDown = null;
        UpdateHot();
        if (strDown != null && strDown == HotId && Find(strDown) is { Enabled: true, Click: { } fnClick } h) fnClick(Local(h));
    }

    // ---- Bàn phím ----

    protected override bool IsInputKey(Keys enmKey) => true;

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        Hit? h = Find(_strFocus);
        if (e.KeyCode == Keys.Tab) { MoveFocus(e.Shift ? -1 : 1); return; }
        if (e.KeyCode == Keys.Escape) { if (_objDialog != null) CancelDialog?.Invoke(); return; }
        if (e.KeyCode is Keys.Enter or Keys.Space)
        {
            if (_boolKeyboard && h is { Enabled: true, Click: { } fnClick }) fnClick(Point.Empty);
            return;
        }
        if (_boolKeyboard && h is { Enabled: true, Key: { } fnKey } && fnKey(e.KeyCode)) return;
        if (_objDialog != null) return;
        int intPage = ClientSize.Height - S(60);
        int? intTo = e.KeyCode switch { Keys.Down => _intScroll + S(60), Keys.Up => _intScroll - S(60), Keys.PageDown => _intScroll + intPage, Keys.PageUp => _intScroll - intPage, Keys.Home => 0, Keys.End => MaxScroll, _ => null };
        if (intTo is int y) ScrollTo(y);
    }

    private void MoveFocus(int intStep)
    {
        // Thanh bên trước, rồi tới nội dung
        List<Hit> lst = Active.Hits.Where(h => h.IsFocusable).OrderByDescending(h => h.Fixed).ToList();
        if (lst.Count == 0) return;
        int i = lst.FindIndex(h => h.Id == _strFocus);
        i = i < 0 ? intStep > 0 ? 0 : lst.Count - 1 : (i + intStep + lst.Count) % lst.Count;
        (_boolKeyboard, _strFocus) = (true, lst[i].Id);
        if (!lst[i].Fixed)
        {
            Rectangle r = lst[i].Box;
            if (r.Top - S(24) < _intScroll) ScrollTo(r.Top - S(24));
            else if (r.Bottom + S(24) > _intScroll + ClientSize.Height) ScrollTo(r.Bottom + S(24) - ClientSize.Height);
        }
        Invalidate();
    }

    protected override void Dispose(bool boolDisposing) { if (boolDisposing) _objTip.Dispose(); base.Dispose(boolDisposing); }
}
