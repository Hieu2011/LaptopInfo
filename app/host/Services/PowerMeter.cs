// Công suất CPU từ bộ đếm Windows "Energy Meter" (Intel RAPL) qua PDH, không cần admin/driver. Author: Nguyễn Trung Hiếu
using System.Runtime.InteropServices;

namespace LaptopCare.Services;

public sealed record PowerState(double? CpuPackageW, double? CpuCoresW, double? IgpuW);

public sealed class PowerMeter : IDisposable
{
    private const uint PDH_FMT_DOUBLE = 0x00000200;
    private readonly object _objLock = new();
    private IntPtr _ptrQuery;
    private readonly IntPtr _ptrPkg, _ptrCores, _ptrIgpu;

    public PowerMeter()
    {
        if (PdhOpenQueryW(null, IntPtr.Zero, out _ptrQuery) != 0) { _ptrQuery = IntPtr.Zero; return; }
        _ptrPkg = Add(@"\Energy Meter(RAPL_Package0_PKG)\Power");
        _ptrCores = Add(@"\Energy Meter(RAPL_Package0_PP0)\Power");
        _ptrIgpu = Add(@"\Energy Meter(RAPL_Package0_PP1)\Power");
        PdhCollectQueryData(_ptrQuery); // mẫu gốc: bộ đếm cần 2 lần lấy mẫu mới ra số
    }

    public PowerState Get()
    {
        lock (_objLock)
        {
            if (_ptrQuery == IntPtr.Zero || PdhCollectQueryData(_ptrQuery) != 0) return new PowerState(null, null, null);
            return new PowerState(Read(_ptrPkg), Read(_ptrCores), Read(_ptrIgpu));
        }
    }

    public void Dispose()
    {
        lock (_objLock)
        {
            if (_ptrQuery != IntPtr.Zero) PdhCloseQuery(_ptrQuery);
            _ptrQuery = IntPtr.Zero;
        }
    }

    private IntPtr Add(string strPath) =>
        PdhAddEnglishCounterW(_ptrQuery, strPath, IntPtr.Zero, out IntPtr ptrCounter) == 0 ? ptrCounter : IntPtr.Zero;

    // Bộ đếm trả mW → W, làm tròn 1 số lẻ
    private static double? Read(IntPtr ptrCounter) => ReadRaw(ptrCounter) / 1000.0 is double dblW and >= 0 and < 500 ? Math.Round(dblW, 1) : null;

    internal static double? ReadRaw(IntPtr ptrCounter) =>
        ptrCounter != IntPtr.Zero && PdhGetFormattedCounterValue(ptrCounter, PDH_FMT_DOUBLE, out _, out PDH_FMT_COUNTERVALUE objValue) == 0 && objValue.CStatus == 0 ? objValue.DoubleValue : null;

    [StructLayout(LayoutKind.Explicit)]
    private struct PDH_FMT_COUNTERVALUE
    {
        [FieldOffset(0)] public uint CStatus;
        [FieldOffset(8)] public double DoubleValue;
    }

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] internal static extern uint PdhOpenQueryW(string? strDataSource, IntPtr ptrUserData, out IntPtr ptrQuery);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] internal static extern uint PdhAddEnglishCounterW(IntPtr ptrQuery, string strPath, IntPtr ptrUserData, out IntPtr ptrCounter);
    [DllImport("pdh.dll")] internal static extern uint PdhCollectQueryData(IntPtr ptrQuery);
    [DllImport("pdh.dll")] private static extern uint PdhGetFormattedCounterValue(IntPtr ptrCounter, uint intFormat, out uint intType, out PDH_FMT_COUNTERVALUE objValue);
    [DllImport("pdh.dll")] private static extern uint PdhCloseQuery(IntPtr ptrQuery);
}
