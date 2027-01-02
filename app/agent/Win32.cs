// Khai báo Win32 cho cửa sổ ẩn, icon khay, menu. Author: Nguyễn Trung Hiếu
using System.Runtime.InteropServices;

namespace LaptopCare.Agent;

internal static class Win32
{
    public const int WM_DESTROY = 0x02, WM_CLOSE = 0x10, WM_QUERYENDSESSION = 0x11, WM_ENDSESSION = 0x16, WM_TIMER = 0x113, WM_POWERBROADCAST = 0x218, WM_DISPLAYCHANGE = 0x7E;
    public const int WM_LBUTTONUP = 0x202, WM_RBUTTONUP = 0x205, WM_NULL = 0, WM_SYSCOMMAND = 0x112;
    public const int WM_TRAY = 0x8001, WM_RELOAD = 0x8002, WM_FLUSH = 0x8003, WM_HOTKEY_EVENT = 0x8004, WM_BALLOON = 0x8005, WM_OSD = 0x8006, WM_LEFT = 0x8007;
    public const uint MF_STRING = 0, MF_GRAYED = 1, MF_CHECKED = 8, MF_POPUP = 0x10, MF_SEPARATOR = 0x800;
    public const string CLASS_NAME = "LaptopCare.Agent";

    public delegate IntPtr WndProc(IntPtr ptrHwnd, uint intMsg, IntPtr ptrW, IntPtr ptrL);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct WNDCLASS { public uint style; public IntPtr lpfnWndProc; public int cbClsExtra, cbWndExtra; public IntPtr hInstance, hIcon, hCursor, hbrBackground; public string? lpszMenuName; public string lpszClassName; }

    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] public struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam, lParam; public uint time; public POINT pt; public uint lPrivate; }
    [StructLayout(LayoutKind.Sequential)] public struct LASTINPUTINFO { public uint cbSize, dwTime; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct NOTIFYICONDATA
    {
        public uint cbSize; public IntPtr hWnd; public uint uID, uFlags, uCallbackMessage; public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szTip;
        public uint dwState, dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string szInfo;
        public uint uVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string szInfoTitle;
        public uint dwInfoFlags; public Guid guidItem; public IntPtr hBalloonIcon;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] public static extern ushort RegisterClassW(ref WNDCLASS obj);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] public static extern IntPtr CreateWindowExW(uint intEx, string strClass, string strName, uint intStyle, int x, int y, int w, int h, IntPtr ptrParent, IntPtr ptrMenu, IntPtr ptrInst, IntPtr ptrParam);
    [DllImport("user32.dll")] public static extern bool DestroyWindow(IntPtr ptrHwnd);
    [DllImport("user32.dll")] public static extern IntPtr DefWindowProcW(IntPtr ptrHwnd, uint intMsg, IntPtr ptrW, IntPtr ptrL);
    [DllImport("user32.dll")] public static extern int GetMessageW(out MSG obj, IntPtr ptrHwnd, uint intMin, uint intMax);
    [DllImport("user32.dll")] public static extern IntPtr DispatchMessageW(ref MSG obj);
    [DllImport("user32.dll")] public static extern void PostQuitMessage(int intCode);
    [DllImport("user32.dll")] public static extern bool PostMessageW(IntPtr ptrHwnd, uint intMsg, IntPtr ptrW, IntPtr ptrL);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern uint RegisterWindowMessageW(string strName);
    [DllImport("user32.dll")] public static extern IntPtr SetCoalescableTimer(IntPtr ptrHwnd, IntPtr ptrId, uint intMs, IntPtr ptrProc, uint intTolerance);
    [DllImport("user32.dll")] public static extern bool KillTimer(IntPtr ptrHwnd, IntPtr ptrId);
    [DllImport("user32.dll")] public static extern IntPtr LoadIconW(IntPtr ptrInst, IntPtr ptrName);
    [DllImport("user32.dll")] public static extern IntPtr CreatePopupMenu();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool AppendMenuW(IntPtr ptrMenu, uint intFlags, UIntPtr ptrId, string? strText);
    [DllImport("user32.dll")] public static extern bool DestroyMenu(IntPtr ptrMenu);
    [DllImport("user32.dll")] public static extern int TrackPopupMenuEx(IntPtr ptrMenu, uint intFlags, int x, int y, IntPtr ptrHwnd, IntPtr ptrTpm);
    [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT obj);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr ptrHwnd);
    /// <summary>Chữ nét theo DPI màn hình + menu khay nền tối. Gọi trước khi tạo cửa sổ.</summary>
    public static void ModernLook()
    {
        SetProcessDpiAwarenessContext(-4); // per-monitor v2
        try { SetPreferredAppMode(2); } // hàm ẩn của uxtheme: thiếu thì menu nền sáng như cũ
        catch (Exception ex) when (ex is EntryPointNotFoundException or DllNotFoundException) { }
    }
    [DllImport("user32.dll")] private static extern bool SetProcessDpiAwarenessContext(IntPtr ptrContext);
    [DllImport("uxtheme.dll", EntryPoint = "#135")] private static extern int SetPreferredAppMode(int intMode);
    [DllImport("user32.dll", SetLastError = true)] public static extern IntPtr RegisterSuspendResumeNotification(IntPtr ptrHwnd, uint intFlags);
    [DllImport("user32.dll")] public static extern bool UnregisterSuspendResumeNotification(IntPtr ptrHandle);
    [DllImport("user32.dll")] public static extern bool GetLastInputInfo(ref LASTINPUTINFO obj);
    [DllImport("user32.dll")] public static extern void keybd_event(byte intKey, byte intScan, uint intFlags, UIntPtr ptrExtra);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] public static extern bool Shell_NotifyIconW(uint intMsg, ref NOTIFYICONDATA obj);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr GetModuleHandleW(string? strName);
}
