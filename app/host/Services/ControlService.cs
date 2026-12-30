// Trang Điều khiển máy: đọc/ghi cài đặt, chuyển quyền giữa G-Helper và LaptopCare. Author: Nguyễn Trung Hiếu
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using LaptopCare.Core;

namespace LaptopCare.Services;

public sealed record ModeSetting(int Mode, string Name, int Boost, int WinPower, int Watt);
public sealed record ControlInfo(
    bool Supported, bool Enabled, bool GHelperRunning, bool GHelperFound, bool AgentRunning, bool CanControl, bool Ac,
    int Mode, int ChargeLimit, bool ChargeFull, int Keyboard, int KeyboardTimeout, int KeyboardEffect, string KeyboardColor, bool FnLock, bool FnLockOk,
    bool? Overdrive, int? ScreenHz, List<int> ScreenHzList, bool? Eco, string GpuPower, int GpuProblem, string? GpuBlock,
    List<ModeSetting> Modes, int CurrentBoost, int CurrentWinPower, int MinWatt, int MaxWatt);

public sealed record FanLine(int[] Factory, int[] Cooler, int[] Custom, int[] Min);
public sealed record FanMode(int Mode, string Name, int Kind, FanLine Cpu, FanLine Gpu);
public sealed record FanInfo(bool Supported, bool CanControl, bool Guarded, bool Locked, int Mode, int[] Temps, List<FanMode> Modes, int? CpuC, int? GpuC, int? CpuRpm, int? GpuRpm);

internal sealed class ControlService(AsusAcpi objAcpi)
{
    private const string GH_TASK = "GHelper";
    private readonly MachineControl _objControl = new(objAcpi) { HasFanGuard = () => AgentLink.IsRunning };
    private Dictionary<int, (FanFactory Cpu, FanFactory Gpu)>? _dicFan;
    private long _intGpuAt = -60_000;
    private int? _intGpuC;
    private readonly object _objLock = new();

    /// <summary>Cấu hình đang có hiệu lực: của LaptopCare, hoặc đọc từ G-Helper khi G-Helper còn điều khiển.</summary>
    public static ControlConfig Effective()
    {
        ControlConfig objCfg = ControlConfig.Load();
        if (!objCfg.Enabled) ImportGHelper(objCfg);
        return objCfg;
    }

    public ControlInfo Get()
    {
        ControlConfig objCfg = Effective();
        bool boolAc = PowerPlan.IsAc(), boolGh = MachineControl.IsGHelperRunning();
        string? strScreen = LaptopScreen.Find();
        DgpuState objGpu = DgpuInfo.GetState();
        bool? boolEco = _objControl.GetEco();
        return new ControlInfo(objAcpi.IsOpen, objCfg.Enabled, boolGh, File.Exists(GHelperFile), AgentLink.IsRunning, objCfg.Enabled && !boolGh, boolAc,
            objCfg.Mode(boolAc), objCfg.ChargeLimit, objCfg.ChargeFull, objCfg.Keyboard(boolAc), objCfg.Get("kbd_timeout", 15), objCfg.Get("kbd_effect", 0),
            $"#{objCfg.Get("kbd_color", 0xFFFFFF) & 0xFFFFFF:x6}", objCfg.Get("fn_lock", 0) == 1, MachineControl.IsFnLockOk(objCfg),
            _objControl.GetOverdrive(), strScreen == null ? null : LaptopScreen.GetHz(strScreen), strScreen == null ? [] : LaptopScreen.GetSupported(strScreen),
            boolEco, objGpu.Power, objGpu.Problem, boolEco is bool b ? _objControl.GetGpuBlock(!b) : null,
            new[] { 2, 0, 1 }.Select(i => new ModeSetting(i, MachineControl.ARR_MODE[i], objCfg.Get($"boost_{i}", -1), objCfg.Get($"winpower_{i}", -1), objCfg.Get($"watt_{i}", 0))).ToList(),
            PowerPlan.GetBoost(), PowerPlan.GetOverlay(), MachineControl.MIN_WATT, MachineControl.MAX_WATT);
    }

