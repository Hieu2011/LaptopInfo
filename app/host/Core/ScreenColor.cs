// Kiểu màu màn laptop: gọi AsusSplendid.exe có sẵn của driver ASUS, chạy xong tự thoát (cùng lệnh G-Helper). Author: Nguyễn Trung Hiếu
using System.Diagnostics;
using Microsoft.Win32;

namespace LaptopCare.Core;

internal static class ScreenColor
{
    public const int DEFAULT = 11;
    private const int EYECARE = 17, INIT = 10, TIMEOUT_MS = 10_000;
    /// <summary>11 mặc định, 13 Vivid, 17 Eyecare, 21 Racing, 22 Scenery, 23 RTS, 24 FPS, 25 Cinema.</summary>
    public static readonly int[] ARR_COLOR = [DEFAULT, 13, EYECARE, 21, 22, 23, 24, 25];

    public static int Get(ControlConfig objCfg) => objCfg.Get("color_mode", DEFAULT) is int i && ARR_COLOR.Contains(i) ? i : DEFAULT;

    public static bool IsSupported => FindExe() != null;

    /// <summary>false khi công cụ ASUS từ chối (đã trả về màu mặc định).</summary>
    public static bool Apply(int intColor)
    {
        if (FindExe() is not string strExe || !ARR_COLOR.Contains(intColor)) return false;
        string strArgs = $"{intColor} 0 {(intColor == EYECARE ? 4 : 50)}"; // Eyecare: mức 4, còn lại: độ ấm trung tính
        string strOut = Run(strExe, strArgs);
        if (IsNotReady(strOut)) // lần đầu cần khởi tạo
        {
            Run(strExe, INIT.ToString());
            strOut = Run(strExe, strArgs);
        }
        if (!IsNotReady(strOut) && !strOut.Contains("return code: -1")) return true;
        if (intColor != DEFAULT) Run(strExe, $"{DEFAULT} 0 50");
        return false;
    }

    private static bool IsNotReady(string strOut) => strOut.Length == 0 || strOut.Contains("file not exist") || strOut.Contains("Visual is disabled");

    // Nằm cạnh driver ASUS đang dùng, đường dẫn đổi theo bản driver
    private static string? FindExe()
    {
        string? strSys = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\ATKWMIACPIIO", "ImagePath", null) as string;
        if (string.IsNullOrEmpty(strSys)) return null;
        string strWin = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        strSys = strSys.Replace(@"\SystemRoot", strWin, StringComparison.OrdinalIgnoreCase).Replace(@"\??\", "");
        string strExe = Path.Combine(Path.GetDirectoryName(strSys) ?? "", "AsusSplendid.exe");
        return Path.IsPathFullyQualified(strExe) && File.Exists(strExe) ? strExe : null;
    }

    private static string Run(string strExe, string strArgs)
    {
        using Process? objProc = Process.Start(new ProcessStartInfo(strExe, strArgs)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, WorkingDirectory = Path.GetDirectoryName(strExe)
        });
        if (objProc == null) return "";
        Task<string> objRead = objProc.StandardOutput.ReadToEndAsync();
        if (objProc.WaitForExit(TIMEOUT_MS)) return objRead.Wait(1000) ? objRead.Result.Trim() : "";
        objProc.Kill();
        throw new TimeoutException("Công cụ màu của ASUS không trả lời");
    }
}
