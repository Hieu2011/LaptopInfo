// Điều khiển máy qua firmware ASUS: sạc, chế độ, đèn phím, GPU, overdrive. Author: Nguyễn Trung Hiếu
using System.Diagnostics;
using LaptopCare.Services;

namespace LaptopCare.Core;

internal sealed class MachineControl(AsusAcpi objAcpi)
{
    public const int MIN_WATT = 35, MAX_WATT = 100;
    public static readonly int[] ARR_CHARGE = [60, 80, 100];             // firmware TUF chỉ nhận 3 mức này
    public static readonly string[] ARR_MODE = ["Balanced", "Turbo", "Silent"]; // đúng mã ASUS 0/1/2
    private static readonly int[] ARR_DEFAULT_OVERLAY = [1, 2, 0];       // power mode Windows đi kèm từng chế độ

    private const uint MODE = 0x00120075, CHARGE = 0x00120057, GPU_ECO = 0x00090020, GPU_MUX = 0x00090016;
    private const uint OVERDRIVE = 0x00050019, OVERDRIVE_SUPPORT = 0x00050020, KBD_LIGHT = 0x00050021, KBD_RGB = 0x00100056;
    private const uint FN_LOCK = 0x00100023, PL2 = 0x001200A0, PL1 = 0x001200A3, UNIVERSAL = 0x00100021;

    public AsusAcpi Acpi => objAcpi;
    /// <summary>Có phần chạy nền canh quạt không; không có thì chỉ dùng quạt của hãng.</summary>
    public Func<bool> HasFanGuard { get; init; } = () => true;

    public static bool IsGHelperRunning() => IsRunning("GHelper");

    /// <summary>Dịch vụ phím Fn của ASUS (đang tắt trên máy này) có chạy không.</summary>
    public static bool IsAsusHotkeyRunning() => IsRunning("AsusOptimization");

    /// <summary>Phím dịch vụ ASUS tự xử lý khi nó chạy (cùng danh sách G-Helper bỏ qua).</summary>
    public static bool IsAsusHotkey(int intId) => intId is 16 or 32 or 51 or 53 or 78 or 107 or 108 or 124 or 126 or 136 or 157;

    private static bool IsRunning(string strName)
    {
        Process[] arr = Process.GetProcessesByName(strName);
        foreach (Process obj in arr) obj.Dispose();
        return arr.Length > 0;
    }

    /// <summary>Chỉ được ghi khi anh đã chuyển quyền và G-Helper không chạy → không bao giờ 2 app giành nhau.</summary>
    public static bool CanControl(ControlConfig objCfg) => objCfg.Enabled && !IsGHelperRunning();

    /// <summary>Áp lại toàn bộ cài đặt (mở máy, thức dậy, cắm/rút sạc).</summary>
    public void ApplyAll(ControlConfig objCfg)
    {
        bool boolAc = PowerPlan.IsAc();
        ApplyCharge(objCfg);
        ApplyMode(objCfg.Mode(boolAc), objCfg);
        ApplyKeyboard(objCfg.Keyboard(boolAc));
        ApplyEffect(objCfg);
        if (IsFnLockOk(objCfg)) SetFnLock(objCfg.Get("fn_lock", 0) == 1);
        if (LaptopScreen.Find() != null) ApplyOverdrive(objCfg.Get("overdrive", 1) == 1);
    }

    public bool ApplyCharge(ControlConfig objCfg)
    {
        int intLimit = objCfg.ChargeFull ? 100 : ARR_CHARGE.Contains(objCfg.ChargeLimit) ? objCfg.ChargeLimit : 60;
        return objAcpi.DeviceSet(CHARGE, intLimit);
    }

    public bool ApplyMode(int intMode, ControlConfig objCfg)
    {
        if (intMode is < 0 or > 2) return false;
        bool boolOk = objAcpi.DeviceSet(MODE, intMode); // cũng đưa giới hạn W về mặc định của hãng
        int intOverlay = objCfg.Get($"winpower_{intMode}", -1);
        PowerPlan.SetOverlay(intOverlay < 0 ? ARR_DEFAULT_OVERLAY[intMode] : intOverlay);
        PowerPlan.SetBoost(objCfg.Get($"boost_{intMode}", -1));
        if (!boolOk || !UsesFanCurve(intMode, objCfg)) return boolOk;
        Thread.Sleep(100);
        if (!SendFan(intMode, objCfg))
        {
            ReleaseFan(intMode);
            return false;
        }
        int intWatt = objCfg.Get($"watt_{intMode}", 0);
        if (intWatt > 0 && objAcpi.DeviceGet(PL2) >= 0)
        {
            Thread.Sleep(1000); // EC cần ~1 giây nạp xong chế độ rồi mới nhận giới hạn
            intWatt = Math.Clamp(intWatt, MIN_WATT, MAX_WATT);
            boolOk = objAcpi.DeviceSet(PL1, intWatt) & objAcpi.DeviceSet(PL2, intWatt);
        }
        return boolOk;
    }

