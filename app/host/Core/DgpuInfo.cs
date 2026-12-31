// Card NVIDIA: trạng thái PnP (không đánh thức card) + W, °C, app đang dùng qua nvml.dll khi card thật sự thức. Author: Nguyễn Trung Hiếu
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace LaptopCare.Core;

/// <param name="Power">off = đã ngắt (Eco), sleep = bật nhưng đang ngủ, on = đang thức</param>
internal sealed record DgpuState(string Power, int Problem);
internal sealed record DgpuReading(double? PowerW, int? TempC, int? LimitW = null, int? TargetC = null);

internal static class DgpuInfo
{
    public const string MUTEX = "LaptopCare.Gpu";
    private const string DISPLAY_CLASS = "{4d36e968-e325-11ce-bfc1-08002be10318}";
    private static readonly string[] ARR_GAMES = ["League of Legends", "LeagueClient", "VALORANT-Win64-Shipping", "RiotClientServices"];
    // Tiến trình hệ thống được phép giữ card (danh sách theo G-Helper)
    private static readonly HashSet<string> SET_SYSTEM = new(StringComparer.OrdinalIgnoreCase)
    {
        "dwm", "csrss", "winlogon", "services", "lsass", "smss", "wininit", "svchost", "fontdrvhost", "nvcontainer", "nvdisplay.container",
        "nvsphelper64", "nvwmi64", "explorer", "taskhostw", "sihost", "runtimebroker", "shellexperiencehost", "searchhost", "startmenuexperiencehost",
        "textinputhost", "applicationframehost", "systemsettings", "dllhost", "conhost", "audiodg", "ctfmon", "LaptopCare", "LaptopCare.Agent", "ghelper"
    };

