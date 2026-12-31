// Ô báo nhanh khi bấm phím Fn: hiện ngay, bấm tiếp thì đổi chữ tại chỗ, tự tắt. Không giành tiêu điểm, chuột bấm xuyên qua. Author: Nguyễn Trung Hiếu
using System.Runtime.InteropServices;
using static LaptopCare.Agent.ConfirmDialog;
using static LaptopCare.Agent.Win32;

namespace LaptopCare.Agent;

internal static class Osd
{
    private const string CLASS = "LaptopCare.Osd";
    private const int SHOW_MS = 1500, MAX_LEVEL = 3;
    private const uint BAR_OFF = 0xFF404040;

    private static readonly WndProc FN_PROC = OnMessage;
    private static bool _boolClass;
    private static IntPtr _ptrHwnd, _ptrFont;
    private static int _intDpi, _intLevel, _intW, _intH;
    private static string _strText = "";

    /// <summary>Chỉ gọi ở luồng cửa sổ khay.</summary>
    /// <param name="intLevel">0–3 = vẽ thêm vạch mức, -1 = chỉ chữ</param>
    public static void Show(string strText, int intLevel = -1)
    {
        (_strText, _intLevel) = (strText, intLevel);
        GetCursorPos(out POINT objPt);
        IntPtr ptrMon = MonitorFromPoint(objPt, 2);
        var objMon = new MONITORINFO { cbSize = (uint)Marshal.SizeOf<MONITORINFO>() };
        GetMonitorInfoW(ptrMon, ref objMon);
        int intDpi = GetDpiForMonitor(ptrMon, 0, out uint x, out _) == 0 ? (int)x : 96;
        if (_ptrHwnd == IntPtr.Zero) Create();
        if (intDpi != _intDpi || _ptrFont == IntPtr.Zero)
        {
            if (_ptrFont != IntPtr.Zero) DeleteObject(_ptrFont);
            _intDpi = intDpi;
            _ptrFont = CreateFontW(-S(15), 0, 0, 0, 600, 0, 0, 0, 1, 0, 0, 5, 0, "Segoe UI Variable Text");
        }
        (_intW, _intH) = (Math.Max(S(200), TextWidth() + S(48)), S(intLevel < 0 ? 48 : 64));
        RECT a = objMon.rcWork;
        // TOPMOST; NOACTIVATE | SHOWWINDOW
        SetWindowPos(_ptrHwnd, -1, (a.Left + a.Right - _intW) / 2, a.Bottom - _intH - S(48), _intW, _intH, 0x0010 | 0x0040);
        InvalidateRect(_ptrHwnd, IntPtr.Zero, false);
        UpdateWindow(_ptrHwnd);
        SetCoalescableTimer(_ptrHwnd, 1, SHOW_MS, IntPtr.Zero, 100); // bấm tiếp → đếm lại từ đầu
    }

    private static int S(int i) => i * _intDpi / 96;

    private static void Create()
    {
        IntPtr ptrInst = GetModuleHandleW(null);
        if (!_boolClass)
        {
            var objClass = new WNDCLASS { style = 0x20000, lpfnWndProc = Marshal.GetFunctionPointerForDelegate(FN_PROC), hInstance = ptrInst, lpszClassName = CLASS };
            _boolClass = RegisterClassW(ref objClass) != 0;
        }
        // TOPMOST | TRANSPARENT | TOOLWINDOW | LAYERED | NOACTIVATE, WS_POPUP
        _ptrHwnd = CreateWindowExW(0x080800A8, CLASS, "LaptopCare", 0x80000000, 0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, ptrInst, IntPtr.Zero);
        if (_ptrHwnd == IntPtr.Zero) throw new InvalidOperationException("Không mở được ô báo nhanh");
        SetLayeredWindowAttributes(_ptrHwnd, 0, 255, 2);
        int intRound = 2, intBorder = (int)Rgb(BORDER);
        _ = DwmSetWindowAttribute(_ptrHwnd, 33, ref intRound, 4);
        _ = DwmSetWindowAttribute(_ptrHwnd, 34, ref intBorder, 4);
    }

