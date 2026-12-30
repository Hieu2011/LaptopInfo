// Hộp hỏi lại nền tối, cùng màu với giao diện app; tự vẽ nên không phải nạp WebView2. Author: Nguyễn Trung Hiếu
using System.Runtime.InteropServices;
using static LaptopCare.Agent.Win32;

namespace LaptopCare.Agent;

internal sealed class ConfirmDialog
{
    // Màu ARGB lấy từ .dark trong index.css
    internal const uint CARD = 0xFF171717, BORDER = 0xFF2E2E2E, TEXT = 0xFFFAFAFA, MUTED = 0xFFA1A1A1, RING = 0xFF737373;
    internal const uint PRIMARY = 0xFFE5E5E5, PRIMARY_HOVER = 0xFFBCBCBC, DANGER = 0xFFFF6467, DANGER_BG = 0xFF3A2020, DANGER_HOVER = 0xFF4C2829;
    private const int WIDTH = 420, PAD = 24, ICON = 40, BTN_H = 34, NONE = -1, OK = 0, CANCEL = 1;
    private const string CLASS = "LaptopCare.Confirm";

    private static readonly WndProc FN_PROC = (h, m, w, l) => _objOpen?.OnMessage(h, m, w, l) ?? DefWindowProcW(h, m, w, l);
    private static ConfirmDialog? _objOpen;
    private static bool _boolClass;

    private readonly string _strTitle, _strText;
    private readonly string[] _arrLabel;
    private readonly Action _fnOk;
    private readonly RECT[] _arrBtn = new RECT[2];
    private readonly int _intDpi, _intTextH;
    private readonly IntPtr _ptrFontTitle, _ptrFontText, _ptrFontBtn, _ptrFontIcon;
    private IntPtr _ptrHwnd;
    private RECT _objSize;
    private int _intHover = NONE, _intDown = NONE, _intFocus = CANCEL; // chọn sẵn nút an toàn
    private bool _boolKeyboard;

    /// <summary>Không chặn luồng: bấm đồng ý mới gọi fnOk. Đang mở sẵn thì đưa lên trước.</summary>
    public static void Show(IntPtr ptrOwner, string strTitle, string strText, string strOk, string strCancel, Action fnOk)
    {
        if (_objOpen != null) { SetForegroundWindow(_objOpen._ptrHwnd); return; }
        _objOpen = new ConfirmDialog(strTitle, strText, strOk, strCancel, fnOk);
        try { _objOpen.Open(ptrOwner); }
        catch { _objOpen.Free(); _objOpen = null; throw; }
    }

    private ConfirmDialog(string strTitle, string strText, string strOk, string strCancel, Action fnOk)
    {
        (_strTitle, _strText, _arrLabel, _fnOk) = (strTitle, strText, [strOk, strCancel], fnOk);
        GetCursorPos(out POINT objPt);
        _intDpi = GetDpiForMonitor(MonitorFromPoint(objPt, 2), 0, out uint intDpi, out _) == 0 ? (int)intDpi : 96;
        _ptrFontTitle = Font(17, 600, "Segoe UI Variable Display");
        _ptrFontText = Font(14, 400, "Segoe UI Variable Text");
        _ptrFontBtn = Font(14, 600, "Segoe UI Variable Text");
        _ptrFontIcon = Font(19, 400, "Segoe Fluent Icons");

        IntPtr ptrDc = GetDC(IntPtr.Zero), ptrOld = SelectObject(ptrDc, _ptrFontText);
        var objText = new RECT { Right = S(WIDTH - PAD * 2 - ICON - 16) };
        DrawTextW(ptrDc, _strText, -1, ref objText, 0x400 | 0x10 | 0x800); // CALCRECT | WORDBREAK | NOPREFIX
        _intTextH = objText.Bottom;
        SelectObject(ptrDc, _ptrFontBtn);
        int intRight = S(WIDTH - PAD), intTop = S(PAD + 24 + 8) + _intTextH + S(24);
        for (int i = CANCEL; i >= OK; i--)
        {
            var objLabel = new RECT();
            DrawTextW(ptrDc, _arrLabel[i], -1, ref objLabel, 0x400 | 0x20);
            _arrBtn[i] = new RECT { Left = intRight - objLabel.Right - S(32), Top = intTop, Right = intRight, Bottom = intTop + S(BTN_H) };
            intRight = _arrBtn[i].Left - S(8);
        }
        SelectObject(ptrDc, ptrOld);
        ReleaseDC(IntPtr.Zero, ptrDc);
        _objSize = new RECT { Right = S(WIDTH), Bottom = intTop + S(BTN_H + 20) };
    }

