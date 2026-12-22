// Windows power mode + CPU boost (powrprof), không cần admin. Author: Nguyễn Trung Hiếu
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace LaptopCare.Core;

internal static class PowerPlan
{
    private static readonly Guid GUID_CPU = new("54533251-82be-4824-96c1-47b60b740d00");
    private static readonly Guid GUID_BOOST = new("be337238-0d82-4146-a960-4f3749d470c7");
    // 0 = tiết kiệm, 1 = cân bằng, 2 = hiệu năng cao
    private static readonly Guid[] ARR_OVERLAY =
    [
        new("961cc777-2547-4f9d-8174-7d86181b8a7a"), Guid.Empty, new("ded574b5-45a0-4f42-8737-46345c09c238")
    ];

    public static bool IsAc()
    {
        GetSystemPowerStatus(out SYSTEM_POWER_STATUS objStatus);
        return objStatus.ACLineStatus == 1;
    }

    public static int GetOverlay() =>
        PowerGetEffectiveOverlayScheme(out Guid objGuid) == 0 ? Array.IndexOf(ARR_OVERLAY, objGuid) : -1;

    /// <summary>GUID power mode → 0/1/2, -1 nếu lạ.</summary>
    public static int OverlayIndex(string? strGuid) => Guid.TryParse(strGuid, out Guid objGuid) ? Array.IndexOf(ARR_OVERLAY, objGuid) : -1;

    public static void SetOverlay(int intIndex)
    {
        if (intIndex < 0 || intIndex >= ARR_OVERLAY.Length || GetOverlay() == intIndex) return;
        // Đang Battery Saver → để Windows tự quản
        if (Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\Power", "EnergySaverState", null) is 1) return;
        PowerSetActiveOverlayScheme(ARR_OVERLAY[intIndex]);
    }

    public static int GetBoost()
    {
        Guid? objScheme = ActiveScheme();
        if (objScheme == null) return -1;
        Guid objS = objScheme.Value, objC = GUID_CPU, objB = GUID_BOOST;
        return PowerReadACValueIndex(IntPtr.Zero, ref objS, ref objC, ref objB, out uint intValue) == 0 ? (int)intValue : -1;
    }

    /// <summary>0 tắt · 1 bật · 2 aggressive · 3 efficient enabled · 4 efficient aggressive</summary>
    public static void SetBoost(int intBoost)
    {
        if (intBoost is < 0 or > 4 || GetBoost() == intBoost || ActiveScheme() is not Guid objS) return;
        Guid objC = GUID_CPU, objB = GUID_BOOST;
        PowerWriteACValueIndex(IntPtr.Zero, ref objS, ref objC, ref objB, (uint)intBoost);
        PowerWriteDCValueIndex(IntPtr.Zero, ref objS, ref objC, ref objB, (uint)intBoost);
        PowerSetActiveScheme(IntPtr.Zero, ref objS);
    }

    private static Guid? ActiveScheme()
    {
        if (PowerGetActiveScheme(IntPtr.Zero, out IntPtr ptr) != 0) return null;
        try { return Marshal.PtrToStructure<Guid>(ptr); }
        finally { LocalFree(ptr); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SYSTEM_POWER_STATUS { public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag; public int BatteryLifeTime, BatteryFullLifeTime; }

    [DllImport("kernel32.dll")] private static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS objStatus);
    [DllImport("kernel32.dll")] private static extern IntPtr LocalFree(IntPtr ptr);
    [DllImport("powrprof.dll")] private static extern uint PowerGetEffectiveOverlayScheme(out Guid objGuid);
    [DllImport("powrprof.dll")] private static extern uint PowerSetActiveOverlayScheme(Guid objGuid);
    [DllImport("powrprof.dll")] private static extern uint PowerGetActiveScheme(IntPtr ptrRoot, out IntPtr ptrGuid);
    [DllImport("powrprof.dll")] private static extern uint PowerSetActiveScheme(IntPtr ptrRoot, ref Guid objScheme);
    [DllImport("powrprof.dll")] private static extern uint PowerReadACValueIndex(IntPtr ptrRoot, ref Guid objScheme, ref Guid objSub, ref Guid objSetting, out uint intValue);
    [DllImport("powrprof.dll")] private static extern uint PowerWriteACValueIndex(IntPtr ptrRoot, ref Guid objScheme, ref Guid objSub, ref Guid objSetting, uint intValue);
    [DllImport("powrprof.dll")] private static extern uint PowerWriteDCValueIndex(IntPtr ptrRoot, ref Guid objScheme, ref Guid objSub, ref Guid objSetting, uint intValue);
}