    private static int TextWidth()
    {
        IntPtr ptrDc = GetDC(_ptrHwnd), ptrOld = SelectObject(ptrDc, _ptrFont);
        var r = new RECT();
        DrawTextW(ptrDc, _strText, -1, ref r, 0xC20); // CALCRECT | NOPREFIX | SINGLELINE
        SelectObject(ptrDc, ptrOld);
        ReleaseDC(_ptrHwnd, ptrDc);
        return r.Right;
    }

    private static IntPtr OnMessage(IntPtr ptrHwnd, uint intMsg, IntPtr ptrW, IntPtr ptrL)
    {
        switch (intMsg)
        {
            case 0x14: return 1;
            case 0x0F: Paint(ptrHwnd); return 0;
            case WM_TIMER: DestroyWindow(ptrHwnd); return 0; // tắt hẳn, không giữ gì lúc rảnh
            case WM_DESTROY:
                DeleteObject(_ptrFont);
                (_ptrHwnd, _ptrFont) = (IntPtr.Zero, IntPtr.Zero);
                return 0;
        }
        return DefWindowProcW(ptrHwnd, intMsg, ptrW, ptrL);
    }

    private static void Paint(IntPtr ptrHwnd)
    {
        IntPtr ptrScreen = BeginPaint(ptrHwnd, out PAINTSTRUCT objPs);
        IntPtr ptrDc = CreateCompatibleDC(ptrScreen), ptrBmp = CreateCompatibleBitmap(ptrScreen, _intW, _intH);
        IntPtr ptrOldBmp = SelectObject(ptrDc, ptrBmp), ptrOldFont = SelectObject(ptrDc, _ptrFont);
        var objStart = new GDIPLUSSTARTUP { Version = 1 };
        if (GdiplusStartup(out IntPtr ptrToken, ref objStart, IntPtr.Zero) == 0)
        {
            GdipCreateFromHDC(ptrDc, out IntPtr ptrG);
            GdipSetSmoothingMode(ptrG, 4);
            GdipSetPixelOffsetMode(ptrG, 4);
            GdipGraphicsClear(ptrG, CARD);
            if (_intLevel >= 0)
            {
                int intGap = S(6), intBar = (_intW - S(48) - intGap * (MAX_LEVEL - 1)) / MAX_LEVEL;
                for (int i = 0; i < MAX_LEVEL; i++)
                {
                    int x = S(24) + i * (intBar + intGap);
                    Round(ptrG, new RECT { Left = x, Top = S(44), Right = x + intBar, Bottom = S(50) }, S(3), i < _intLevel ? PRIMARY : BAR_OFF);
                }
            }
            GdipDeleteGraphics(ptrG);
            GdiplusShutdown(ptrToken);
        }
        SetBkMode(ptrDc, 1);
        Text(ptrDc, _strText, _ptrFont, TEXT, new RECT { Left = 0, Top = _intLevel < 0 ? 0 : S(12), Right = _intW, Bottom = _intLevel < 0 ? _intH : S(36) }, 0x825); // giữa, 1 dòng
        BitBlt(ptrScreen, 0, 0, _intW, _intH, ptrDc, 0, 0, 0xCC0020);
        SelectObject(ptrDc, ptrOldFont);
        SelectObject(ptrDc, ptrOldBmp);
        DeleteObject(ptrBmp);
        DeleteDC(ptrDc);
        EndPaint(ptrHwnd, ref objPs);
    }

    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr ptrHwnd, IntPtr ptrAfter, int x, int y, int w, int h, uint intFlags);
    [DllImport("user32.dll")] private static extern bool SetLayeredWindowAttributes(IntPtr ptrHwnd, uint intKey, byte intAlpha, uint intFlags);
    [DllImport("user32.dll")] private static extern bool UpdateWindow(IntPtr ptrHwnd);
}