    // ---- Quạt ----

    /// <summary>Có gửi đường quạt không. FX608 chỉ nhận giới hạn W khi đã có đường quạt → đặt W thì gửi kèm đường của hãng.</summary>
    public bool UsesFanCurve(int intMode, ControlConfig objCfg) =>
        !FanCurve.IsLocked(objCfg) && (FanCurve.Kind(objCfg, intMode) != FanCurve.FACTORY || objCfg.Get($"watt_{intMode}", 0) > 0) && HasFanGuard();

    /// <summary>Đặt lại chế độ = firmware bỏ đường tự chỉnh, về quạt của hãng.</summary>
    public bool ReleaseFan(int intMode) => objAcpi.DeviceSet(MODE, intMode);

    /// <summary>Quạt đứng lúc nóng: qua chế độ khác rồi về lại (cách gỡ kẹt đã được xác nhận), giữ quạt của hãng.</summary>
    public bool RescueFan(int intMode, ControlConfig objCfg)
    {
        objAcpi.DeviceSet(MODE, intMode == 1 ? 0 : 1);
        Thread.Sleep(1500);
        return ApplyMode(intMode, objCfg);
    }

    private bool SendFan(int intMode, ControlConfig objCfg)
    {
        if (FanCurve.ReadFactory(objAcpi, intMode, false) is not { } objCpu || FanCurve.ReadFactory(objAcpi, intMode, true) is not { } objGpu) return false;
        byte[] Pick(FanFactory obj, bool boolGpu)
        {
            int[]? arr = FanCurve.Kind(objCfg, intMode) switch
            {
                FanCurve.COOLER => FanCurve.Cooler(obj),
                FanCurve.CUSTOM => FanCurve.Saved(objCfg, intMode, boolGpu, obj),
                _ => null
            };
            return arr != null && FanCurve.Validate(arr, obj) == null ? FanCurve.ToBytes(arr) : obj.Raw;
        }
        return FanCurve.Send(objAcpi, Pick(objCpu, false), Pick(objGpu, true));
    }

    public bool ApplyKeyboard(int intLevel) => objAcpi.DeviceSet(KBD_LIGHT, 0x80 | Math.Clamp(intLevel, 0, 3));

    /// <summary>0 = một màu, 1 = thở, 2 = đổi màu dần.</summary>
    public bool ApplyEffect(ControlConfig objCfg)
    {
        int intRgb = objCfg.Get("kbd_color", 0xFFFFFF);
        return objAcpi.DeviceSet(KBD_RGB, [0xB4, (byte)Math.Clamp(objCfg.Get("kbd_effect", 0), 0, 2), (byte)(intRgb >> 16), (byte)(intRgb >> 8), (byte)intRgb, 0xEB]);
    }

    /// <summary>false khi firmware đã từ chối lệnh Fn Lock → không gửi lại mỗi lần mở máy / thức dậy.</summary>
    public static bool IsFnLockOk(ControlConfig objCfg) => objCfg.Get("fn_lock_bad", 0) == 0;

    /// <summary>Dòng TUF: 1 = F1–F12 cần giữ Fn cho phím media, đảo so với dòng khác. Chỉ lưu khi máy nhận.</summary>
    public bool SetFnLock(bool boolOn)
    {
        bool boolOk = objAcpi.DeviceGet(FN_LOCK) >= 0 && objAcpi.DeviceSet(FN_LOCK, boolOn ? 0 : 1);
        int intOn = boolOn ? 1 : 0, intBad = boolOk ? 0 : 1;
        ControlConfig objCfg = ControlConfig.Load();
        if (objCfg.Get("fn_lock_bad", 0) != intBad || boolOk && objCfg.Get("fn_lock", 0) != intOn)
            ControlConfig.Update(c => { c.Set("fn_lock_bad", intBad); if (boolOk) c.Set("fn_lock", intOn); });
        return boolOk;
    }

