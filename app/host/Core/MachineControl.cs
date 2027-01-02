// Điều khiển máy qua firmware ASUS: sạc, chế độ, đèn phím, GPU, overdrive. Author: Nguyễn Trung Hiếu
using System.Diagnostics;
using LaptopCare.Services;

namespace LaptopCare.Core;

internal sealed class MachineControl(AsusAcpi objAcpi)
{
    public const int MIN_WATT = 35, MAX_WATT = 100;
    public static readonly int[] ARR_CHARGE = [60, 80, 100];             // firmware TUF chỉ nhận 3 mức này
    public static readonly string[] ARR_MODE = ["Balanced", "Turbo", "Silent"]; // đúng mã ASUS 0/1/2
    // Hiệu ứng đèn phím: 0–10 bàn phím tự chạy, từ 20 là phần chạy nền tự đổi màu (cùng mã G-Helper, riêng 40 của app)
    public const int EFFECT_HEAT = 20, EFFECT_GPU = 21, EFFECT_SCREEN = 22, EFFECT_BATTERY = 23, EFFECT_MUSIC = 27, EFFECT_MIX = 40;
    public static readonly int[] ARR_EFFECT = [0, 1, 2, 10, EFFECT_HEAT, EFFECT_GPU, EFFECT_BATTERY, EFFECT_SCREEN, EFFECT_MUSIC, EFFECT_MIX];
    public static readonly string[] ARR_EFFECT_NAME = ["Một màu", "Thở", "Đổi màu", "Nháy", "Theo nhiệt", "Theo card", "Theo pin", "Theo màn hình", "Theo nhạc", "Tự chế"]; // cùng thứ tự ARR_EFFECT
    // Giới hạn card rời: chỉ hạ so với mức hãng (FX608JMI Balanced: 45 + 25 + 15 = 85 W, 87°C)
    public const int MIN_GPU_WATT = 50, MAX_GPU_WATT = 75, COOL_GPU_WATT = 70, MIN_GPU_TEMP = 75, MAX_GPU_TEMP = 87, COOL_GPU_TEMP = 80;
    private const int MIN_GPU_BOOST = 5;
    private const uint GPU_BASE = 0x00120099, GPU_EXTRA = 0x00120098, GPU_BOOST = 0x001200C0, GPU_TARGET = 0x001200C2, KBD_STATE = 0x00100057;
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
        ApplyKeyboardPower(objCfg);
        if (IsFnLockOk(objCfg)) SetFnLock(objCfg.Get("fn_lock", 0) == 1);
        ApplyScreen(objCfg);
    }

    /// <summary>Màn laptop: overdrive, Hz, màu. Gọi lại khi mở nắp vì lúc màn tắt không áp được.</summary>
    public void ApplyScreen(ControlConfig objCfg)
    {
        if (LaptopScreen.Find() == null) return;
        ApplyOverdrive(objCfg.Get("overdrive", 1) == 1);
        LaptopScreen.ApplyAuto(objCfg);
        if (ScreenColor.Get(objCfg) is int intColor && intColor != ScreenColor.DEFAULT) ScreenColor.Apply(intColor);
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
        if (boolOk && UsesFanCurve(intMode, objCfg)) boolOk = ApplyFan(intMode, objCfg);
        IsGpuLimitOk = ApplyGpuLimit(objCfg);
        return boolOk;
    }

    private bool ApplyFan(int intMode, ControlConfig objCfg)
    {
        bool boolOk = true;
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

    // ---- Giới hạn card rời: 0 theo hãng, 1 mát hơn, 2 tự chỉnh ----

    /// <summary>Lần gửi gần nhất firmware có nhận không.</summary>
    public bool IsGpuLimitOk { get; private set; } = true;
    public bool HasGpuLimit() => new[] { GPU_BASE, GPU_EXTRA, GPU_BOOST, GPU_TARGET }.All(i => objAcpi.DeviceGet(i) >= 0);

    /// <summary>Đổi giới hạn card; máy không nhận thì tự về mức hãng rồi ném lỗi. Trả về máy có nhận chế độ không.</summary>
    public bool ChangeGpuLimit(Action<ControlConfig> fnChange)
    {
        ControlConfig objCfg = ControlConfig.Update(fnChange);
        int intMode = objCfg.Mode(PowerPlan.IsAc());
        bool boolOk = ApplyMode(intMode, objCfg);
        if (IsGpuLimitOk) return boolOk;
        ApplyMode(intMode, ControlConfig.Update(c => c.Set("gpulim", 0)));
        throw new InvalidOperationException("Máy không nhận giới hạn card, đã về mức của hãng");
    }

    // Đặt lại chế độ là firmware về mức hãng → gọi sau ApplyMode, chỉ gửi khi cần hạ
    private bool ApplyGpuLimit(ControlConfig objCfg)
    {
        int intKind = objCfg.Get("gpulim", 0);
        if (intKind == 0 || GetEco() != false) return true; // Eco: card tắt, lúc bật lại sẽ áp
        Thread.Sleep(500);
        if (!HasGpuLimit() || objAcpi.DeviceGet(GPU_BASE) is not (>= 20 and <= 100 and var intBase) || objAcpi.DeviceGet(GPU_EXTRA) is not (<= 75 and var intExtra)) return false;
        int intWatt = intKind == 1 ? COOL_GPU_WATT : Math.Clamp(objCfg.Get("gpulim_w", COOL_GPU_WATT), MIN_GPU_WATT, MAX_GPU_WATT);
        int intTemp = intKind == 1 ? COOL_GPU_TEMP : Math.Clamp(objCfg.Get("gpulim_c", COOL_GPU_TEMP), MIN_GPU_TEMP, MAX_GPU_TEMP);
        int intNew = Math.Clamp(intWatt - intBase - MIN_GPU_BOOST, 0, intExtra); // không bao giờ cao hơn mức hãng của chế độ này
        return (intNew == intExtra || objAcpi.DeviceSet(GPU_EXTRA, intNew)) & objAcpi.DeviceSet(GPU_BOOST, MIN_GPU_BOOST) & objAcpi.DeviceSet(GPU_TARGET, intTemp);
    }

    // ---- Chế độ nhanh ----

    public const string MATCH_TITLE = "Đang trong trận, thoát luôn không?",
        MATCH_TEXT = "Game sẽ bị tắt ngay, rời trận giữa chừng có thể bị phạt.\n\nChọn Chơi tiếp thì máy giữ nguyên như cũ.";

    /// <summary>Chế độ này có thoát game không: chỉ khi về Eco, vì ngắt card lúc game còn mở là treo card.</summary>
    public static bool ClosesGame(Preset obj) => obj.Eco == 1;

    /// <summary>Đổi cả bộ. Phần nào chưa đổi được (màn tắt, app giữ card…) thì vẫn làm phần còn lại và báo rõ.</summary>
    /// <param name="boolLeaveMatch">Anh đã đồng ý rời trận</param>
    public string ApplyPreset(Preset obj, bool boolLeaveMatch = false)
    {
        var objGame = new GameResult("", "");
        if (ClosesGame(obj))
        {
            if (!boolLeaveMatch && GameCloser.InMatch()) throw new InvalidOperationException("Đang trong trận nên chưa đổi gì. Bấm lại nếu muốn thoát trận");
            objGame = GameCloser.Close();
            if (objGame.Closed.Length > 0 && objGame.Left.Length == 0 && GetEco() == false) WaitCardFree();
        }
        bool boolAc = PowerPlan.IsAc();
        ControlConfig objCfg = ControlConfig.Update(c =>
        {
            if (boolAc || obj.Mode == 2) c.Set("mode_ac", obj.Mode); // Silent thì giữ cả khi cắm / rút sạc
            if (!boolAc || obj.Mode == 2) c.Set("mode_dc", obj.Mode);
            if (obj.GpuLimit >= 0) c.Set("gpulim", obj.GpuLimit);
        });
        var lstMiss = new List<string>();
        if (obj.Hz > 0)
            try { LaptopScreen.SetHz(obj.Hz); }
            catch (InvalidOperationException ex) { lstMiss.Add(ex.Message); }

        bool boolModeSent = false;
        if (objGame.Left.Length > 0) lstMiss.Add($"Chưa thoát được {objGame.Left} nên giữ nguyên card. Anh tự thoát rồi bấm lại");
        else if (obj.Eco >= 0 && GetEco() != (obj.Eco == 1))
            try { SetGpu(obj.Eco == 1, objCfg); boolModeSent = true; } // đổi card xong tự áp chế độ
            catch (Exception ex) when (ex is InvalidOperationException or TimeoutException) { lstMiss.Add(ex.Message); }
        if (!boolModeSent && !ApplyMode(obj.Mode, objCfg)) lstMiss.Add("Máy không nhận chế độ mới");
        if (!IsGpuLimitOk)
        {
            ApplyMode(obj.Mode, ControlConfig.Update(c => c.Set("gpulim", 0)));
            lstMiss.Add("Máy không nhận giới hạn card, đã về mức của hãng");
        }
        string strGame = objGame.Closed.Length > 0 ? $"Đã thoát {objGame.Closed}. " : "";
        return strGame + (lstMiss.Count == 0 ? $"Đã chuyển sang {obj.Name}." : $"Đã chuyển sang {obj.Name}, trừ phần này: {string.Join(". ", lstMiss)}.");
    }

    // Game vừa thoát, driver cần vài giây mới nhả card
    private void WaitCardFree()
    {
        long intEnd = Environment.TickCount64 + 6000;
        do Thread.Sleep(1000); while (GetGpuBlock(true) != null && Environment.TickCount64 < intEnd);
    }

    // ---- Quạt ----

    /// <summary>Có gửi đường quạt không. FX608 chỉ nhận giới hạn W khi đã có đường quạt → đặt W thì gửi kèm đường của hãng.</summary>
    public bool UsesFanCurve(int intMode, ControlConfig objCfg) =>
        !FanCurve.IsLocked(objCfg) && (FanCurve.Kind(objCfg, intMode) != FanCurve.FACTORY || objCfg.Get($"watt_{intMode}", 0) > 0) && HasFanGuard();

    /// <summary>Đổi kiểu quạt của 1 chế độ; máy không nhận thì tự về quạt của hãng rồi ném lỗi.</summary>
    public void ChangeFan(int intMode, int intKind, Action<ControlConfig> fnChange)
    {
        if (intKind != FanCurve.FACTORY)
        {
            if (FanCurve.ReadFactory(objAcpi, intMode, false) == null || FanCurve.ReadFactory(objAcpi, intMode, true) == null) throw new InvalidOperationException("BIOS không hỗ trợ chỉnh quạt");
            if (FanCurve.IsLocked(ControlConfig.Load())) throw new InvalidOperationException("Phần chỉnh quạt đang khoá vì lần trước quạt đứng lúc máy nóng");
            if (!HasFanGuard()) throw new InvalidOperationException("Phần chạy nền chưa bật nên không có gì canh quạt, chưa chỉnh được");
        }
        ControlConfig objCfg = ControlConfig.Update(fnChange);
        if (objCfg.Mode(PowerPlan.IsAc()) != intMode || ApplyMode(intMode, objCfg)) return;
        ControlConfig.Update(c => c.Set($"fan_{intMode}", FanCurve.FACTORY));
        throw new InvalidOperationException("BIOS không nhận đường quạt này, đã về quạt của hãng");
    }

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

    /// <summary>Đèn lúc khởi động / ngủ / tắt máy. Chưa chọn gì thì không gửi, giữ như máy đang để.</summary>
    public bool ApplyKeyboardPower(ControlConfig objCfg)
    {
        if (!HasKeyboardPower(objCfg)) return true;
        int intState = 0xBD | 0x01 << 8 | 0x0C << 16; // đang dùng máy: luôn cho sáng
        if (objCfg.Get("kbd_boot", 1) == 1) intState |= 0x03 << 16;
        if (objCfg.Get("kbd_sleep", 0) == 1) intState |= 0x30 << 16;
        if (objCfg.Get("kbd_shutdown", 1) == 1) intState |= 0xC0 << 16;
        return objAcpi.DeviceSet(KBD_STATE, intState);
    }
    private static bool HasKeyboardPower(ControlConfig objCfg) => new[] { "kbd_boot", "kbd_sleep", "kbd_shutdown" }.Any(k => objCfg.Get(k, -1) >= 0);

    public static bool IsSoftEffect(int intEffect) => intEffect >= EFFECT_HEAT && ARR_EFFECT.Contains(intEffect);

    /// <summary>Kiểu trong ARR_EFFECT; kiểu lạ → một màu. Kiểu do phần chạy nền tự đổi màu thì không gửi gì ở đây.</summary>
    public bool ApplyEffect(ControlConfig objCfg)
    {
        int intRgb = objCfg.Get("kbd_color", 0xFFFFFF), intEffect = objCfg.Get("kbd_effect", 0);
        if (IsSoftEffect(intEffect)) return true;
        return objAcpi.DeviceSet(KBD_RGB, [0xB4, (byte)(ARR_EFFECT.Contains(intEffect) ? intEffect : 0), (byte)(intRgb >> 16), (byte)(intRgb >> 8), (byte)intRgb, 0xEB]);
    }

    /// <summary>Hiện 1 màu tạm thời. 0xB3 = không lưu (0xB4 lưu vào BIOS) → đổi màu liên tục không làm mòn bộ nhớ máy.</summary>
    public bool ShowColor(int intRgb) => objAcpi.DeviceSet(KBD_RGB, [0xB3, 0, (byte)(intRgb >> 16), (byte)(intRgb >> 8), (byte)intRgb, 0xEB]);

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
        if (LaptopScreen.HasNvidiaScreen()) return "Có màn hình đang chạy qua card rời, ngắt card là đen màn đó. Rút dây màn rồi đổi";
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