    public ControlInfo Set(string strKey, int intValue, int intMode)
    {
        lock (_objLock)
        {
            EnsureControl();
            bool boolAc = PowerPlan.IsAc();
            bool boolOk = true;
            switch (strKey)
            {
                case "charge":
                    if (!MachineControl.ARR_CHARGE.Contains(intValue)) throw new ArgumentException("Máy chỉ nhận 60, 80 hoặc 100%");
                    boolOk = _objControl.ApplyCharge(ControlConfig.Update(c => { c.Set("charge_limit", intValue); c.Set("charge_full", 0); }));
                    break;
                case "chargeFull":
                    boolOk = _objControl.ApplyCharge(ControlConfig.Update(c => c.Set("charge_full", intValue == 1 ? 1 : 0)));
                    break;
                case "mode":
                    CheckMode(intValue);
                    boolOk = _objControl.ApplyMode(intValue, ControlConfig.Update(c => c.Set(boolAc ? "mode_ac" : "mode_dc", intValue)));
                    break;
                case "keyboard":
                    boolOk = _objControl.ApplyKeyboard(ControlConfig.Update(c => c.Set(boolAc ? "kbd_ac" : "kbd_dc", Math.Clamp(intValue, 0, 3))).Keyboard(boolAc));
                    break;
                case "keyboardTimeout":
                    ControlConfig.Update(c => c.Set("kbd_timeout", Math.Clamp(intValue, 0, 3600)));
                    break;
                case "keyboardEffect":
                    boolOk = _objControl.ApplyEffect(ControlConfig.Update(c => c.Set("kbd_effect", Math.Clamp(intValue, 0, 2))));
                    break;
                case "keyboardColor":
                    boolOk = _objControl.ApplyEffect(ControlConfig.Update(c => c.Set("kbd_color", intValue & 0xFFFFFF)));
                    break;
                case "fnLock":
                    boolOk = _objControl.SetFnLock(intValue == 1);
                    break;
                case "overdrive":
                    boolOk = _objControl.ApplyOverdrive(ControlConfig.Update(c => c.Set("overdrive", intValue == 1 ? 1 : 0)).Get("overdrive", 1) == 1);
                    break;
                case "screenHz":
                    LaptopScreen.SetHz(intValue);
                    break;
                case "boost" or "winpower" or "watt":
                    CheckMode(intMode);
                    int intSafe = strKey switch
                    {
                        "boost" => Math.Clamp(intValue, -1, 4),
                        "winpower" => Math.Clamp(intValue, -1, 2),
                        _ => intValue <= 0 ? 0 : Math.Clamp(intValue, MachineControl.MIN_WATT, MachineControl.MAX_WATT)
                    };
                    ControlConfig objCfg = ControlConfig.Update(c => c.Set($"{strKey}_{intMode}", intSafe));
                    if (objCfg.Mode(boolAc) == intMode) boolOk = _objControl.ApplyMode(intMode, objCfg);
                    break;
                default: throw new ArgumentException($"Cài đặt không hợp lệ: '{strKey}'");
            }
            AgentLink.Reload();
            if (!boolOk) throw new InvalidOperationException(strKey == "fnLock" ? "Máy này không nhận lệnh đổi Fn Lock" : "Máy không nhận lệnh này");
            return Get();
        }
    }

    // ---- Quạt ----