    public bool? GetOverdrive() => objAcpi.DeviceGet(OVERDRIVE_SUPPORT) == 1 ? objAcpi.DeviceGet(OVERDRIVE) == 1 : null;
    public bool ApplyOverdrive(bool boolOn) => GetOverdrive() is bool boolNow && (boolNow == boolOn || objAcpi.DeviceSet(OVERDRIVE, boolOn ? 1 : 0));

    public void Universal(int intKey) => objAcpi.DeviceSet(UNIVERSAL, intKey);

    /// <summary>true = Eco (ngắt card), false = Standard, null = không đọc được.</summary>
    public bool? GetEco() => objAcpi.DeviceGet(GPU_ECO) switch { 1 => true, 0 => false, _ => null };
    public bool IsUltimate() => objAcpi.DeviceGet(GPU_MUX) == 0;

    /// <summary>Lý do chưa được đổi GPU; null = đổi được.</summary>
    public string? GetGpuBlock(bool boolEco)
    {
        if (GetEco() is not bool boolNow) return "Không đọc được trạng thái GPU từ firmware";
        if (boolNow == boolEco) return boolEco ? "Máy đang ở Eco sẵn rồi" : "Máy đang ở Standard sẵn rồi";
        if (IsUltimate()) return "Máy đang ở Ultimate, cần về Standard trong BIOS/G-Helper trước";
        List<string> lstGames = DgpuInfo.GetGames();
        if (lstGames.Count > 0) return $"Đang mở game: {string.Join(", ", lstGames)}. Thoát hẳn game và Riot Client rồi đổi";
        if (!boolEco) return null;
        if (DgpuInfo.GetState().Power != "on") return null; // card đang ngủ = không app nào dùng
        List<string>? lstApps = DgpuInfo.GetApps();
        if (lstApps == null) return "Chưa hỏi được driver NVIDIA xem app nào đang dùng card, thử lại sau vài giây";
        return lstApps.Count > 0 ? $"App đang dùng card rời: {string.Join(", ", lstApps)}. Tắt các app này rồi đổi" : null;
    }

    /// <summary>Đổi Eco/Standard, chờ card ổn định rồi mới báo kết quả. Trả thông báo; ném lỗi khi không đổi được.</summary>
    public string SetGpu(bool boolEco, ControlConfig objCfg)
    {
        if (GetGpuBlock(boolEco) is string strBlock) throw new InvalidOperationException(strBlock);
        using var objMutex = new Mutex(false, DgpuInfo.MUTEX); // chặn đọc nvml trong lúc đổi
        bool boolOwn = false;
        try
        {
            try { boolOwn = objMutex.WaitOne(10_000); } catch (AbandonedMutexException) { boolOwn = true; }
            if (!boolOwn) throw new TimeoutException("Card đang bận, thử lại sau");
            int intMode = objCfg.Mode(PowerPlan.IsAc());
            if (UsesFanCurve(intMode, objCfg)) ReleaseFan(intMode); // có máy ASUS kẹt quạt 0 RPM nếu đổi GPU khi đang dùng đường tự chỉnh
            objAcpi.DeviceSet(GPU_ECO, boolEco ? 1 : 0);
            if (!WaitGpu(boolEco)) throw new InvalidOperationException(boolEco
                ? "Card chưa ngắt hẳn sau 30 giây. Đừng bấm lại liên tục, Restart máy nếu vẫn vậy"
                : $"Card chưa lên được (mã lỗi {DgpuInfo.GetState().Problem}). Lưu việc rồi Restart máy");
        }
        finally { if (boolOwn) objMutex.ReleaseMutex(); }
        ApplyMode(objCfg.Mode(PowerPlan.IsAc()), objCfg); // đổi GPU làm firmware quên chế độ
        return boolEco ? "Đã ngắt card rời (Eco)" : "Đã bật card rời (Standard)";
    }

    private bool WaitGpu(bool boolEco)
    {
        for (int i = 0; i < 60; i++)
        {
            Thread.Sleep(500);
            if (GetEco() != boolEco) continue;
            DgpuState objState = DgpuInfo.GetState();
            if (boolEco ? objState.Power == "off" : objState.Power != "off" && objState.Problem == 0) return true;
        }
        return false;
    }

    /// <summary>FX608: có lúc mở máy cờ Eco bật mà card vẫn sống → gửi lại lệnh Eco (bản vá G-Helper dành riêng dòng này).</summary>
    public bool FixEcoHalfState()
    {
        if (GetEco() != true || DgpuInfo.GetState().Power == "off") return false;
        return objAcpi.DeviceSet(GPU_ECO, 1);
    }
}