    private int S(int i) => i * _intDpi / 96;
    private IntPtr Font(int intPx, int intWeight, string strName) => CreateFontW(-S(intPx), 0, 0, 0, intWeight, 0, 0, 0, 1, 0, 0, 5, 0, strName);
    internal static uint Rgb(uint c) => (c & 0xFF) << 16 | (c & 0xFF00) | (c >> 16 & 0xFF);

    private void Open(IntPtr ptrOwner)
    {
        IntPtr ptrInst = GetModuleHandleW(null);
        if (!_boolClass)
        {
            var objClass = new WNDCLASS { style = 0x20000, lpfnWndProc = Marshal.GetFunctionPointerForDelegate(FN_PROC), hInstance = ptrInst, hCursor = LoadCursorW(IntPtr.Zero, 32512), lpszClassName = CLASS };
            _boolClass = RegisterClassW(ref objClass) != 0;
        }
        GetCursorPos(out POINT objPt);
        var objMon = new MONITORINFO { cbSize = (uint)Marshal.SizeOf<MONITORINFO>() };
        GetMonitorInfoW(MonitorFromPoint(objPt, 2), ref objMon);
        RECT a = objMon.rcWork;
        int x = a.Left + (a.Right - a.Left - _objSize.Right) / 2, y = a.Top + (a.Bottom - a.Top - _objSize.Bottom) / 2;
        // TOPMOST | TOOLWINDOW, WS_POPUP
        _ptrHwnd = CreateWindowExW(0x88, CLASS, _strTitle, 0x80000000, x, y, _objSize.Right, _objSize.Bottom, ptrOwner, IntPtr.Zero, ptrInst, IntPtr.Zero);
        if (_ptrHwnd == IntPtr.Zero) throw new InvalidOperationException("Không mở được hộp hỏi thoát");
        int intRound = 2, intBorder = (int)Rgb(BORDER); // bo góc + viền do Windows 11 vẽ
        _ = DwmSetWindowAttribute(_ptrHwnd, 33, ref intRound, 4);
        _ = DwmSetWindowAttribute(_ptrHwnd, 34, ref intBorder, 4);
        ShowWindow(_ptrHwnd, 5);
        SetForegroundWindow(_ptrHwnd);
    }

    private IntPtr OnMessage(IntPtr ptrHwnd, uint intMsg, IntPtr ptrW, IntPtr ptrL)
    {
        switch (intMsg)
        {
            case 0x14: return 1; // ERASEBKGND: tự vẽ hết, khỏi nháy
            case 0x0F: Paint(ptrHwnd); return 0;
            case 0x200: // MOUSEMOVE
                var objTrack = new TRACKMOUSEEVENT { cbSize = (uint)Marshal.SizeOf<TRACKMOUSEEVENT>(), dwFlags = 2, hwndTrack = ptrHwnd };
                TrackMouseEvent(ref objTrack);
                Set(ref _intHover, Hit(ptrL));
                return 0;
            case 0x2A3: Set(ref _intHover, NONE); return 0; // MOUSELEAVE
            case 0x201: _boolKeyboard = false; Set(ref _intDown, Hit(ptrL)); return 0;
            case 0x202:
                int intDown = _intDown;
                Set(ref _intDown, NONE);
                if (intDown != NONE && intDown == Hit(ptrL)) Close(intDown == OK);
                return 0;
            case 0x100: OnKey((int)ptrW); return 0;
            case 0x10: Close(false); return 0;
            case 0x02: Free(); _objOpen = null; return 0;
        }
        return DefWindowProcW(ptrHwnd, intMsg, ptrW, ptrL);
    }

