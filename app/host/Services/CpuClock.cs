// Xung CPU trung bình cả máy (khớp ô Speed của Task Manager) và xung tối đa theo Intel công bố. Author: Nguyễn Trung Hiếu
using Microsoft.Win32;

namespace LaptopCare.Services;

internal sealed class CpuClock
{
    private readonly object _objLock = new();
    private Task<(IntPtr Query, IntPtr Counter, double? MaxGHz)>? _objLoad;

    /// <summary>Lấy mẫu gốc. Lần đầu nạp bộ đếm ở luồng phụ vì có lúc >1 giây.</summary>
    public void Take()
    {
        lock (_objLock)
        {
            _objLoad ??= Task.Run(Load);
            if (_objLoad.IsCompletedSuccessfully && _objLoad.Result.Query != IntPtr.Zero) PowerMeter.PdhCollectQueryData(_objLoad.Result.Query);
        }
    }

    /// <summary>Xung từ lần lấy mẫu trước; chưa nạp xong hoặc máy không có bộ đếm thì null.</summary>
    public (double? NowGHz, double? MaxGHz) Get()
    {
        lock (_objLock)
        {
            if (_objLoad is not { IsCompletedSuccessfully: true }) return (null, null);
            (IntPtr ptrQuery, IntPtr ptrCounter, double? dblMax) = _objLoad.Result;
            if (ptrCounter == IntPtr.Zero || PowerMeter.PdhCollectQueryData(ptrQuery) != 0) return (null, dblMax);
            double? dblMHz = PowerMeter.ReadRaw(ptrCounter);
            return (dblMHz is > 0 and < 10_000 ? Math.Round(dblMHz.Value / 1000, 1) : null, dblMax);
        }
    }

    private static (IntPtr, IntPtr, double?) Load()
    {
        double? dblMax = ReadMax();
        if (PowerMeter.PdhOpenQueryW(null, IntPtr.Zero, out IntPtr ptrQuery) != 0) return (IntPtr.Zero, IntPtr.Zero, dblMax);
        if (PowerMeter.PdhAddEnglishCounterW(ptrQuery, @"\Processor Information(_Total)\Actual Frequency", IntPtr.Zero, out IntPtr ptrCounter) != 0) ptrCounter = IntPtr.Zero;
        PowerMeter.PdhCollectQueryData(ptrQuery);
        return (ptrQuery, ptrCounter, dblMax);
    }

    // Windows bật ảo hoá thì che số này của chip, BIOS lại khai 8,5 GHz → lấy theo mã chip; chip lạ thì để trống
    private static double? ReadMax()
    {
        using RegistryKey? objKey = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
        string strName = objKey?.GetValue("ProcessorNameString") as string ?? "";
        return strName.Contains("i7-14650HX", StringComparison.OrdinalIgnoreCase) ? 5.2 : null;
    }
}