    public FanInfo GetFan()
    {
        ControlConfig objCfg = Effective();
        Dictionary<int, (FanFactory Cpu, FanFactory Gpu)>? dic = Factory();
        FanLine Line(int intMode, bool boolGpu, FanFactory obj) => new(obj.Duty, FanCurve.Cooler(obj), FanCurve.Saved(objCfg, intMode, boolGpu, obj) ?? obj.Duty, obj.Min);
        List<FanMode> lst = dic == null ? [] : new[] { 2, 0, 1 }.Select(i => new FanMode(i, MachineControl.ARR_MODE[i], FanCurve.Kind(objCfg, i), Line(i, false, dic[i].Cpu), Line(i, true, dic[i].Gpu))).ToList();
        if (Environment.TickCount64 - _intGpuAt > 30_000) // hỏi thưa cho card còn ngủ được
        {
            _intGpuAt = Environment.TickCount64;
            _intGpuC = DgpuInfo.GetState() is { Power: "on", Problem: 0 } ? DgpuInfo.Read().TempC : null;
        }
        int? intCpu = objAcpi.DeviceGet(AsusAcpi.TEMP_CPU);
        return new FanInfo(dic != null, MachineControl.CanControl(objCfg), AgentLink.IsRunning, FanCurve.IsLocked(objCfg), objCfg.Mode(PowerPlan.IsAc()), FanCurve.TEMPS, lst,
            intCpu is > 0 and < 120 ? intCpu : null, _intGpuC, SystemService.FanRpm(objAcpi.DeviceGet(AsusAcpi.FAN_CPU)), SystemService.FanRpm(objAcpi.DeviceGet(AsusAcpi.FAN_GPU)));
    }

    public FanInfo SetFanKind(int intMode, int intKind)
    {
        CheckMode(intMode);
        if (intKind is not (FanCurve.FACTORY or FanCurve.COOLER)) throw new ArgumentException("Kiểu quạt không hợp lệ");
        return ApplyFan(intMode, intKind, c => c.Set($"fan_{intMode}", intKind));
    }

    public FanInfo SaveFan(int intMode, int[] arrCpu, int[] arrGpu)
    {
        CheckMode(intMode);
        if (Factory() is not { } dic) throw new InvalidOperationException("BIOS không hỗ trợ chỉnh quạt");
        if (FanCurve.Validate(arrCpu, dic[intMode].Cpu) is string strCpu) throw new ArgumentException("Quạt CPU, " + strCpu);
        if (FanCurve.Validate(arrGpu, dic[intMode].Gpu) is string strGpu) throw new ArgumentException("Quạt GPU, " + strGpu);
        return ApplyFan(intMode, FanCurve.CUSTOM, c =>
        {
            FanCurve.Save(c, intMode, false, arrCpu);
            FanCurve.Save(c, intMode, true, arrGpu);
            c.Set($"fan_{intMode}", FanCurve.CUSTOM);
        });
    }

    /// <summary>Anh đã xem cảnh báo quạt đứng → cho chỉnh lại (mọi chế độ vẫn đang theo hãng).</summary>
    public FanInfo UnlockFan()
    {
        lock (_objLock)
        {
            EnsureControl();
            ControlConfig.Update(c => c.Set("fan_lock", 0));
            AgentLink.Reload();
            return GetFan();
        }
    }

    private FanInfo ApplyFan(int intMode, int intKind, Action<ControlConfig> fnChange)
    {
        lock (_objLock)
        {
            EnsureControl();
            if (intKind != FanCurve.FACTORY)
            {
                if (Factory() == null) throw new InvalidOperationException("BIOS không hỗ trợ chỉnh quạt");
                if (FanCurve.IsLocked(ControlConfig.Load())) throw new InvalidOperationException("Phần chỉnh quạt đang khoá vì lần trước quạt đứng lúc máy nóng");
                if (!AgentLink.IsRunning) throw new InvalidOperationException("Phần chạy nền chưa bật nên không có gì canh quạt, chưa chỉnh được");
            }
            ControlConfig objCfg = ControlConfig.Update(fnChange);
            if (objCfg.Mode(PowerPlan.IsAc()) == intMode && !_objControl.ApplyMode(intMode, objCfg))
            {
                ControlConfig.Update(c => c.Set($"fan_{intMode}", FanCurve.FACTORY));
                AgentLink.Reload();
                throw new InvalidOperationException("BIOS không nhận đường quạt này, đã về quạt của hãng");
            }
            AgentLink.Reload();
            return GetFan();
        }
    }

