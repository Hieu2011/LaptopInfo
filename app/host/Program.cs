// LaptopCare — tool chăm laptop 10 năm. Author: Nguyễn Trung Hiếu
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

        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
    }
}
