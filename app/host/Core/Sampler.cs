// Lấy mẫu nhiệt/điện nhẹ (không WMI): ACPI, RAPL, pin, card NVIDIA. Author: Nguyễn Trung Hiếu
using System.Runtime.InteropServices;
using LaptopCare.Services;
using PowerState = LaptopCare.Services.PowerState;

namespace LaptopCare.Core;

internal sealed class Sampler(AsusAcpi objAcpi) : IDisposable
{
    public const double ADAPTER_EFFICIENCY = 0.9; // sạc hao ~10%
    private const double DEFAULT_REST_W = 12;     // màn, RAM, SSD, quạt… tới khi học được từ lúc chạy pin
    private readonly PowerMeter _objPower = new();
    private long _intIdle, _intTotal;

    /// <param name="dblRest">W phần còn lại đã học (cấu hình rest_dw / 10)</param>
    public LogRow Take(double? dblRest)
    {
        PowerState objPower = _objPower.Get();
        DgpuState objGpu = DgpuInfo.GetState();
        DgpuReading objRead = objGpu is { Power: "on", Problem: 0 } ? DgpuInfo.Read() : new DgpuReading(null, null);
        SYSTEM_BATTERY_STATE objBat = default;
        _ = CallNtPowerInformation(5, IntPtr.Zero, 0, ref objBat, (uint)Marshal.SizeOf<SYSTEM_BATTERY_STATE>());
        // Rate có dấu: dương = sạc, âm = xả; 0x80000000 = không rõ
        double dblRate = objBat.Rate == unchecked((int)0x80000000) ? 0 : objBat.Rate / 1000.0;
        double dblCharge = objBat.AcOnLine != 0 && dblRate > 0 ? dblRate : 0, dblDischarge = dblRate < 0 ? -dblRate : 0;
        double dblKnown = (objPower.CpuPackageW ?? 0) + (objRead.PowerW ?? 0);
        // Cắm điện mà pin vẫn xả = pin gánh bớt, trừ khỏi phần lấy từ ổ
        double dblWall = objBat.AcOnLine != 0 ? Math.Max(0, dblKnown + (dblRest ?? DEFAULT_REST_W) + dblCharge - dblDischarge) / ADAPTER_EFFICIENCY : 0;
        int? intCpu = objAcpi.DeviceGet(AsusAcpi.TEMP_CPU);
        return new LogRow(DateTime.Now, objBat.AcOnLine != 0,
            objBat.MaxCapacity > 0 ? Math.Round(objBat.RemainingCapacity * 100.0 / objBat.MaxCapacity, 1) : null,
            intCpu is > 0 and < 120 ? intCpu : null, objRead.TempC, objPower.CpuPackageW, objRead.PowerW,
            dblCharge, dblDischarge, Math.Round(dblWall, 1), CpuLoad(), objGpu.Power switch { "off" => 0, "sleep" => 1, _ => 2 });
    }

    /// <summary>Lúc chạy pin: W xả = cả máy → suy ra phần không đo được, học dần 10% mỗi phút.</summary>
    public static double? LearnRest(LogRow objRow, double? dblRest)
    {
        if (objRow.Ac || objRow.DischargeW <= 0 || objRow.CpuW == null) return null;
        double dblNow = objRow.DischargeW - objRow.CpuW.Value - (objRow.GpuW ?? 0);
        if (dblNow is < 2 or > 40) return null;
        return dblRest == null ? dblNow : dblRest.Value * 0.9 + dblNow * 0.1;
    }

    private double? CpuLoad()
    {
        if (!GetSystemTimes(out long intIdle, out long intKernel, out long intUser)) return null;
        long intTotal = intKernel + intUser, intDt = intTotal - _intTotal, intDi = intIdle - _intIdle;
        bool boolFirst = _intTotal == 0;
        (_intIdle, _intTotal) = (intIdle, intTotal);
        return boolFirst || intDt <= 0 ? null : Math.Round(Math.Clamp(100.0 * (1 - (double)intDi / intDt), 0, 100), 1);
    }

    public void Dispose() => _objPower.Dispose();

    [StructLayout(LayoutKind.Sequential)]
    private struct SYSTEM_BATTERY_STATE
    {
        public byte AcOnLine, BatteryPresent, Charging, Discharging, S1, S2, S3, Tag;
        public uint MaxCapacity, RemainingCapacity;
        public int Rate;
        public uint EstimatedTime, DefaultAlert1, DefaultAlert2;
    }

    [DllImport("powrprof.dll")] private static extern int CallNtPowerInformation(int intLevel, IntPtr ptrIn, uint intIn, ref SYSTEM_BATTERY_STATE objOut, uint intOut);
    [DllImport("kernel32.dll")] private static extern bool GetSystemTimes(out long intIdle, out long intKernel, out long intUser);
}