    // Số của hãng nằm cố định trong BIOS → đọc 1 lần
    private Dictionary<int, (FanFactory Cpu, FanFactory Gpu)>? Factory()
    {
        if (_dicFan != null) return _dicFan;
        var dic = new Dictionary<int, (FanFactory, FanFactory)>();
        for (int i = 0; i < 3; i++)
        {
            if (FanCurve.ReadFactory(objAcpi, i, false) is not { } objCpu || FanCurve.ReadFactory(objAcpi, i, true) is not { } objGpu) return null;
            dic[i] = (objCpu, objGpu);
        }
        return _dicFan = dic;
    }

    public string SetGpu(bool boolEco)
    {
        lock (_objLock)
        {
            EnsureControl();
            string strResult = _objControl.SetGpu(boolEco, ControlConfig.Load());
            AgentLink.Reload();
            return strResult;
        }
    }

    /// <summary>on: thoát + tắt tự chạy G-Helper rồi LaptopCare điều khiển. off: trả lại G-Helper.</summary>
    public ControlInfo Takeover(bool boolOn)
    {
        lock (_objLock)
        {
            if (boolOn)
            {
                if (!objAcpi.IsOpen) throw new InvalidOperationException("Không mở được driver ASUS (ATKACPI)");
                if (!AgentLink.IsRunning) throw new InvalidOperationException("Phần chạy nền chưa bật nên chưa chuyển được");
                ControlConfig.Update(ImportGHelper);
                SetGHelperTask(false);
                try { StopGHelper(); }
                catch { SetGHelperTask(true); throw; }
                ControlConfig.Update(c => c.Set("enabled", 1));
            }
            else
            {
                ControlConfig objOld = ControlConfig.Load();
                int intMode = objOld.Mode(PowerPlan.IsAc());
                if (MachineControl.CanControl(objOld) && _objControl.UsesFanCurve(intMode, objOld)) _objControl.ReleaseFan(intMode);
                ControlConfig.Update(c => c.Set("enabled", 0));
                SetGHelperTask(true, true);
            }
            AgentLink.Reload();
            Thread.Sleep(1500); // chờ bên kia áp / nhả xong
            return Get();
        }
    }

    private static void EnsureControl()
    {
        if (!ControlConfig.Load().Enabled) throw new InvalidOperationException("G-Helper đang điều khiển máy. Bấm \"Dùng LaptopCare\" trước");
        if (MachineControl.IsGHelperRunning()) throw new InvalidOperationException("G-Helper đang chạy. Thoát G-Helper rồi thử lại");
    }

    private static void CheckMode(int intMode)
    {
        if (intMode is < 0 or > 2) throw new ArgumentException("Chế độ không hợp lệ");
    }

    // ---- G-Helper ----

    private static string GHelperFile => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GHelper", "config.json");

