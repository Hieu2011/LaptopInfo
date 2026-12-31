// Chạy nền: icon khay, áp cài đặt máy, phím Fn, ghi nhật ký nhiệt/điện. Author: Nguyễn Trung Hiếu
namespace LaptopCare.Agent;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        using var objMutex = new Mutex(true, "LaptopCare.Agent.Single", out bool boolFirst);
        if (!boolFirst || Core.AgentOff.IsSet) return; // đang chạy rồi, hoặc anh đã tự thoát
        using var objWindow = new TrayWindow();
        objWindow.Run();
        GC.KeepAlive(objMutex);
    }
}
