// Trạng thái máy cho trang Tổng quan: G-Helper, GPU, nhiệt, quạt, RAM, CPU, ổ đĩa. Author: Nguyễn Trung Hiếu
using System.Diagnostics;
using System.Management;
using System.Runtime.InteropServices;
using System.Text.Json;
using LaptopCare.Core;

namespace LaptopCare.Services;

public sealed record GHelperState(bool Found, int? ChargeLimit, string? PerformanceMode, string? GpuModeSetting);
public sealed record GpuState(bool DgpuActive, string? DgpuName, string? DgpuStatus, string? IgpuName);
public sealed record DiskState(string Name, string? Label, double TotalGB, double FreeGB, double FreePercent);
public sealed record SensorState(int? CpuTempC, int? GpuTempC, int? CpuFanRpm, int? GpuFanRpm, bool AcpiAvailable);
public sealed record MemoryState(double TotalGB, double UsedGB, double UsedPercent);
public sealed record OverviewInfo(
    string Time, GHelperState GHelper, GpuState Gpu, SensorState Sensors, MemoryState Memory,
    double? CpuLoadPercent, List<DiskState> Disks, List<string> GamesRunning, BatteryLive Battery, PowerState Power);

public sealed class SystemService : IDisposable
{
    private static readonly string[] ARR_GAME_PROCESSES = ["League of Legends", "LeagueClient", "VALORANT-Win64-Shipping", "RiotClientServices", "RiotClientUx"];
    private readonly AsusAcpi _objAcpi = new();
    private readonly Lazy<PowerMeter> _objPower = new(() => new PowerMeter()); // nạp bộ đếm có lúc >1 giây, không tạo ở luồng cửa sổ
    private readonly object _objCpuLock = new();
    private ulong _intLastIdle, _intLastTotal;
    private long _intGpuAt = -10_000;
    private int? _intGpuTemp;

    public GHelperState GetGHelper()
    {
        ControlConfig objCfg = ControlConfig.Load();
        if (objCfg.Enabled) // LaptopCare đang điều khiển
            return new GHelperState(true, objCfg.ChargeFull ? 100 : objCfg.ChargeLimit, MachineControl.ARR_MODE[objCfg.Mode(PowerPlan.IsAc())],
                _objAcpi.DeviceGet(0x00090020) switch { 1 => "Eco", 0 => "Standard", _ => null });
        string strFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GHelper", "config.json");
        if (!File.Exists(strFile)) return new GHelperState(false, null, null, null);
        try
        {
            using var objFs = new FileStream(strFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using JsonDocument objDoc = JsonDocument.Parse(objFs);
            JsonElement objRoot = objDoc.RootElement;
            int? intLimit = GetInt(objRoot, "charge_limit");
            string? strPerf = GetInt(objRoot, "performance_mode") switch { 0 => "Balanced", 1 => "Turbo", 2 => "Silent", null => null, var v => $"Custom {v}" };
            string? strGpu = GetInt(objRoot, "gpu_mode") switch { 0 => "Eco", 1 => "Standard", 2 => "Ultimate", 3 => "Optimized", null => null, var v => $"Mode {v}" };
            return new GHelperState(true, intLimit, strPerf, strGpu);
        }
        catch (Exception ex) when (ex is IOException or JsonException) { return new GHelperState(true, null, null, null); }
    }

    /// <summary>Chỉ đọc danh sách PnP (không gọi driver NVIDIA) → không đánh thức card ở Eco.</summary>
    public GpuState GetGpu()
    {
        string? strDName = null, strDStatus = null, strIName = null;
        bool boolActive = false;
        try
        {
            using var objSearcher = new ManagementObjectSearcher("SELECT Name, Status, ConfigManagerErrorCode FROM Win32_PnPEntity WHERE PNPClass = 'Display'");
            foreach (ManagementObject objRow in objSearcher.Get())
            {
                string strName = objRow["Name"]?.ToString() ?? "";
                if (strName.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase))
                {
                    strDName = strName;
                    strDStatus = objRow["Status"]?.ToString();
                    boolActive = strDStatus == "OK" && Convert.ToUInt32(objRow["ConfigManagerErrorCode"] ?? 0u) == 0;
                }
                else strIName ??= strName;
            }
        }
        catch (ManagementException) { }
        return new GpuState(boolActive, strDName, strDStatus ?? "Đã ngắt (Eco)", strIName);
    }