    private void OnKey(int intKey)
    {
        if (intKey == 0x1B) Close(false);
        else if (intKey is 0x0D or 0x20) Close(_intFocus == OK);
        else if (intKey is 0x09 or 0x25 or 0x27) // Tab, trái, phải
        {
            _boolKeyboard = true;
            Set(ref _intFocus, intKey == 0x25 ? OK : intKey == 0x27 ? CANCEL : 1 - _intFocus);
            InvalidateRect(_ptrHwnd, IntPtr.Zero, false);
        }
    }

    private void Close(bool boolOk)
    {
        DestroyWindow(_ptrHwnd);
        if (boolOk) _fnOk();
    }

    private void Set(ref int intField, int intValue)
    {
        if (intField == intValue) return;
        intField = intValue;
        InvalidateRect(_ptrHwnd, IntPtr.Zero, false);
    }

    private int Hit(IntPtr ptrL)
    {
        int x = (short)((long)ptrL & 0xFFFF), y = (short)((long)ptrL >> 16 & 0xFFFF);
        return Array.FindIndex(_arrBtn, r => x >= r.Left && x < r.Right && y >= r.Top && y < r.Bottom);
    }

    private void Paint(IntPtr ptrHwnd)
    {
        IntPtr ptrScreen = BeginPaint(ptrHwnd, out PAINTSTRUCT objPs);
        IntPtr ptrDc = CreateCompatibleDC(ptrScreen), ptrBmp = CreateCompatibleBitmap(ptrScreen, _objSize.Right, _objSize.Bottom);
        IntPtr ptrOldBmp = SelectObject(ptrDc, ptrBmp), ptrOldFont = SelectObject(ptrDc, _ptrFontText);

        // GDI+ chỉ để bo góc mịn; bật lúc vẽ rồi tắt
        var objStart = new GDIPLUSSTARTUP { Version = 1 };
        if (GdiplusStartup(out IntPtr ptrToken, ref objStart, IntPtr.Zero) == 0)
        {
            GdipCreateFromHDC(ptrDc, out IntPtr ptrG);
            GdipSetSmoothingMode(ptrG, 4);
            GdipSetPixelOffsetMode(ptrG, 4);
            GdipGraphicsClear(ptrG, CARD);
            Round(ptrG, new RECT { Left = S(PAD), Top = S(PAD), Right = S(PAD + ICON), Bottom = S(PAD + ICON) }, S(ICON) / 2f, DANGER_BG);
            for (int i = OK; i <= CANCEL; i++)
            {
                RECT r = _arrBtn[i];
                if (_boolKeyboard && _intFocus == i)
                {
                    int g = S(3), k = S(1);
                    Round(ptrG, new RECT { Left = r.Left - g, Top = r.Top - g, Right = r.Right + g, Bottom = r.Bottom + g }, S(11), RING);
                    Round(ptrG, new RECT { Left = r.Left - k, Top = r.Top - k, Right = r.Right + k, Bottom = r.Bottom + k }, S(9), CARD);
                }
                bool boolHot = _intHover == i || _intDown == i;
                Round(ptrG, r, S(8), i == OK ? boolHot ? DANGER_HOVER : DANGER_BG : boolHot ? PRIMARY_HOVER : PRIMARY);
            }
            GdipDeleteGraphics(ptrG);
            GdiplusShutdown(ptrToken);
        }

        SetBkMode(ptrDc, 1);
        int intX = S(PAD + ICON + 16), intRight = S(WIDTH - PAD);
        Text(ptrDc, "\uE7E8", _ptrFontIcon, DANGER, new RECT { Left = S(PAD), Top = S(PAD), Right = S(PAD + ICON), Bottom = S(PAD + ICON) }, 0x25);
        Text(ptrDc, _strTitle, _ptrFontTitle, TEXT, new RECT { Left = intX, Top = S(PAD), Right = intRight, Bottom = S(PAD + 24) }, 0x24);
        Text(ptrDc, _strText, _ptrFontText, MUTED, new RECT { Left = intX, Top = S(PAD + 24 + 8), Right = intRight, Bottom = S(PAD + 24 + 8) + _intTextH }, 0x10);
        for (int i = OK; i <= CANCEL; i++) Text(ptrDc, _arrLabel[i], _ptrFontBtn, i == OK ? DANGER : CARD, _arrBtn[i], 0x25);

        BitBlt(ptrScreen, 0, 0, _objSize.Right, _objSize.Bottom, ptrDc, 0, 0, 0xCC0020);
        SelectObject(ptrDc, ptrOldFont);
        SelectObject(ptrDc, ptrOldBmp);
        DeleteObject(ptrBmp);
        DeleteDC(ptrDc);
        EndPaint(ptrHwnd, ref objPs);
    }

