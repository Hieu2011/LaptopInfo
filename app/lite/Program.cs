// LaptopCare: cửa sổ đầy đủ vẽ bằng Windows thuần. Author: Nguyễn Trung Hiếu
using System.Diagnostics;
using System.Runtime.InteropServices;
using LaptopCare.Lite.Pages;

namespace LaptopCare.Lite;

internal static class Program
{
    private const string TITLE = "LaptopCare";

    [STAThread]
    private static void Main(string[] args)
    {
        // --page <tên>: mở thẳng 1 trang
        string strPage = args.SkipWhile(a => a != "--page").Skip(1).FirstOrDefault() ?? "";
        using var objMutex = new Mutex(true, "LaptopCare.Lite.Window", out bool boolFirst);
        if (!boolFirst) { ShowExisting(strPage); return; }

        ApplicationConfiguration.Initialize();
        Application.Run(new Shell(TITLE, strPage));
    }

    /// <summary>Tin nhắn báo cửa sổ đang mở chuyển trang; wParam = số thứ tự trang.</summary>
    internal static readonly int PAGE_MESSAGE = (int)RegisterWindowMessageW("LaptopCare.Lite.ShowPage");

    /// <summary>App đang mở sẵn → đưa cửa sổ cũ lên thay vì mở thêm.</summary>
    private static void ShowExisting(string strPage)
    {
        // Tìm theo tiến trình: bảng nhỏ ở khay, thư mục trong Explorer cũng có tiêu đề "LaptopCare"
        foreach (Process objProc in Process.GetProcessesByName("LaptopCare"))
            using (objProc)
            {
                IntPtr ptrHwnd = objProc.Id == Environment.ProcessId ? IntPtr.Zero : objProc.MainWindowHandle;
                if (ptrHwnd == IntPtr.Zero) continue;
                if (IsIconic(ptrHwnd)) ShowWindow(ptrHwnd, 9); // SW_RESTORE
                SetForegroundWindow(ptrHwnd);
                int intPage = Page.IndexOf(strPage);
                if (intPage >= 0) PostMessageW(ptrHwnd, PAGE_MESSAGE, intPage, 0);
            }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern uint RegisterWindowMessageW(string strName);
    [DllImport("user32.dll")] private static extern bool PostMessageW(IntPtr ptrHwnd, int intMsg, IntPtr ptrW, IntPtr ptrL);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr ptrHwnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr ptrHwnd, int intCmd);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr ptrHwnd);
}
