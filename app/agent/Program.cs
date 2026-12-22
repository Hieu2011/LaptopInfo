// Chạy nền: icon khay, áp cài đặt máy, phím Fn, ghi nhật ký nhiệt/điện. Author: Nguyễn Trung Hiếu
namespace LaptopCare.Agent;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        using var objMutex = new Mutex(true, "LaptopCare.Agent.Single", out bool boolFirst);
        if (!boolFirst) return;
        using var objWindow = new TrayWindow();
        objWindow.Run();
        GC.KeepAlive(objMutex);
    }
}