    private static void ImportGHelper(ControlConfig objCfg)
    {
        if (!File.Exists(GHelperFile)) return;
        try
        {
            using var objFs = new FileStream(GHelperFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using JsonDocument objDoc = JsonDocument.Parse(objFs);
            JsonElement objRoot = objDoc.RootElement;
            int? Num(string k) => objRoot.TryGetProperty(k, out JsonElement v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int i) ? i : null;
            void Copy(string strFrom, string strTo) { if (Num(strFrom) is int i) objCfg.Set(strTo, i); }
            Copy("charge_limit", "charge_limit");
            Copy("performance_mode", "mode_ac");
            Copy("performance_mode", "mode_dc");
            Copy("performance_1", "mode_ac"); // nguồn Barrel (sạc zin)
            Copy("performance_0", "mode_dc");
            Copy("keyboard_brightness", "kbd_ac");
            Copy("keyboard_brightness_ac", "kbd_dc"); // G-Helper đặt tên ngược: _ac là lúc chạy pin
            Copy("keyboard_ac_timeout", "kbd_timeout");
            Copy("aura_mode", "kbd_effect");
            Copy("fn_lock", "fn_lock");
            Copy("overdrive", "overdrive");
            if (Num("aura_color") is int intColor) objCfg.Set("kbd_color", intColor & 0xFFFFFF);
            for (int i = 0; i < 3; i++)
            {
                Copy($"auto_boost_{i}", $"boost_{i}");
                objCfg.Set($"winpower_{i}", objRoot.TryGetProperty($"powermode_{i}", out JsonElement v) && v.ValueKind == JsonValueKind.String ? PowerPlan.OverlayIndex(v.GetString()) : -1);
                if (Num($"auto_apply_power_{i}") == 1) Copy($"limit_total_{i}", $"watt_{i}");
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException) { }
    }

    private static void StopGHelper()
    {
        foreach (Process obj in Process.GetProcessesByName("GHelper"))
            using (obj)
            {
                obj.Kill();
                if (!obj.WaitForExit(5000)) throw new InvalidOperationException("Không thoát được G-Helper");
            }
    }

    private static void SetGHelperTask(bool boolEnable, bool boolRun = false)
    {
        try
        {
            if (Type.GetTypeFromProgID("Schedule.Service") is not { } objType || Activator.CreateInstance(objType) is not { } objCom) return;
            dynamic objService = objCom;
            objService.Connect();
            foreach (dynamic objTask in objService.GetFolder("\\").GetTasks(0))
            {
                string strName = (string)objTask.Name;
                if (strName != GH_TASK && !strName.StartsWith(GH_TASK + "_", StringComparison.Ordinal)) continue;
                objTask.Enabled = boolEnable;
                if (boolRun) objTask.Run(null);
            }
        }
        catch (Exception ex) when (ex is COMException or UnauthorizedAccessException) { throw new InvalidOperationException("Không đổi được lịch tự chạy của G-Helper: " + ex.Message); }
    }
}

/// <summary>Nói chuyện với phần chạy nền qua cửa sổ ẩn của nó.</summary>
internal static class AgentLink
{
    private const string CLASS_NAME = "LaptopCare.Agent";
    public static bool IsRunning => FindWindowW(CLASS_NAME, null) != IntPtr.Zero;
    /// <summary>Mở app mà phần chạy nền đang tắt → bật lên. Agent có mutex nên không chạy 2 bản.</summary>
    public static void EnsureRunning()
    {
        string strExe = Path.Combine(AppContext.BaseDirectory, "LaptopCare.Agent.exe"); // bản dev không có file này
        if (IsRunning || !File.Exists(strExe)) return;
        try { Process.Start(new ProcessStartInfo(strExe) { UseShellExecute = true, WorkingDirectory = AppContext.BaseDirectory })?.Dispose(); }
        catch (System.ComponentModel.Win32Exception) { } // không bật được → trang Điều khiển máy có báo
    }
    public static void Reload() => PostMessageW(FindWindowW(CLASS_NAME, null), 0x8002, 0, 0);
    /// <summary>Ghi nốt số liệu đang giữ trong RAM ra file trước khi đọc báo cáo.</summary>
    public static void Flush()
    {
        IntPtr ptr = FindWindowW(CLASS_NAME, null);
        if (ptr != IntPtr.Zero) SendMessageTimeoutW(ptr, 0x8003, 0, 0, 2, 2000, out _);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowW(string strClass, string? strName);
    [DllImport("user32.dll")] private static extern bool PostMessageW(IntPtr ptrHwnd, uint intMsg, IntPtr ptrW, IntPtr ptrL);
    [DllImport("user32.dll")] private static extern IntPtr SendMessageTimeoutW(IntPtr ptrHwnd, uint intMsg, IntPtr ptrW, IntPtr ptrL, uint intFlags, uint intMs, out IntPtr ptrResult);
}
