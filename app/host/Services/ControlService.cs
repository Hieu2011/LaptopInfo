// Trang Điều khiển máy: đọc/ghi cài đặt, chuyển quyền giữa G-Helper và LaptopCare. Author: Nguyễn Trung Hiếu
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using LaptopCare.Core;

namespace LaptopCare.Services;

public sealed record ModeSetting(int Mode, string Name, int Boost, int WinPower, int Watt);
internal sealed record ControlInfo(
    bool Supported, bool Enabled, bool GHelperRunning, bool GHelperFound, bool AgentRunning, bool CanControl, bool Ac,
    int Mode, int ChargeLimit, bool ChargeFull, int Keyboard, int KeyboardTimeout, int KeyboardEffect, string KeyboardColor, LightMix Mix, bool FnLock, bool FnLockOk,
    bool? Overdrive, int? ScreenHz, List<int> ScreenHzList, bool? Eco, string GpuPower, int GpuProblem, string? GpuBlock, int AutoEco,
    bool GpuLimitOk, int GpuLimit, int GpuLimitW, int GpuLimitC, int? GpuNowW, int? GpuNowC, bool KbdBoot, bool KbdSleep, bool KbdShutdown,
    bool HzAuto, int HzAc, int HzDc, bool ColorOk, int Color, List<Preset> Presets, int PresetNow,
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
    private DgpuReading? _objGpuNow;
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
        int? intHz = strScreen == null ? null : LaptopScreen.GetHz(strScreen);
        List<Preset> lstPreset = Preset.Load(objCfg);
        return new ControlInfo(objAcpi.IsOpen, objCfg.Enabled, boolGh, File.Exists(GHelperFile), AgentLink.IsRunning, objCfg.Enabled && !boolGh, boolAc,
            objCfg.Mode(boolAc), objCfg.ChargeLimit, objCfg.ChargeFull, objCfg.Keyboard(boolAc), objCfg.Get("kbd_timeout", 15), objCfg.Get("kbd_effect", 0),
            $"#{objCfg.Get("kbd_color", 0xFFFFFF) & 0xFFFFFF:x6}", LightMix.Load(objCfg), objCfg.Get("fn_lock", 0) == 1, MachineControl.IsFnLockOk(objCfg),
            _objControl.GetOverdrive(), intHz, strScreen == null ? [] : LaptopScreen.GetSupported(strScreen),
            boolEco, objGpu.Power, objGpu.Problem, boolEco is bool b ? _objControl.GetGpuBlock(!b) : null, objCfg.Get("auto_eco", 0),
            boolEco == true || _objControl.HasGpuLimit(), objCfg.Get("gpulim", 0), objCfg.Get("gpulim_w", MachineControl.COOL_GPU_WATT), objCfg.Get("gpulim_c", MachineControl.COOL_GPU_TEMP),
            GpuNow()?.LimitW, GpuNow()?.TargetC, objCfg.Get("kbd_boot", 1) == 1, objCfg.Get("kbd_sleep", 0) == 1, objCfg.Get("kbd_shutdown", 1) == 1,
            objCfg.Get("hz_auto", 0) == 1, LaptopScreen.AutoHz(objCfg, true), LaptopScreen.AutoHz(objCfg, false), ScreenColor.IsSupported, ScreenColor.Get(objCfg),
            lstPreset, lstPreset.Find(p => p.IsActive(objCfg, boolEco, intHz))?.Slot ?? -1,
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
                    if (MachineControl.IsSoftEffect(intValue) && !AgentLink.IsRunning) throw new InvalidOperationException("Phần chạy nền chưa bật nên hiệu ứng này chưa chạy được");
                    boolOk = _objControl.ApplyEffect(ControlConfig.Update(c => c.Set("kbd_effect", MachineControl.ARR_EFFECT.Contains(intValue) ? intValue : 0)));
                    break;
                case "keyboardColor":
                    boolOk = _objControl.ApplyEffect(ControlConfig.Update(c => c.Set("kbd_color", intValue & 0xFFFFFF)));
                    break;
                case "mixShape": // phần chạy nền đọc lại rồi tự đổi màu
                    ControlConfig.Update(c => c.Set("mix_shape", Math.Clamp(intValue, LightMix.SMOOTH, LightMix.FLASH)));
                    break;
                case "mixSpeed":
                    ControlConfig.Update(c => c.Set("mix_speed", Math.Clamp(intValue, 0, 2)));
                    break;
                case "kbdBoot" or "kbdSleep" or "kbdShutdown":
                    boolOk = _objControl.ApplyKeyboardPower(ControlConfig.Update(c => c.Set(strKey switch { "kbdBoot" => "kbd_boot", "kbdSleep" => "kbd_sleep", _ => "kbd_shutdown" }, intValue == 1 ? 1 : 0)));
                    break;
                case "gpuLimit" or "gpuLimitW" or "gpuLimitC":
                    boolOk = SetGpuLimit(strKey, intValue);
                    break;
                case "hzAuto" or "hzAc" or "hzDc":
                    if (strKey != "hzAuto" && intValue is < 30 or > 500) throw new ArgumentException("Tần số quét không hợp lệ");
                    LaptopScreen.ApplyAuto(ControlConfig.Update(c => c.Set(strKey switch { "hzAuto" => "hz_auto", "hzAc" => "hz_ac", _ => "hz_dc" }, strKey == "hzAuto" ? intValue == 1 ? 1 : 0 : intValue)));
                    break;
                case "color":
                    if (!ScreenColor.ARR_COLOR.Contains(intValue)) throw new ArgumentException("Kiểu màu không hợp lệ");
                    if (LaptopScreen.Find() != null && !ScreenColor.Apply(intValue)) throw new InvalidOperationException("Công cụ màu của ASUS không nhận kiểu này");
                    ControlConfig.Update(c => c.Set("color_mode", intValue)); // màn đang tắt → phần chạy nền áp lúc mở nắp
                    break;
                case "fnLock":
                    boolOk = _objControl.SetFnLock(intValue == 1);
                    break;
                case "overdrive":
                    boolOk = _objControl.ApplyOverdrive(ControlConfig.Update(c => c.Set("overdrive", intValue == 1 ? 1 : 0)).Get("overdrive", 1) == 1);
                    break;
                case "autoEco": // 0 tắt, 1 rút sạc về Eco, 2 Optimized; phần chạy nền tự đọc lúc cắm / rút sạc
                    ControlConfig.Update(c => c.Set("auto_eco", Math.Clamp(intValue, 0, 2)));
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

    /// <summary>Dãy màu của hiệu ứng Tự chế.</summary>
    public ControlInfo SetMixColors(int[] arr)
    {
        lock (_objLock)
        {
            EnsureControl();
            ControlConfig.Update(c => LightMix.SaveColors(c, arr));
            AgentLink.Reload();
            return Get();
        }
    }

    // ---- Chế độ nhanh ----

    /// <summary>Chế độ này sẽ thoát game mà anh đang trong trận → phải hỏi trước.</summary>
    public bool NeedsMatchAsk(Preset obj) => MachineControl.ClosesGame(obj) && GameCloser.InMatch();

    public string ApplyPreset(int intSlot, bool boolLeaveMatch = false)
    {
        lock (_objLock)
        {
            EnsureControl();
            Preset obj = Preset.Load(ControlConfig.Load()).Find(p => p.Slot == intSlot) ?? throw new ArgumentException("Không còn chế độ này");
            if (obj.Eco >= 0) AgentLink.Reload(true); // anh đã tự chọn card → bỏ lượt tự đổi đang chờ
            string strResult = _objControl.ApplyPreset(obj, boolLeaveMatch);
            _intGpuAt = -60_000;
            AgentLink.Reload();
            return strResult;
        }
    }

    /// <summary>intSlot &lt; 0 = thêm mới vào chỗ trống.</summary>
    public ControlInfo SavePreset(int intSlot, string strName, int intMode, int intEco, int intHz, int intGpuLimit)
    {
        lock (_objLock)
        {
            EnsureControl();
            CheckMode(intMode);
            strName = string.Join(' ', strName.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)); // bỏ xuống dòng, khoảng trắng thừa
            if (strName.Length is 0 or > Preset.MAX_NAME) throw new ArgumentException($"Tên chế độ từ 1 tới {Preset.MAX_NAME} ký tự");
            if (intEco is < -1 or > 1 || intGpuLimit is < -1 or > 2 || intHz != 0 && intHz is < 30 or > 500) throw new ArgumentException("Cài đặt chế độ không hợp lệ");
            ControlConfig.Update(c =>
            {
                List<Preset> lst = Preset.Load(c);
                if (intSlot < 0) intSlot = Enumerable.Range(0, Preset.MAX).FirstOrDefault(i => lst.All(p => p.Slot != i), -1);
                else if (lst.All(p => p.Slot != intSlot)) throw new ArgumentException("Không còn chế độ này");
                if (intSlot < 0) throw new InvalidOperationException($"Tối đa {Preset.MAX} chế độ");
                new Preset(intSlot, strName, intMode, intEco, intHz, intGpuLimit).Save(c);
            });
            return Get();
        }
    }

    public ControlInfo DeletePreset(int intSlot)
    {
        lock (_objLock)
        {
            EnsureControl();
            if (intSlot is < 0 or >= Preset.MAX) throw new ArgumentException("Không còn chế độ này");
            ControlConfig.Update(c => Preset.Delete(c, intSlot));
            return Get();
        }
    }

    // ---- Giới hạn card rời ----

    private bool SetGpuLimit(string strKey, int intValue)
    {
        _intGpuAt = -60_000; // đọc lại mức thật của card
        try
        {
            return _objControl.ChangeGpuLimit(c =>
            {
                if (strKey == "gpuLimit") c.Set("gpulim", Math.Clamp(intValue, 0, 2));
                else if (strKey == "gpuLimitW") c.Set("gpulim_w", Math.Clamp(intValue, MachineControl.MIN_GPU_WATT, MachineControl.MAX_GPU_WATT));
                else c.Set("gpulim_c", Math.Clamp(intValue, MachineControl.MIN_GPU_TEMP, MachineControl.MAX_GPU_TEMP));
            });
        }
        catch (InvalidOperationException) { AgentLink.Reload(); throw; }
    }

    // Hỏi thưa cho card còn ngủ được
    private DgpuReading? GpuNow()
    {
        if (Environment.TickCount64 - _intGpuAt <= 30_000) return _objGpuNow;
        _intGpuAt = Environment.TickCount64;
        return _objGpuNow = DgpuInfo.GetState() is { Power: "on", Problem: 0 } ? DgpuInfo.Read() : null;
    }

    // ---- Quạt ----

    public FanInfo GetFan()
    {
        ControlConfig objCfg = Effective();
        Dictionary<int, (FanFactory Cpu, FanFactory Gpu)>? dic = Factory();
        FanLine Line(int intMode, bool boolGpu, FanFactory obj) => new(obj.Duty, FanCurve.Cooler(obj), FanCurve.Saved(objCfg, intMode, boolGpu, obj) ?? obj.Duty, obj.Min);
        List<FanMode> lst = dic == null ? [] : new[] { 2, 0, 1 }.Select(i => new FanMode(i, MachineControl.ARR_MODE[i], FanCurve.Kind(objCfg, i), Line(i, false, dic[i].Cpu), Line(i, true, dic[i].Gpu))).ToList();
        int? intCpu = objAcpi.DeviceGet(AsusAcpi.TEMP_CPU);
        return new FanInfo(dic != null, MachineControl.CanControl(objCfg), AgentLink.IsRunning, FanCurve.IsLocked(objCfg), objCfg.Mode(PowerPlan.IsAc()), FanCurve.TEMPS, lst,
            intCpu is > 0 and < 120 ? intCpu : null, GpuNow()?.TempC, SystemService.FanRpm(objAcpi.DeviceGet(AsusAcpi.FAN_CPU)), SystemService.FanRpm(objAcpi.DeviceGet(AsusAcpi.FAN_GPU)));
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
            try { _objControl.ChangeFan(intMode, intKind, fnChange); }
            finally { AgentLink.Reload(); }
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
            AgentLink.Reload(true);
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
                if (MachineControl.CanControl(objOld) && (_objControl.UsesFanCurve(intMode, objOld) || objOld.Get("gpulim", 0) != 0)) _objControl.ReleaseFan(intMode);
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
            Copy("keyboard_boot", "kbd_boot");
            Copy("keyboard_sleep", "kbd_sleep");
            Copy("keyboard_shutdown", "kbd_shutdown");
            Copy("visual", "color_mode");
            if (Num("gpu_auto") == 1) objCfg.Set("auto_eco", 2); // Optimized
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
        AgentOff.Clear(); // anh mở app = muốn chạy lại
        if (RunTask()) return;
        try { Process.Start(new ProcessStartInfo(strExe) { UseShellExecute = true, WorkingDirectory = AppContext.BaseDirectory })?.Dispose(); }
        catch (System.ComponentModel.Win32Exception) { } // không bật được → trang Điều khiển máy có báo
    }
    // Chạy qua lịch thì Windows biết phần chạy nền đang sống, khỏi gọi thêm bản nữa
    private static bool RunTask()
    {
        try
        {
            using Process? obj = Process.Start(new ProcessStartInfo("schtasks.exe", "/run /tn LaptopCare") { UseShellExecute = false, CreateNoWindow = true });
            return obj != null && obj.WaitForExit(5000) && obj.ExitCode == 0;
        }
        catch (System.ComponentModel.Win32Exception) { return false; }
    }
    /// <param name="boolGpuChosen">Anh vừa tự chọn card → phần chạy nền thôi tự đổi lượt này.</param>
    public static void Reload(bool boolGpuChosen = false) => PostMessageW(FindWindowW(CLASS_NAME, null), 0x8002, boolGpuChosen ? 1 : 0, 0);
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