    internal static void Text(IntPtr ptrDc, string strText, IntPtr ptrFont, uint intColor, RECT objRect, uint intFlags)
    {
        SelectObject(ptrDc, ptrFont);
        SetTextColor(ptrDc, Rgb(intColor));
        DrawTextW(ptrDc, strText, -1, ref objRect, intFlags | 0x800);
    }

    internal static void Round(IntPtr ptrG, RECT r, float fltR, uint intColor)
    {
        float d = fltR * 2, x2 = r.Right - d, y2 = r.Bottom - d;
        GdipCreatePath(0, out IntPtr ptrPath);
        GdipAddPathArc(ptrPath, r.Left, r.Top, d, d, 180, 90);
        GdipAddPathArc(ptrPath, x2, r.Top, d, d, 270, 90);
        GdipAddPathArc(ptrPath, x2, y2, d, d, 0, 90);
        GdipAddPathArc(ptrPath, r.Left, y2, d, d, 90, 90);
        GdipClosePathFigure(ptrPath);
        GdipCreateSolidFill(intColor, out IntPtr ptrBrush);
        GdipFillPath(ptrG, ptrBrush, ptrPath);
        GdipDeleteBrush(ptrBrush);
        GdipDeletePath(ptrPath);
    }

    private void Free()
    {
        foreach (IntPtr ptr in new[] { _ptrFontTitle, _ptrFontText, _ptrFontBtn, _ptrFontIcon }) DeleteObject(ptr);
    }

    // ---- Win32 vẽ, dùng chung với QuickPanel ----