    public SensorState GetSensors(bool boolDgpuActive)
    {
        if (!_objAcpi.IsOpen) return new SensorState(null, null, null, null, false);
        int? intCpu = Valid(_objAcpi.DeviceGet(AsusAcpi.TEMP_CPU), 1, 120);
        int? intGpu = boolDgpuActive ? Valid(_objAcpi.DeviceGet(AsusAcpi.TEMP_GPU), 1, 120) ?? GpuTempNvml() : null;
        return new SensorState(intCpu, intGpu, FanRpm(_objAcpi.DeviceGet(AsusAcpi.FAN_CPU)), FanRpm(_objAcpi.DeviceGet(AsusAcpi.FAN_GPU)), true);
    }

    // FX608 không trả nhiệt GPU qua ACPI → hỏi driver khi card đang thức, nhớ 10 giây
    private int? GpuTempNvml()
    {
        if (Environment.TickCount64 - _intGpuAt < 10_000) return _intGpuTemp;
        _intGpuAt = Environment.TickCount64;
        return _intGpuTemp = DgpuInfo.GetState() is { Power: "on", Problem: 0 } ? DgpuInfo.Read().TempC : null;
    }

    public MemoryState GetMemory()
    {
        var objStatus = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
        if (!GlobalMemoryStatusEx(ref objStatus)) return new MemoryState(0, 0, 0);
        double dblTotal = objStatus.ullTotalPhys / 1073741824.0;
        double dblUsed = (objStatus.ullTotalPhys - objStatus.ullAvailPhys) / 1073741824.0;
        return new MemoryState(Math.Round(dblTotal, 1), Math.Round(dblUsed, 1), Math.Round(dblUsed * 100 / dblTotal, 1));
    }

    /// <summary>% CPU từ lần gọi trước (GetSystemTimes), lần đầu trả null.</summary>
    public double? GetCpuLoad()
    {
        if (!GetSystemTimes(out long intIdle, out long intKernel, out long intUser)) return null;
        ulong intTotal = (ulong)(intKernel + intUser);
        lock (_objCpuLock)
        {
            double? dblLoad = null;
            if (_intLastTotal > 0 && intTotal > _intLastTotal)
                dblLoad = Math.Round(100.0 * (1 - (double)((ulong)intIdle - _intLastIdle) / (intTotal - _intLastTotal)), 1);
            _intLastIdle = (ulong)intIdle;
            _intLastTotal = intTotal;
            return dblLoad;
        }
    }

    public static List<DiskState> GetDisks() =>
        DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady)
            .Select(d => new DiskState(d.Name.TrimEnd('\\'), d.VolumeLabel, Math.Round(d.TotalSize / 1073741824.0, 1),
                Math.Round(d.AvailableFreeSpace / 1073741824.0, 1), Math.Round(d.AvailableFreeSpace * 100.0 / d.TotalSize, 1)))
            .ToList();

    public static List<string> GetGamesRunning()
    {
        var lst = new List<string>();
        foreach (string strName in ARR_GAME_PROCESSES)
        {
            Process[] arrProc = Process.GetProcessesByName(strName);
            if (arrProc.Length > 0) lst.Add(strName);
            foreach (Process objProc in arrProc) objProc.Dispose();
        }
        return lst;
    }

    public OverviewInfo GetOverview(BatteryLive objBattery)
    {
        GpuState objGpu = GetGpu();
        return new OverviewInfo(DateTime.Now.ToString("HH:mm:ss"), GetGHelper(), objGpu, GetSensors(objGpu.DgpuActive),
            GetMemory(), GetCpuLoad(), GetDisks(), GetGamesRunning(), objBattery, _objPower.Value.Get());
    }

    /// <summary>Nạp trước bộ đếm công suất ở luồng phụ.</summary>
    public void WarmPower() => _ = _objPower.Value;

    public void Dispose()
    {
        _objAcpi.Dispose();
        if (_objPower.IsValueCreated) _objPower.Value.Dispose();
    }

    private static int? GetInt(JsonElement objRoot, string strKey) =>
        objRoot.TryGetProperty(strKey, out JsonElement objValue) && objValue.ValueKind == JsonValueKind.Number ? objValue.GetInt32() : null;

    private static int? Valid(int? intValue, int intMin, int intMax) => intValue >= intMin && intValue <= intMax ? intValue : null;

    // DSTS quạt trả đơn vị 100 RPM (như G-Helper); âm → không đọc được
    internal static int? FanRpm(int? intRaw)
    {
        if (intRaw == null) return null;
        int intValue = intRaw.Value < 0 ? intRaw.Value + 65536 : intRaw.Value;
        return intValue is > 0 and < 200 ? intValue * 100 : intValue == 0 ? 0 : null;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength, dwMemoryLoad;
        public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll")] private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX objStatus);
    [DllImport("kernel32.dll")] private static extern bool GetSystemTimes(out long intIdle, out long intKernel, out long intUser);
}