    public static DgpuState GetState()
    {
        if (CM_Get_Device_ID_List_SizeW(out uint intLen, DISPLAY_CLASS, 0x300) != 0 || intLen < 2) return new DgpuState("off", 0);
        var arrIds = new char[intLen];
        if (CM_Get_Device_ID_ListW(DISPLAY_CLASS, arrIds, intLen, 0x300) != 0) return new DgpuState("off", 0);
        string? strId = new string(arrIds).Split('\0').FirstOrDefault(s => s.Contains("VEN_10DE", StringComparison.OrdinalIgnoreCase));
        if (strId == null || CM_Locate_DevNodeW(out uint intNode, strId, 0) != 0) return new DgpuState("off", 0);
        if (CM_Get_DevNode_Status(out uint intStatus, out uint intProblem, intNode, 0) != 0) return new DgpuState("off", 0);
        if ((intStatus & 0x400) != 0 && intProblem != 0) return new DgpuState("on", (int)intProblem); // DN_HAS_PROBLEM
        if ((intStatus & 0x8) == 0) return new DgpuState("off", 0);                                   // chưa DN_STARTED

        var objKey = new DEVPROPKEY { fmtid = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), pid = 32 }; // DEVPKEY_Device_PowerData
        var arrBuf = new byte[256];
        uint intSize = (uint)arrBuf.Length;
        if (CM_Get_DevNode_PropertyW(intNode, ref objKey, out _, arrBuf, ref intSize, 0) != 0) return new DgpuState("on", 0);
        return new DgpuState(BitConverter.ToUInt32(arrBuf, 4) == 1 ? "on" : "sleep", 0); // 1 = D0
    }

    /// <summary>Chỉ gọi khi card đang thức; nạp rồi nhả nvml ngay để card ngủ lại được.</summary>
    public static DgpuReading Read() => WithNvml(objNv =>
    {
        double? dblW = objNv.PowerUsage(objNv.Device, out uint intMw) == 0 && intMw < 200_000 ? Math.Round(intMw / 1000.0, 1) : null;
        int? intT = objNv.Temperature(objNv.Device, 0, out uint intTemp) == 0 ? (int)intTemp : null;
        int? intLimit = objNv.EnforcedLimit(objNv.Device, out uint intMax) == 0 && intMax is > 0 and < 200_000 ? (int)Math.Round(intMax / 1000.0) : null;
        int? intTarget = objNv.Threshold(objNv.Device, 7, out uint intGoal) == 0 && intGoal is > 0 and < 120 ? (int)intGoal : null; // 7 = ngưỡng card bắt đầu tự giảm
        return new DgpuReading(dblW, intT, intLimit, intTarget);
    }) ?? new DgpuReading(null, null);

    /// <summary>App (không tính tiến trình Windows) đang giữ card; null = không hỏi được driver.</summary>
    public static List<string>? GetApps() => GetProcs()?.Values.Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>Như GetApps nhưng kèm Pid.</summary>
    public static Dictionary<int, string>? GetProcs()
    {
        return WithNvml(objNv =>
        {
            var dic = new Dictionary<int, string>();
            foreach (NvProcs fn in new[] { objNv.Graphics, objNv.Compute })
            {
                uint intCount = 64;
                var arr = new NvProc[intCount];
                if (fn(objNv.Device, ref intCount, arr) != 0) return null;
                for (int i = 0; i < intCount; i++)
                {
                    string strName;
                    try { using Process objProc = Process.GetProcessById((int)arr[i].Pid); strName = objProc.ProcessName; }
                    catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) { continue; } // vừa thoát
                    if (!SET_SYSTEM.Contains(strName)) dic[(int)arr[i].Pid] = strName;
                }
            }
            return dic;
        });
    }

    public static List<string> GetGames()
    {
        var lst = new List<string>();
        foreach (string strName in ARR_GAMES)
        {
            Process[] arr = Process.GetProcessesByName(strName);
            if (arr.Length > 0) lst.Add(strName);
            foreach (Process obj in arr) obj.Dispose();
        }
        return lst;
    }

    // Khoá chung: không bao giờ chạm nvml lúc đang đổi Eco/Standard
    private static T? WithNvml<T>(Func<Nvml, T?> fn) where T : class
    {
        using var objMutex = new Mutex(false, MUTEX);
        bool boolOwn = false;
        IntPtr ptrLib = IntPtr.Zero;
        try
        {
            try { boolOwn = objMutex.WaitOne(500); } catch (AbandonedMutexException) { boolOwn = true; }
            if (!boolOwn || !NativeLibrary.TryLoad(Path.Combine(Environment.SystemDirectory, "nvml.dll"), out ptrLib)) return null;
            var objNv = new Nvml(ptrLib);
            if (objNv.Init() != 0) return null;
            try { return objNv.Handle(0, out objNv.Device) == 0 ? fn(objNv) : null; }
            finally { objNv.Shutdown(); }
        }
        catch (EntryPointNotFoundException) { return null; }
        finally
        {
            if (ptrLib != IntPtr.Zero) NativeLibrary.Free(ptrLib);
            if (boolOwn) objMutex.ReleaseMutex();
        }
    }

    private delegate int NvVoid();
    private delegate int NvHandle(uint intIndex, out IntPtr ptrDevice);
    private delegate int NvUint(IntPtr ptrDevice, out uint intValue);
    private delegate int NvTemp(IntPtr ptrDevice, uint intSensor, out uint intValue);
    private delegate int NvProcs(IntPtr ptrDevice, ref uint intCount, [In, Out] NvProc[] arr);

    private sealed class Nvml(IntPtr ptrLib)
    {
        public IntPtr Device;
        public readonly NvVoid Init = Fn<NvVoid>(ptrLib, "nvmlInit_v2");
        public readonly NvVoid Shutdown = Fn<NvVoid>(ptrLib, "nvmlShutdown");
        public readonly NvHandle Handle = Fn<NvHandle>(ptrLib, "nvmlDeviceGetHandleByIndex_v2");
        public readonly NvUint PowerUsage = Fn<NvUint>(ptrLib, "nvmlDeviceGetPowerUsage");
        public readonly NvUint EnforcedLimit = Fn<NvUint>(ptrLib, "nvmlDeviceGetEnforcedPowerLimit");
        public readonly NvTemp Threshold = Fn<NvTemp>(ptrLib, "nvmlDeviceGetTemperatureThreshold");
        public readonly NvTemp Temperature = Fn<NvTemp>(ptrLib, "nvmlDeviceGetTemperature");
        public readonly NvProcs Graphics = Fn<NvProcs>(ptrLib, "nvmlDeviceGetGraphicsRunningProcesses_v3");
        public readonly NvProcs Compute = Fn<NvProcs>(ptrLib, "nvmlDeviceGetComputeRunningProcesses_v3");
        private static T Fn<T>(IntPtr ptr, string strName) where T : Delegate => Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(ptr, strName));
    }

    [StructLayout(LayoutKind.Sequential)] private struct NvProc { public uint Pid; public ulong Memory; public uint GpuInstance, ComputeInstance; }
    [StructLayout(LayoutKind.Sequential)] private struct DEVPROPKEY { public Guid fmtid; public uint pid; }

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] private static extern int CM_Get_Device_ID_List_SizeW(out uint intLen, string strFilter, uint intFlags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] private static extern int CM_Get_Device_ID_ListW(string strFilter, [Out] char[] arr, uint intLen, uint intFlags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] private static extern int CM_Locate_DevNodeW(out uint intNode, string strId, uint intFlags);
    [DllImport("cfgmgr32.dll")] private static extern int CM_Get_DevNode_Status(out uint intStatus, out uint intProblem, uint intNode, uint intFlags);
    [DllImport("cfgmgr32.dll")] private static extern int CM_Get_DevNode_PropertyW(uint intNode, ref DEVPROPKEY objKey, out uint intType, byte[] arr, ref uint intSize, uint intFlags);
}