    [StructLayout(LayoutKind.Sequential)] internal struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] internal struct MONITORINFO { public uint cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }
    [StructLayout(LayoutKind.Sequential)] internal struct TRACKMOUSEEVENT { public uint cbSize, dwFlags; public IntPtr hwndTrack; public uint dwHoverTime; }
    [StructLayout(LayoutKind.Sequential)] internal struct GDIPLUSSTARTUP { public uint Version; public IntPtr DebugCallback; public int NoThread, NoCodecs; }
    [StructLayout(LayoutKind.Sequential)] internal struct PAINTSTRUCT { public IntPtr hdc; public int fErase; public RECT rcPaint; public int fRestore, fIncUpdate; public long r1, r2, r3, r4; }

    [DllImport("user32.dll")] internal static extern IntPtr MonitorFromPoint(POINT objPt, uint intFlags);
    [DllImport("user32.dll")] internal static extern bool GetMonitorInfoW(IntPtr ptrMon, ref MONITORINFO obj);
    [DllImport("shcore.dll")] internal static extern int GetDpiForMonitor(IntPtr ptrMon, int intType, out uint x, out uint y);
    [DllImport("user32.dll")] internal static extern IntPtr LoadCursorW(IntPtr ptrInst, IntPtr ptrName);
    [DllImport("user32.dll")] internal static extern bool ShowWindow(IntPtr ptrHwnd, int intCmd);
    [DllImport("user32.dll")] internal static extern bool InvalidateRect(IntPtr ptrHwnd, IntPtr ptrRect, bool boolErase);
    [DllImport("user32.dll")] internal static extern bool TrackMouseEvent(ref TRACKMOUSEEVENT obj);
    [DllImport("user32.dll")] internal static extern IntPtr GetDC(IntPtr ptrHwnd);
    [DllImport("user32.dll")] internal static extern int ReleaseDC(IntPtr ptrHwnd, IntPtr ptrDc);
    [DllImport("user32.dll")] internal static extern IntPtr BeginPaint(IntPtr ptrHwnd, out PAINTSTRUCT obj);
    [DllImport("user32.dll")] internal static extern bool EndPaint(IntPtr ptrHwnd, ref PAINTSTRUCT obj);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] internal static extern int DrawTextW(IntPtr ptrDc, string strText, int intLen, ref RECT obj, uint intFlags);
    [DllImport("dwmapi.dll")] internal static extern int DwmSetWindowAttribute(IntPtr ptrHwnd, int intAttr, ref int intValue, int intSize);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] internal static extern IntPtr CreateFontW(int h, int w, int esc, int ori, int weight, uint italic, uint under, uint strike, uint charset, uint outp, uint clip, uint quality, uint pitch, string strFace);
    [DllImport("gdi32.dll")] internal static extern IntPtr CreateCompatibleDC(IntPtr ptrDc);
    [DllImport("gdi32.dll")] internal static extern IntPtr CreateCompatibleBitmap(IntPtr ptrDc, int w, int h);
    [DllImport("gdi32.dll")] internal static extern IntPtr SelectObject(IntPtr ptrDc, IntPtr ptrObj);
    [DllImport("gdi32.dll")] internal static extern bool DeleteObject(IntPtr ptrObj);
    [DllImport("gdi32.dll")] internal static extern bool DeleteDC(IntPtr ptrDc);
    [DllImport("gdi32.dll")] internal static extern int SetBkMode(IntPtr ptrDc, int intMode);
    [DllImport("gdi32.dll")] internal static extern uint SetTextColor(IntPtr ptrDc, uint intColor);
    [DllImport("gdi32.dll")] internal static extern bool BitBlt(IntPtr ptrTo, int x, int y, int w, int h, IntPtr ptrFrom, int sx, int sy, uint intRop);
    [DllImport("gdiplus.dll")] internal static extern int GdiplusStartup(out IntPtr ptrToken, ref GDIPLUSSTARTUP obj, IntPtr ptrOut);
    [DllImport("gdiplus.dll")] internal static extern void GdiplusShutdown(IntPtr ptrToken);
    [DllImport("gdiplus.dll")] internal static extern int GdipCreateFromHDC(IntPtr ptrDc, out IntPtr ptrG);
    [DllImport("gdiplus.dll")] internal static extern int GdipDeleteGraphics(IntPtr ptrG);
    [DllImport("gdiplus.dll")] internal static extern int GdipSetSmoothingMode(IntPtr ptrG, int intMode);
    [DllImport("gdiplus.dll")] internal static extern int GdipSetPixelOffsetMode(IntPtr ptrG, int intMode);
    [DllImport("gdiplus.dll")] internal static extern int GdipGraphicsClear(IntPtr ptrG, uint intColor);
    [DllImport("gdiplus.dll")] internal static extern int GdipCreatePath(int intMode, out IntPtr ptrPath);
    [DllImport("gdiplus.dll")] internal static extern int GdipDeletePath(IntPtr ptrPath);
    [DllImport("gdiplus.dll")] internal static extern int GdipAddPathArc(IntPtr ptrPath, float x, float y, float w, float h, float fltStart, float fltSweep);
    [DllImport("gdiplus.dll")] internal static extern int GdipClosePathFigure(IntPtr ptrPath);
    [DllImport("gdiplus.dll")] internal static extern int GdipCreateSolidFill(uint intColor, out IntPtr ptrBrush);
    [DllImport("gdiplus.dll")] internal static extern int GdipDeleteBrush(IntPtr ptrBrush);
    [DllImport("gdiplus.dll")] internal static extern int GdipFillPath(IntPtr ptrG, IntPtr ptrBrush, IntPtr ptrPath);
}
