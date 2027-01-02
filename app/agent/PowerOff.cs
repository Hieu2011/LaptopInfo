// Nút Tắt máy: nhờ từng app đóng, kiểm lại đã đóng hết rồi mới tắt. Không tự buộc tắt app còn hỏi lưu file. Author: Nguyễn Trung Hiếu
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using LaptopCare.Core;
using static LaptopCare.Agent.Win32;

namespace LaptopCare.Agent;

internal static class PowerOff
{
    private const int CLOSE_MS = 20_000, EXIT_MS = 5_000, STEP_MS = 300;
    private static readonly HashSet<string> SET_SHELL = ["Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "Windows.UI.Core.CoreWindow"];

    internal sealed record Win(IntPtr Hwnd, int Pid, string Class, string Title);

    /// <summary>Đóng mọi cửa sổ app và game. Trả tên app còn mở, rỗng = đã đóng hết.</summary>
    /// <param name="fnPick">Chỉ xét các cửa sổ này (để thử); null = tất cả</param>
    public static List<string> CloseAll(Func<Win, bool>? fnPick = null)
    {
        List<Win> Find() => [.. Windows().Where(w => fnPick?.Invoke(w) ?? true)];
        Task<GameResult>? objGame = fnPick == null ? Task.Run(GameCloser.Close) : null;
        List<Win> lst = Find();
        List<Process> lstProcs = Procs(lst);
        foreach (Win w in lst) PostMessageW(w.Hwnd, WM_CLOSE, 0, 0);

        Wait(CLOSE_MS, () => Find().Count == 0);
        string strGame = objGame?.Result.Left ?? "";
        if (Find().Count == 0) Wait(EXIT_MS, () => lstProcs.TrueForAll(IsGone)); // cửa sổ mất rồi nhưng app có thể còn đang ghi file
        foreach (Process p in lstProcs) p.Dispose();

        List<string> lstLeft = [.. Find().Select(NameOf)];
        if (strGame.Length > 0) lstLeft.Add(strGame);
        return [.. lstLeft.Distinct()];
    }

    /// <summary>App chạy ẩn ở khay do Windows tự đóng. boolForce: bỏ qua cả app đang hỏi lưu file.</summary>
    public static void Shutdown(bool boolForce)
    {
        EnableRight();
        // POWEROFF + FORCE hoặc FORCEIFHUNG (chỉ bỏ qua app bị treo); lý do: có chủ ý
        if (!ExitWindowsEx(0x8u | (boolForce ? 0x4u : 0x10u), 0x80000000)) throw new Win32Exception();
    }

    // Cửa sổ app như trong Alt+Tab, bỏ taskbar, màn nền, cửa sổ phụ
    internal static List<Win> Windows()
    {
        var lst = new List<Win>();
        EnumWindows((h, _) =>
        {
            if (!IsWindowVisible(h)) return true;
            long intEx = GetWindowLongPtrW(h, -20);
            bool boolApp = (intEx & 0x40000) != 0; // APPWINDOW
            if (!boolApp && ((intEx & (0x80 | 0x08000000)) != 0 || GetWindow(h, 4) != IntPtr.Zero)) return true; // TOOLWINDOW, NOACTIVATE, có chủ
            if (DwmGetWindowAttribute(h, 14, out int intCloaked, 4) == 0 && intCloaked != 0) return true; // app UWP đang ngủ
            var sb = new StringBuilder(256);
            if (GetWindowTextW(h, sb, sb.Capacity) == 0) return true;
            string strTitle = sb.ToString();
            GetClassNameW(h, sb, sb.Capacity);
            GetWindowThreadProcessId(h, out int intPid);
            if (intPid != Environment.ProcessId && !SET_SHELL.Contains(sb.ToString())) lst.Add(new Win(h, intPid, sb.ToString(), strTitle));
            return true;
        }, IntPtr.Zero);
        return lst;
    }

    internal static string NameOf(Win w)
    {
        if (w.Class is "CabinetWClass" or "ApplicationFrameWindow") return w.Title; // thư mục, app của Windows
        try
        {
            using Process p = Process.GetProcessById(w.Pid);
            try { if (p.MainModule?.FileVersionInfo.FileDescription?.Trim() is { Length: > 0 and <= 40 } s) return s; }
            catch (Win32Exception) { } // chạy quyền admin, không đọc được
            return p.ProcessName;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) { return w.Title; }
    }

    // Bỏ tiến trình của Windows giữ cửa sổ hộ app khác: không bao giờ thoát
    private static List<Process> Procs(List<Win> lst)
    {
        var lstProcs = new List<Process>();
        foreach (int intPid in lst.Where(w => w.Class is not ("CabinetWClass" or "ApplicationFrameWindow")).Select(w => w.Pid).Distinct())
            try { lstProcs.Add(Process.GetProcessById(intPid)); }
            catch (ArgumentException) { }
        return lstProcs;
    }

    private static bool IsGone(Process p)
    {
        try { return p.HasExited; }
        catch (Win32Exception) { return true; } // không có quyền xem → khỏi chờ
    }

    private static void Wait(int intMs, Func<bool> fnDone)
    {
        long intEnd = Environment.TickCount64 + intMs;
        while (!fnDone() && Environment.TickCount64 < intEnd) Thread.Sleep(STEP_MS);
    }

    // Windows bắt bật quyền tắt máy trước khi gọi
    internal static void EnableRight()
    {
        if (!OpenProcessToken(-1, 0x20 | 0x8, out IntPtr ptrToken)) throw new Win32Exception();
        try
        {
            var obj = new TOKEN_PRIVILEGE { Count = 1, Attributes = 2 };
            if (!LookupPrivilegeValueW(null, "SeShutdownPrivilege", out obj.Luid)) throw new Win32Exception();
            if (!AdjustTokenPrivileges(ptrToken, false, ref obj, 0, IntPtr.Zero, IntPtr.Zero) || Marshal.GetLastWin32Error() != 0) throw new Win32Exception();
        }
        finally { CloseHandle(ptrToken); }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)] private struct TOKEN_PRIVILEGE { public uint Count; public long Luid; public uint Attributes; }
    private delegate bool EnumProc(IntPtr ptrHwnd, IntPtr ptrParam);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc fn, IntPtr ptrParam);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr ptrHwnd);
    [DllImport("user32.dll")] private static extern long GetWindowLongPtrW(IntPtr ptrHwnd, int intIndex);
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr ptrHwnd, uint intCmd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowTextW(IntPtr ptrHwnd, StringBuilder sb, int intMax);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassNameW(IntPtr ptrHwnd, StringBuilder sb, int intMax);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr ptrHwnd, out int intPid);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr ptrHwnd, int intAttr, out int intValue, int intSize);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool ExitWindowsEx(uint intFlags, uint intReason);
    [DllImport("advapi32.dll", SetLastError = true)] private static extern bool OpenProcessToken(IntPtr ptrProcess, uint intAccess, out IntPtr ptrToken);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool LookupPrivilegeValueW(string? strSystem, string strName, out long intLuid);
    [DllImport("advapi32.dll", SetLastError = true)] private static extern bool AdjustTokenPrivileges(IntPtr ptrToken, bool boolOff, ref TOKEN_PRIVILEGE obj, uint intLen, IntPtr ptrOld, IntPtr ptrLen);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr ptr);
}
