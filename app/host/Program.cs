// LaptopCare — tool chăm laptop 10 năm. Author: Nguyễn Trung Hiếu
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace LaptopCare;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        // --probe <file>: ghi JSON số liệu ra file để kiểm tra không cần giao diện
        if (args.Length == 2 && args[0] == "--probe")
        {
            using var objBridge = new Bridge();
            Thread.Sleep(1000); // cho bộ đếm công suất có khoảng lấy mẫu
            object? objOverview = objBridge.Dispatch("overview.get", false).GetAwaiter().GetResult();
            object? objBattery = objBridge.Dispatch("battery.get", false).GetAwaiter().GetResult();
            File.WriteAllText(args[1], JsonSerializer.Serialize(new { overview = objOverview, battery = objBattery },
                new JsonSerializerOptions(Bridge.JSON) { WriteIndented = true }));
            return;
        }

        using var objMutex = new Mutex(true, "LaptopCare.Window", out bool boolFirst);
        if (!boolFirst) { ShowExisting(args is ["--page", "apps"]); return; }

        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
    }

    /// <summary>Tin nhắn báo cửa sổ đang mở chuyển sang trang "App đang chạy".</summary>
    internal static int AppsMessage() => (int)RegisterWindowMessageW("LaptopCare.ShowApps");

    /// <summary>App đang mở sẵn → đưa cửa sổ cũ lên thay vì mở thêm.</summary>
    private static void ShowExisting(bool boolApps)
    {
        foreach (Process objProc in Process.GetProcessesByName("LaptopCare"))
            using (objProc)
            {
                IntPtr ptrHwnd = objProc.Id == Environment.ProcessId ? IntPtr.Zero : objProc.MainWindowHandle;
                if (ptrHwnd == IntPtr.Zero) continue;
                if (IsIconic(ptrHwnd)) ShowWindow(ptrHwnd, 9); // SW_RESTORE
                SetForegroundWindow(ptrHwnd);
                if (boolApps) PostMessageW(ptrHwnd, AppsMessage(), 0, 0);
            }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern uint RegisterWindowMessageW(string strName);
    [DllImport("user32.dll")] private static extern bool PostMessageW(IntPtr ptrHwnd, int intMsg, IntPtr ptrW, IntPtr ptrL);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr ptrHwnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr ptrHwnd, int intCmd);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr ptrHwnd);
}
