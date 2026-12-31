// Dấu "anh tự thoát phần chạy nền": có dấu thì Windows không tự bật lại. Tắt máy / đăng xuất là mất dấu. Author: Nguyễn Trung Hiếu
using Microsoft.Win32;

namespace LaptopCare.Core;

internal static class AgentOff
{
    private const string KEY = @"Software\LaptopCare.AgentOff"; // khoá tạm, không ghi xuống đĩa

    public static bool IsSet
    {
        get { using RegistryKey? obj = Registry.CurrentUser.OpenSubKey(KEY); return obj != null; }
    }
    public static void Set() { using RegistryKey obj = Registry.CurrentUser.CreateSubKey(KEY, false, RegistryOptions.Volatile); }
    public static void Clear() => Registry.CurrentUser.DeleteSubKey(KEY, false);
}
