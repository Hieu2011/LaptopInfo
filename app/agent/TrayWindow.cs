// Cửa sổ ẩn nhận sự kiện Windows + icon khay + vòng lấy mẫu 1 phút. Author: Nguyễn Trung Hiếu
using System.Diagnostics;
using System.Management;
using System.Runtime.InteropServices;
using LaptopCare.Core;
using LaptopCare.Services;
using static LaptopCare.Agent.QuickPanel;
using static LaptopCare.Agent.Win32;

namespace LaptopCare.Agent;

internal sealed class TrayWindow : IDisposable
{
    private const int TIMER_SAMPLE = 1, TIMER_KEYBOARD = 2, TIMER_POWER = 3, TIMER_ECO_FIX = 4, TIMER_FAN = 5, TIMER_AUTO_ECO = 6, TIMER_SCREEN = 7, TIMER_EFFECT = 8;
    private const int FLUSH_ROWS = 10; // ghi đĩa mỗi 10 phút → đỡ mòn SSD
    private static readonly string[] ARR_LIGHT = ["Tắt", "Thấp", "Vừa", "Sáng"];

    private readonly AsusAcpi _objAcpi = new();
    private readonly MachineControl _objControl;
    private readonly Sampler _objSampler;
    private readonly WndProc _fnProc; // giữ tham chiếu, tránh bị GC thu
    private readonly List<LogRow> _lstRows = [];
    private readonly AppUsage _objApps = new();
    private readonly List<AppLogRow> _lstAppRows = [];
    private readonly object _objWork = new();
    private readonly uint _intTaskbarMsg = RegisterWindowMessageW("TaskbarCreated");
    private readonly uint _intChangedMsg = RegisterWindowMessageW(ControlConfig.CHANGED_MESSAGE);
    private readonly IntPtr _ptrHwnd, _ptrIcon, _ptrPower;
    private readonly FanWatch _objFan = new();
    private bool _boolFanTimer;
    private ManagementEventWatcher? _objWatcher;
    private LogRow? _objLast;
    private bool _boolActive, _boolAc = PowerPlan.IsAc(), _boolLightOn = true, _boolResume, _boolScreen = LaptopScreen.Find() != null;
    private volatile bool _boolEcoWait, _boolEcoTold; // đang chờ tự đổi card / đã báo lý do chưa đổi được
    private DateTime _dtDaily = DateTime.MinValue;
    private volatile string _strBalloon = "", _strOsd = "";
    private long _intLastSleep;
    private readonly LightEffect _objEffect;
    private volatile int _intEffect, _intRgb = -1; // hiệu ứng app đang tự đổi màu (0 = không) / màu gửi gần nhất
    private volatile bool _boolEffectBad;
    private int _intEffectBusy, _intPowerBusy;
    private volatile string _strLeft = ""; // app chưa đóng được khi tắt máy

    public TrayWindow()
    {
        ControlConfig.Saved = TellWindow;
        _objControl = new MachineControl(_objAcpi);
        _objSampler = new Sampler(_objAcpi);
        _objEffect = new LightEffect(_objAcpi, _objControl);
        _fnProc = OnMessage;
        ModernLook();
        IntPtr ptrInst = GetModuleHandleW(null);
        _ptrIcon = LoadIconW(ptrInst, 32512);
        var objClass = new WNDCLASS { lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_fnProc), hInstance = ptrInst, lpszClassName = CLASS_NAME };
        RegisterClassW(ref objClass);
        // Cửa sổ thường nhưng ẩn (không dùng message-only: loại đó không nhận tin tắt máy / nguồn)
        _ptrHwnd = CreateWindowExW(0x80, CLASS_NAME, "LaptopCare Agent", 0x80000000, 0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, ptrInst, IntPtr.Zero);
        // Máy ngủ kiểu Modern Standby: đăng ký để chắc chắn nhận tin ngủ / thức
        _ptrPower = RegisterSuspendResumeNotification(_ptrHwnd, 0);
        if (_ptrPower == IntPtr.Zero) WriteError(new System.ComponentModel.Win32Exception());
    }

    public void Run()
    {
        AddIcon();
        SetCoalescableTimer(_ptrHwnd, TIMER_SAMPLE, 60_000, IntPtr.Zero, 5_000);
        CheckOwner(true);
        TrackAc(ControlConfig.Load().Get("last_ac", -1), _boolAc); // cắm/rút sạc lúc máy tắt
        if (Environment.TickCount64 < 300_000) SetCoalescableTimer(_ptrHwnd, TIMER_ECO_FIX, 25_000, IntPtr.Zero, 1_000);
        while (GetMessageW(out MSG objMsg, IntPtr.Zero, 0, 0) > 0) DispatchMessageW(ref objMsg);
    }

    private IntPtr OnMessage(IntPtr ptrHwnd, uint intMsg, IntPtr ptrW, IntPtr ptrL)
    {
        try
        {
            switch ((int)intMsg)
            {
                case WM_TIMER: OnTimer((int)ptrW); return 0;
                case WM_TRAY:
                    if ((int)ptrL == WM_LBUTTONUP) ShowPanel();
                    else if ((int)ptrL == 0x203) { QuickPanel.Close(); OpenWindow(); } // bấm đúp
                    else if ((int)ptrL == WM_RBUTTONUP) ShowMenu();
                    return 0;
                case WM_RELOAD:
                    CheckOwner(false);
                    if (ptrW == 1) StopAutoEco(); // anh vừa tự chọn card trong cửa sổ app
                    UpdateTip();
                    QuickPanel.Sync();
                    return 0;
                case WM_FLUSH: Flush(); return 1;
                case WM_HOTKEY_EVENT: OnHotkey((int)ptrW); return 0;
                case WM_BALLOON: Balloon(_strBalloon); return 0;
                case WM_OSD: Osd.Show(_strOsd); return 0;
                case WM_LEFT: AskForce(); return 0;
                case WM_DISPLAYCHANGE: SetCoalescableTimer(_ptrHwnd, TIMER_SCREEN, 2_000, IntPtr.Zero, 500); return 0; // chờ Windows sắp màn xong
                case WM_POWERBROADCAST: OnPower((int)ptrW); return 1;
                case WM_QUERYENDSESSION: Flush(); return 1;
                case WM_ENDSESSION: if (ptrW != 0) Flush(); return 0;
                case WM_CLOSE: DestroyWindow(ptrHwnd); return 0;
                case WM_DESTROY: ReleaseFan(); Flush(); RemoveIcon(); PostQuitMessage(0); return 0;
            }
            if (intMsg == _intTaskbarMsg) { AddIcon(); return 0; } // Explorer khởi động lại
        }
        catch (Exception ex) { WriteError(ex); }
        return DefWindowProcW(ptrHwnd, intMsg, ptrW, ptrL);
    }

    private void OnTimer(int intId)
    {
        switch (intId)
        {
            case TIMER_SAMPLE:
                Sample();
                CheckOwner(false);
                Daily();
                break;
            case TIMER_KEYBOARD:
                KeyboardIdle();
                break;
            case TIMER_FAN:
                FanCheck();
                break;
            case TIMER_EFFECT:
                EffectTick();
                break;
            case TIMER_POWER:
                KillTimer(_ptrHwnd, TIMER_POWER);
                bool boolAc = PowerPlan.IsAc();
                if (_boolActive && (_boolResume || boolAc != _boolAc)) Work(() => _objControl.ApplyAll(ControlConfig.Load()));
                TrackAc(_boolAc ? 1 : 0, boolAc);
                (_boolAc, _boolResume) = (boolAc, false);
                SetKeyboardTimer();
                SetFanTimer();
                break;
            case TIMER_SCREEN: // chỉ áp khi màn laptop vừa sáng lại, không đè Hz anh tự chọn
                KillTimer(_ptrHwnd, TIMER_SCREEN);
                bool boolScreen = LaptopScreen.Find() != null;
                if (_boolActive && boolScreen && !_boolScreen) Work(() => _objControl.ApplyScreen(ControlConfig.Load()));
                _boolScreen = boolScreen;
                break;
            case TIMER_AUTO_ECO:
                AutoEco();
                break;
            case TIMER_ECO_FIX:
                KillTimer(_ptrHwnd, TIMER_ECO_FIX);
                if (_boolActive) Work(() => _objControl.FixEcoHalfState());
                break;
        }
    }

    // ---- Lấy mẫu + nhật ký ----

    private void Sample()
    {
        ControlConfig objCfg = ControlConfig.Load();
        double? dblRest = objCfg.Get("rest_dw", 0) is > 0 and var i ? i / 10.0 : null;
        LogRow objRow = _objSampler.Take(dblRest);
        if (Sampler.LearnRest(objRow, dblRest) is double dblNew && (int)Math.Round(dblNew * 10) != objCfg.Get("rest_dw", 0))
            ControlConfig.Update(c => c.Set("rest_dw", (int)Math.Round(dblNew * 10)));
        _lstRows.Add(objRow);
        SampleApps();
        if (_lstRows.Count >= FLUSH_ROWS) Flush();

        // Sạc đầy 1 lần: đầy hoặc đã rút sạc → tự về mức thường
        if (_boolActive && objCfg.ChargeFull && (objRow.BatteryPct >= 99 || _objLast is { Ac: true } && !objRow.Ac))
        {
            ControlConfig objNew = ControlConfig.Update(c => c.Set("charge_full", 0));
            Work(() => _objControl.ApplyCharge(objNew));
            Balloon($"Pin {objRow.BatteryPct:0}%. Giới hạn sạc đã tự về {objNew.ChargeLimit}%.");
        }
        // Xả tháng: pin xuống ≤35% lúc rút sạc → tự ghi ngày
        if (!objRow.Ac && objRow.BatteryPct <= 35 && (!Maintenance.Load().TryGetValue("drain", out DateTime dtDrain) || dtDrain < DateTime.Today))
            Maintenance.Set("drain", DateTime.Today);
        _objLast = objRow;
        UpdateTip();
    }

    // Hỏng phần này cũng không được ảnh hưởng nhật ký nhiệt/điện
    private void SampleApps()
    {
        try
        {
            AppLogRow objRow = AppLog.ToRow(_objApps.Take());
            if (_lstAppRows.Count < 600) _lstAppRows.Add(objRow);
        }
        catch (InvalidOperationException ex) { WriteError(ex); }
    }

    private void Flush()
    {
        if (_lstRows.Count > 0)
            try { DayLog.Append(_lstRows); _lstRows.Clear(); }
            catch (IOException) when (_lstRows.Count < 600) { } // đang bị giữ → lần sau ghi
        if (_lstAppRows.Count > 0)
            try { AppLog.Append(_lstAppRows); _lstAppRows.Clear(); }
            catch (IOException) { }
    }

    /// <summary>Mỗi ngày 1 lần: xoá nhật ký cũ, nhắc bảo dưỡng tới hạn.</summary>
    private void Daily()
    {
        if (_dtDaily == DateTime.Today || Environment.TickCount64 < 600_000) return;
        _dtDaily = DateTime.Today;
        DayLog.Cleanup();
        AppLog.Cleanup();
        int intToday = int.Parse(DateTime.Today.ToString("yyyyMMdd"));
        if (ControlConfig.Load().Get("remind_day", 0) == intToday) return;
        Dictionary<string, DateTime> dic = Maintenance.Load();
        List<string> lstDue = Maintenance.TASKS.Where(t => Maintenance.DueOf(t, dic) <= DateTime.Today).Select(t => t.Title).ToList();
        if (lstDue.Count == 0) return;
        ControlConfig.Update(c => c.Set("remind_day", intToday));
        Balloon("Tới hạn bảo dưỡng: " + string.Join("; ", lstDue));
    }

    // ---- Quyền điều khiển ----

    private void CheckOwner(bool boolStart)
    {
        bool boolCan = MachineControl.CanControl(ControlConfig.Load());
        if (boolCan && !_boolActive)
        {
            _boolActive = true;
            Work(() =>
            {
                _objControl.ApplyAll(ControlConfig.Load());
                Subscribe();
            });
        }
        else if (!boolCan && _boolActive)
        {
            _boolActive = false;
            Unsubscribe();
        }
        SetKeyboardTimer();
        SetFanTimer();
        if (boolStart) UpdateTip();
    }

    // ---- Tự đổi card theo sạc: đồng hồ chỉ chạy lúc đang chờ ----

    /// <summary>Card cần về mức nào với nguồn hiện tại: true Eco, false Standard, null không tự đổi.</summary>
    private static bool? AutoEcoTarget(bool boolAc) => ControlConfig.Load().Get("auto_eco", 0) switch
    {
        1 or 2 when !boolAc => true,
        2 when boolAc => false, // Optimized
        _ => null
    };

    private void TrackAc(int intWas, bool boolNow)
    {
        if (intWas == (boolNow ? 1 : 0)) return;
        ControlConfig.Update(c => c.Set("last_ac", boolNow ? 1 : 0));
        StopAutoEco();
        if (intWas < 0 || !_boolActive || AutoEcoTarget(boolNow) == null) return;
        (_boolEcoWait, _boolEcoTold) = (true, false);
        SetCoalescableTimer(_ptrHwnd, TIMER_AUTO_ECO, 30_000, IntPtr.Zero, 1_000); // lỏng dây / cắm lại liền thì thôi
    }

    private void StopAutoEco()
    {
        _boolEcoWait = false;
        KillTimer(_ptrHwnd, TIMER_AUTO_ECO);
    }

    private void AutoEco()
    {
        CheckOwner(false);
        if (!_boolEcoWait || !_boolActive || AutoEcoTarget(PowerPlan.IsAc()) is not bool boolEco || _objControl.GetEco() == boolEco || _objControl.IsUltimate())
        {
            StopAutoEco();
            return;
        }
        SetCoalescableTimer(_ptrHwnd, TIMER_AUTO_ECO, 300_000, IntPtr.Zero, 30_000); // bị chặn thì 5 phút sau thử lại
        Work(() =>
        {
            if (!_boolEcoWait || AutoEcoTarget(PowerPlan.IsAc()) != boolEco) return; // vừa cắm / rút lại
            string strWhat = boolEco ? "Đã rút sạc" : "Đã cắm sạc";
            if (_objControl.GetGpuBlock(boolEco) is string strBlock)
            {
                if (!_boolEcoTold) Notify($"{strWhat} nhưng chưa {(boolEco ? "về Eco" : "bật card")} được. {strBlock}. App tự thử lại mỗi 5 phút.");
                _boolEcoTold = true;
                return;
            }
            _boolEcoWait = false; // chỉ gửi 1 lần, lỗi phần cứng thì không lặp lại
            Notify($"{strWhat}. {_objControl.SetGpu(boolEco, ControlConfig.Load())}");
        });
    }

    // ---- Canh quạt: chỉ chạy khi đang dùng đường quạt do app gửi ----

    private void SetFanTimer()
    {
        ControlConfig objCfg = ControlConfig.Load();
        bool boolWant = _boolActive && (_objFan.IsRescued || _objControl.UsesFanCurve(objCfg.Mode(PowerPlan.IsAc()), objCfg));
        if (boolWant == _boolFanTimer) return;
        _boolFanTimer = boolWant;
        if (boolWant) SetCoalescableTimer(_ptrHwnd, TIMER_FAN, 15_000, IntPtr.Zero, 2_000);
        else { KillTimer(_ptrHwnd, TIMER_FAN); _objFan.Reset(); }
    }

    private void FanCheck()
    {
        FanAction objAction = _objFan.Step(_objAcpi.DeviceGet(AsusAcpi.TEMP_CPU), _objAcpi.DeviceGet(AsusAcpi.FAN_CPU), _objLast?.GpuC, _objAcpi.DeviceGet(AsusAcpi.FAN_GPU));
        if (objAction == FanAction.Rescue)
        {
            ControlConfig objCfg = ControlConfig.Update(c =>
            {
                c.Set("fan_lock", 1);
                for (int i = 0; i < 3; i++) c.Set($"fan_{i}", FanCurve.FACTORY);
            });
            Work(() => _objControl.RescueFan(objCfg.Mode(PowerPlan.IsAc()), objCfg));
            Balloon("Máy nóng mà quạt không quay. Đã tự về quạt của hãng và khoá phần chỉnh quạt.");
        }
        else if (objAction == FanAction.Alert) Balloon("Quạt vẫn không quay dù đã về quạt của hãng. Lưu việc rồi tắt máy, kiểm tra quạt.");
        SetFanTimer();
    }

    // Thoát phần chạy nền = không còn gì canh quạt → trả về quạt của hãng
    private void ReleaseFan()
    {
        if (!_boolActive || !_boolFanTimer) return;
        bool boolLock = Monitor.TryEnter(_objWork, 3000);
        try { _objControl.ReleaseFan(ControlConfig.Load().Mode(PowerPlan.IsAc())); }
        finally { if (boolLock) Monitor.Exit(_objWork); }
    }

    private void Subscribe()
    {
        Unsubscribe();
        _objAcpi.DeviceInit();
        _objWatcher = new ManagementEventWatcher(new ManagementScope(@"root\wmi"), new WqlEventQuery("SELECT * FROM AsusAtkWmiEvent"));
        _objWatcher.EventArrived += (_, e) =>
        {
            if (int.TryParse(e.NewEvent["EventID"]?.ToString(), out int intId)) PostMessageW(_ptrHwnd, WM_HOTKEY_EVENT, intId, 0);
            e.NewEvent.Dispose();
        };
        _objWatcher.Start();
    }

    private void Unsubscribe()
    {
        if (_objWatcher == null) return;
        try { _objWatcher.Stop(); } catch (Exception ex) when (ex is ManagementException or COMException) { }
        _objWatcher.Dispose();
        _objWatcher = null;
    }

    private void OnPower(int intEvent)
    {
        if (intEvent == 0x4) Flush();                                                         // sắp ngủ
        else if (intEvent == 0x12) { _boolResume = true; SetCoalescableTimer(_ptrHwnd, TIMER_POWER, 3_000, IntPtr.Zero, 0); } // vừa thức
        else if (intEvent == 0xA && !_boolResume && PowerPlan.IsAc() != _boolAc) SetCoalescableTimer(_ptrHwnd, TIMER_POWER, 1_500, IntPtr.Zero, 0); // cắm/rút sạc
    }

    // ---- Phím Fn (mã sự kiện ASUS) ----

    private void OnHotkey(int intId)
    {
        if (!_boolActive) return;
        bool boolAsus = MachineControl.IsAsusHotkeyRunning();
        if (boolAsus && MachineControl.IsAsusHotkey(intId)) return; // dịch vụ ASUS đã xử lý phím này
        switch (intId)
        {
            case 174 or 153 or 93 or 157: CycleMode(); break;           // Fn+F5
            case 197: StepLight(-1, !boolAsus); break; // Fn+F2
            case 196: StepLight(1, !boolAsus); break; // Fn+F3
            case 199: StepLight(0, !boolAsus); break;
            case 179: NextEffect(); break;                               // Fn+F4
            case 16: Work(() => _objControl.Universal(0x10)); break;     // Fn+F7 giảm sáng
            case 32: Work(() => _objControl.Universal(0x20)); break;     // Fn+F8 tăng sáng
            case 107: Press(0x5B, 0x11, 0x87); break;                    // touchpad: Win+Ctrl+F24
            case 126: Press(0x5B, 0xBA); break;                          // bảng emoji: Win+;
            case 136: Work(() => _objControl.Universal(0x88)); break;    // máy bay
            case 108:                                                    // ngủ, chống dội 1 giây
                if (Environment.TickCount64 - _intLastSleep < 1000) return;
                _intLastSleep = Environment.TickCount64;
                Work(() => _objControl.Universal(0x6C));
                break;
            case 51 or 53: DefWindowProcW(_ptrHwnd, WM_SYSCOMMAND, 0xF170, 2); break; // tắt màn
            case 124: Work(() => Flash(Mic.Toggle() ? "Micro: tắt" : "Micro: bật")); break;
            case 56 or 134 or 139: ShowPanel(); break;                   // phím ROG
            case 78:                                                     // Fn+Esc
                bool boolLock = ControlConfig.Load().Get("fn_lock", 0) != 1;
                Work(() => Flash(!_objControl.SetFnLock(boolLock) ? "Máy này không nhận lệnh đổi Fn Lock" : boolLock ? "Fn Lock: bật" : "Fn Lock: tắt"));
                break;
        }
    }

    private void CycleMode()
    {
        int[] arrNext = [1, 2, 0]; // Balanced → Turbo → Silent → Balanced
        SetMode(arrNext[ControlConfig.Load().Mode(PowerPlan.IsAc())]);
        Osd.Show("Chế độ: " + MachineControl.ARR_MODE[ControlConfig.Load().Mode(PowerPlan.IsAc())]);
        QuickPanel.Sync();
    }

    private void SetMode(int intMode)
    {
        bool boolAc = PowerPlan.IsAc();
        ControlConfig objCfg = ControlConfig.Update(c => c.Set(boolAc ? "mode_ac" : "mode_dc", intMode));
        Work(() => { if (!_objControl.ApplyMode(intMode, objCfg)) Notify("Máy không nhận chế độ mới"); });
        SetFanTimer();
        UpdateTip();
    }

    private void StepLight(int intDelta, bool boolSend)
    {
        int intLevel = SetLight(i => intDelta == 0 ? (i + 1) % 4 : i + intDelta, boolSend);
        Osd.Show("Đèn phím: " + ARR_LIGHT[intLevel], intLevel);
        QuickPanel.Sync();
    }

    private void NextEffect()
    {
        int intNext = 0;
        bool boolSoft = _intEffect != 0;
        ControlConfig objCfg = ControlConfig.Update(c =>
        {
            intNext = (Array.IndexOf(MachineControl.ARR_EFFECT, c.Get("kbd_effect", 0)) + 1) % MachineControl.ARR_EFFECT.Length;
            c.Set("kbd_effect", MachineControl.ARR_EFFECT[intNext]);
        });
        if (!boolSoft) Work(() => { if (!_objControl.ApplyEffect(objCfg)) Notify("Máy không nhận hiệu ứng đèn phím"); });
        SetEffectTimer(objCfg); // rời hiệu ứng tự đổi màu thì gửi kiểu mới ở đây
        Osd.Show("Hiệu ứng đèn: " + MachineControl.ARR_EFFECT_NAME[intNext] + (objCfg.Keyboard(PowerPlan.IsAc()) == 0 ? " (đèn đang tắt)" : ""));
    }

    private int SetLight(Func<int, int> fnLevel, bool boolSend)
    {
        bool boolAc = PowerPlan.IsAc();
        int intLevel = ControlConfig.Update(c => c.Set(boolAc ? "kbd_ac" : "kbd_dc", Math.Clamp(fnLevel(c.Keyboard(boolAc)), 0, 3))).Keyboard(boolAc);
        if (boolSend) Work(() => _objControl.ApplyKeyboard(intLevel));
        SetKeyboardTimer();
        return intLevel;
    }

    // Đổi ở luồng phụ, xong mới cập nhật canh quạt và bảng nhỏ (kể cả lúc máy không nhận)
    private void Change(Action fn) => Work(() =>
    {
        try { fn(); }
        finally { PostMessageW(_ptrHwnd, WM_RELOAD, 0, 0); TellWindow(); }
    });

    // Gửi mọi cửa sổ, chỉ cửa sổ LaptopCare hiểu tin này
    private void TellWindow() => PostMessageW(0xFFFF, _intChangedMsg, 0, 0);

    private void SetFanKind(int intKind)
    {
        int intMode = ControlConfig.Load().Mode(PowerPlan.IsAc());
        Change(() => _objControl.ChangeFan(intMode, intKind, c => c.Set($"fan_{intMode}", intKind)));
    }

    // Chỉ chạy đồng hồ 1 giây khi đèn phím đang bật và có hẹn giờ tắt
    private void SetKeyboardTimer()
    {
        ControlConfig objCfg = ControlConfig.Load();
        _boolLightOn = true;
        if (_boolActive && objCfg.Keyboard(PowerPlan.IsAc()) > 0 && objCfg.Get("kbd_timeout", 15) > 0)
            SetCoalescableTimer(_ptrHwnd, TIMER_KEYBOARD, 1_000, IntPtr.Zero, 200);
        else KillTimer(_ptrHwnd, TIMER_KEYBOARD);
        SetEffectTimer(objCfg);
    }

    // ---- Hiệu ứng app tự đổi màu: đồng hồ chỉ chạy lúc đèn phím đang sáng ----

    private void SetEffectTimer(ControlConfig objCfg)
    {
        int intNew = objCfg.Get("kbd_effect", 0), intTimeout = objCfg.Get("kbd_timeout", 15);
        if (!_boolActive || !MachineControl.IsSoftEffect(intNew)) intNew = 0;
        if (intNew != _intEffect)
        {
            _boolEffectBad = false;
            _intEffect = intNew;
            if (intNew == 0 && _boolActive) Work(() => _objControl.ApplyEffect(ControlConfig.Load())); // trả về kiểu của bàn phím
        }
        _intRgb = -1; // gửi lại màu, phòng khi máy vừa thức đã quên
        _objEffect.Load(objCfg);
        if (intNew != 0 && !_boolEffectBad && _boolLightOn && objCfg.Keyboard(PowerPlan.IsAc()) > 0 && (intTimeout <= 0 || IdleMs() < intTimeout * 1000L))
        {
            uint intMs = _objEffect.Interval(intNew);
            SetCoalescableTimer(_ptrHwnd, TIMER_EFFECT, intMs, IntPtr.Zero, intMs / 5);
            EffectTick();
        }
        else KillTimer(_ptrHwnd, TIMER_EFFECT);
    }

    private void EffectTick()
    {
        int intEffect = _intEffect;
        if (intEffect == 0 || _boolEffectBad || Interlocked.Exchange(ref _intEffectBusy, 1) == 1) return;
        Task.Run(() =>
        {
            bool boolLock = false;
            try
            {
                if (_objEffect.Next(intEffect) is not int intRgb || intRgb == _intRgb) return;
                boolLock = Monitor.TryEnter(_objWork, 50);       // đang đổi card / chế độ thì nhường
                if (!boolLock || _intEffect != intEffect) return; // vừa đổi kiểu khác
                if (_objControl.ShowColor(intRgb)) _intRgb = intRgb;
                else StopEffect("Máy không nhận hiệu ứng đèn này");
            }
            catch (Exception ex)
            {
                WriteError(ex);
                StopEffect("Hiệu ứng đèn phím bị lỗi nên đã dừng: " + ex.Message);
            }
            finally
            {
                if (boolLock) Monitor.Exit(_objWork);
                Volatile.Write(ref _intEffectBusy, 0);
            }
        });
    }

    // Dừng tới khi anh chọn kiểu khác, không thử lại liên tục
    private void StopEffect(string strWhy)
    {
        _boolEffectBad = true;
        Notify(strWhy);
        PostMessageW(_ptrHwnd, WM_RELOAD, 0, 0); // tắt đồng hồ ở đúng luồng cửa sổ
    }

    /// <summary>Bao lâu chưa chạm phím, chuột (ms).</summary>
    private static uint IdleMs()
    {
        var objInput = new LASTINPUTINFO { cbSize = 8 };
        return GetLastInputInfo(ref objInput) ? unchecked((uint)Environment.TickCount - objInput.dwTime) : 0;
    }

    private void KeyboardIdle()
    {
        uint intIdle = IdleMs();
        if (_boolLightOn && intIdle < 5_000 || !_boolLightOn && intIdle > 5_000) return; // chưa có gì đổi → khỏi đọc file
        ControlConfig objCfg = ControlConfig.Load();
        bool boolWant = intIdle < objCfg.Get("kbd_timeout", 15) * 1000L;
        if (boolWant == _boolLightOn) return;
        _boolLightOn = boolWant;
        int intLevel = boolWant ? objCfg.Keyboard(PowerPlan.IsAc()) : 0;
        Work(() => _objControl.ApplyKeyboard(intLevel));
        SetEffectTimer(objCfg);
    }

    private static void Press(params byte[] arrKeys)
    {
        foreach (byte k in arrKeys) keybd_event(k, 0, 0, 0);
        foreach (byte k in arrKeys.Reverse()) keybd_event(k, 0, 2, 0);
    }

    // ---- Bảng nhỏ ----

    private void ShowPanel()
    {
        CheckOwner(false);
        QuickPanel.Toggle(_objAcpi, _objLast, PanelNow, OnPanel, WriteError);
    }

    // G-Helper có thể vừa mở lại → kiểm quyền ngay trước khi gửi lệnh
    private void OnPanel(int intId)
    {
        CheckOwner(false);
        OnMenu(intId);
    }

    private PanelState PanelNow()
    {
        ControlConfig objCfg = ControlConfig.Load();
        bool boolAc = PowerPlan.IsAc();
        int intMode = objCfg.Mode(boolAc);
        int? intHz = HzNow();
        if (_boolActive) return new PanelState(true, "LaptopCare đang điều khiển máy", intMode, objCfg.ChargeLimit, objCfg.ChargeFull, PresetNow(objCfg, intHz),
            intHz, objCfg.Keyboard(boolAc), FanCurve.Kind(objCfg, intMode), FanCurve.IsLocked(objCfg), objCfg.Get("gpulim", 0));
        bool boolGHelper = MachineControl.IsGHelperRunning();
        string strFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GHelper", "config.json"), strJson = "";
        try { if (boolGHelper) strJson = File.ReadAllText(strFile); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return new PanelState(false, boolGHelper ? "G-Helper đang giữ máy, bảng này chỉ xem" : "Đang chỉ xem. Mở đầy đủ để giao quyền",
            JsonInt(strJson, "performance_mode"), JsonInt(strJson, "charge_limit"), false, -1,
            intHz, JsonInt(strJson, boolAc ? "keyboard_brightness" : "keyboard_brightness_ac"), -1, false, -1); // G-Helper đặt tên ngược: _ac là lúc chạy pin
    }

    private static int? HzNow() => LaptopScreen.Find() is string strScreen ? LaptopScreen.GetHz(strScreen) : null;

    private int PresetNow(ControlConfig objCfg, int? intHz)
    {
        bool? boolEco = _objControl.GetEco();
        return Preset.Load(objCfg).Find(p => p.IsActive(objCfg, boolEco, intHz))?.Slot ?? -1;
    }

    private void SetPreset(int intSlot)
    {
        if (Preset.Load(ControlConfig.Load()).Find(p => p.Slot == intSlot) is not { } obj) return;
        if (MachineControl.ClosesGame(obj) && GameCloser.InMatch())
            ConfirmDialog.Show(_ptrHwnd, MachineControl.MATCH_TITLE, MachineControl.MATCH_TEXT, "Thoát trận", "Chơi tiếp", () => SetPreset(obj, true));
        else SetPreset(obj, false);
    }

    private void SetPreset(Preset obj, bool boolLeaveMatch)
    {
        if (obj.Eco >= 0) StopAutoEco();
        Osd.Show($"Đang chuyển sang {obj.Name}…");
        Work(() =>
        {
            try { Notify(_objControl.ApplyPreset(obj, boolLeaveMatch)); }
            finally { GC.Collect(2, GCCollectionMode.Aggressive, true, true); } // dò game để lại nhiều rác, trả RAM ngay
            PostMessageW(_ptrHwnd, WM_RELOAD, 0, 0); // cập nhật canh quạt, chữ ở icon
            TellWindow();
        });
    }

    // Chỉ cần 2 số → khỏi nạp thư viện JSON
    private static int JsonInt(string strJson, string strKey)
    {
        int i = strJson.IndexOf($"\"{strKey}\":", StringComparison.Ordinal);
        if (i < 0) return -1;
        ReadOnlySpan<char> strRest = strJson.AsSpan(i + strKey.Length + 3).TrimStart();
        int intEnd = strRest.IndexOfAnyExceptInRange('0', '9');
        return int.TryParse(intEnd < 0 ? strRest : strRest[..intEnd], out int intValue) ? intValue : -1;
    }

    // ---- Icon khay + menu ----

    private void ShowMenu()
    {
        ControlConfig objCfg = ControlConfig.Load();
        CheckOwner(false);
        uint intOff = _boolActive ? 0 : MF_GRAYED;
        IntPtr ptrMenu = CreatePopupMenu();
        AppendMenuW(ptrMenu, MF_GRAYED, 0, Summary());
        if (!_boolActive) AppendMenuW(ptrMenu, MF_GRAYED, 0, objCfg.Enabled ? "G-Helper đang chạy nên LaptopCare chỉ xem" : "Chế độ chỉ xem (G-Helper điều khiển)");
        AppendMenuW(ptrMenu, MF_SEPARATOR, 0, null);
        int intMode = objCfg.Mode(PowerPlan.IsAc()), intPreset = _boolActive ? PresetNow(objCfg, HzNow()) : -1;
        List<Preset> lstPreset = Preset.Load(objCfg);
        foreach (Preset p in lstPreset)
            AppendMenuW(ptrMenu, intOff | (intPreset == p.Slot ? MF_CHECKED : 0), (UIntPtr)(ID_PRESET + p.Slot), p.Name.Replace("&", "&&"));
        if (lstPreset.Count > 0) AppendMenuW(ptrMenu, MF_SEPARATOR, 0, null);
        foreach (int i in new[] { 2, 0, 1 })
            AppendMenuW(ptrMenu, intOff | (_boolActive && intMode == i ? MF_CHECKED : 0), (UIntPtr)(ID_MODE + i), MachineControl.ARR_MODE[i]);
        AppendMenuW(ptrMenu, MF_SEPARATOR, 0, null);
        foreach (int i in MachineControl.ARR_CHARGE)
            AppendMenuW(ptrMenu, intOff | (_boolActive && !objCfg.ChargeFull && objCfg.ChargeLimit == i ? MF_CHECKED : 0), (UIntPtr)(ID_CHARGE + i), $"Sạc tới {i}%");
        AppendMenuW(ptrMenu, intOff | (_boolActive && objCfg.ChargeFull ? MF_CHECKED : 0), ID_FULL, "Sạc đầy 1 lần");
        AppendMenuW(ptrMenu, MF_SEPARATOR, 0, null);
        bool? boolEco = _objControl.GetEco();
        AppendMenuW(ptrMenu, intOff | (boolEco == true ? MF_CHECKED : 0), ID_ECO, "Card rời: Eco (tắt)");
        AppendMenuW(ptrMenu, intOff | (boolEco == false ? MF_CHECKED : 0), ID_STANDARD, "Card rời: Standard (bật)");
        AppendMenuW(ptrMenu, MF_SEPARATOR, 0, null);
        AppendMenuW(ptrMenu, MF_STRING, ID_APPS, "App đang chạy");
        AppendMenuW(ptrMenu, MF_STRING, ID_OPEN, "Mở LaptopCare");
        AppendMenuW(ptrMenu, MF_STRING, ID_EXIT, "Thoát phần chạy nền");
        AppendMenuW(ptrMenu, MF_SEPARATOR, 0, null);
        AppendMenuW(ptrMenu, MF_STRING, ID_CLOSE, "Tắt hết app…");
        AppendMenuW(ptrMenu, MF_STRING, ID_POWER, "Tắt máy…");
        GetCursorPos(out POINT objPt);
        SetForegroundWindow(_ptrHwnd); // thiếu dòng này menu không tự đóng khi bấm ra ngoài
        int intId = TrackPopupMenuEx(ptrMenu, 0x0100 | 0x0002, objPt.X, objPt.Y, _ptrHwnd, IntPtr.Zero);
        PostMessageW(_ptrHwnd, WM_NULL, 0, 0);
        DestroyMenu(ptrMenu);
        OnMenu(intId);
    }

    private void OnMenu(int intId)
    {
        switch (intId)
        {
            case ID_OPEN: OpenWindow(); break;
            case ID_APPS: OpenWindow("--page apps"); break;
            case ID_EXIT: ConfirmExit(); break;
            case ID_CLOSE: AskCloseApps(); break;
            case ID_POWER: AskPowerOff(); break;
            case ID_ECO or ID_STANDARD when _boolActive:
                if (intId == ID_STANDARD) StopAutoEco(); // anh muốn giữ card
                Osd.Show("Đang đổi card rời, chờ vài giây…");
                Work(() => Notify(_objControl.SetGpu(intId == ID_ECO, ControlConfig.Load())));
                break;
            case ID_FULL when _boolActive:
                ControlConfig objFull = ControlConfig.Update(c => c.Set("charge_full", c.ChargeFull ? 0 : 1));
                Work(() => _objControl.ApplyCharge(objFull));
                break;
            case >= ID_FAN and < ID_FAN + 2 when _boolActive: SetFanKind(intId - ID_FAN); break;
            case >= ID_COOL and < ID_COOL + 2 when _boolActive:
                Change(() => { if (!_objControl.ChangeGpuLimit(c => c.Set("gpulim", intId - ID_COOL))) Notify("Máy không nhận chế độ mới"); });
                break;
            case >= ID_LIGHT and < ID_LIGHT + 4 when _boolActive: SetLight(_ => intId - ID_LIGHT, true); break;
            case > ID_HZ when _boolActive: Change(() => LaptopScreen.SetHz(intId - ID_HZ)); break;
            case >= ID_MODE and < ID_MODE + 3 when _boolActive: SetMode(intId - ID_MODE); break;
            case >= ID_PRESET and < ID_PRESET + Preset.MAX when _boolActive: SetPreset(intId - ID_PRESET); break;
            case > ID_CHARGE when _boolActive:
                ControlConfig objCfg = ControlConfig.Update(c => { c.Set("charge_limit", intId - ID_CHARGE); c.Set("charge_full", 0); });
                Work(() => { if (!_objControl.ApplyCharge(objCfg)) Notify("Máy không nhận giới hạn sạc"); });
                break;
        }
    }

    // Chỉ hỏi khi bấm từ menu; install.ps1 / tắt máy đóng thẳng, không hỏi
    private void ConfirmExit() => ConfirmDialog.Show(_ptrHwnd, "Thoát phần chạy nền?", (_boolActive
        ? "Phím Fn, đèn phím, canh quạt và nhật ký nhiệt/điện sẽ ngưng. Quạt trở về theo hãng."
        : "Nhật ký nhiệt/điện sẽ ngưng ghi.") + "\n\nMở lại LaptopCare là phần này tự bật lại.",
        "Thoát", "Để chạy tiếp", () => { AgentOff.Set(); DestroyWindow(_ptrHwnd); });

    // ---- Tắt hết app, tắt máy ----

    private static string MatchNote() => GameCloser.InMatch() ? "Đang trong trận, rời giữa chừng có thể bị phạt.\n\n" : "";

    private static string Names(List<string> lst) => string.Join(", ", lst.Take(5)) + (lst.Count > 5 ? $" và {lst.Count - 5} app nữa" : "");

    private bool StartClosing()
    {
        bool boolStart = Interlocked.Exchange(ref _intPowerBusy, 1) == 0;
        Osd.Show(boolStart ? "Đang đóng phần mềm…" : "Vẫn đang đóng phần mềm, chờ chút");
        return boolStart;
    }

    private void AskCloseApps() => ConfirmDialog.Show(_ptrHwnd, "Tắt hết app?",
        MatchNote() + "Đóng hết phần mềm và game đang mở, máy vẫn chạy. App nào hỏi lưu file thì để nguyên cho anh lưu.",
        "Tắt hết", "Thôi", () =>
        {
            if (!StartClosing()) return;
            Task.Run(() => // không qua Work: chờ app tới 20 giây, không được chặn phím Fn
            {
                try
                {
                    List<string> lstLeft = PowerOff.CloseAll();
                    if (lstLeft.Count == 0) Flash("Đã đóng hết phần mềm");
                    else Notify($"Chưa đóng: {Names(lstLeft)}. Có thể app đang hỏi lưu file.");
                }
                catch (Exception ex) { WriteError(ex); Notify(ex.Message); }
                finally
                {
                    Interlocked.Exchange(ref _intPowerBusy, 0);
                    GC.Collect(2, GCCollectionMode.Aggressive, true, true); // như SetPreset
                }
            });
        });

    private void AskPowerOff() => ConfirmDialog.Show(_ptrHwnd, "Tắt máy?",
        MatchNote() + "Đóng hết phần mềm, kiểm lại rồi mới tắt máy. App nào còn hỏi lưu file thì máy chưa tắt.",
        "Tắt máy", "Thôi", () =>
        {
            if (!StartClosing()) return;
            Work(() => // xếp sau lệnh phần cứng đang chạy, không tắt máy giữa lúc đổi card
            {
                try
                {
                    List<string> lstLeft = PowerOff.CloseAll();
                    if (lstLeft.Count == 0) { Flash("Đã đóng hết, đang tắt máy…"); PowerOff.Shutdown(false); return; }
                    _strLeft = Names(lstLeft);
                    PostMessageW(_ptrHwnd, WM_LEFT, 0, 0);
                }
                finally { Interlocked.Exchange(ref _intPowerBusy, 0); }
            });
        });

    private void AskForce() => ConfirmDialog.Show(_ptrHwnd, "Chưa tắt máy, còn app đang mở",
        $"Chưa đóng: {_strLeft}.\n\nCó thể app đang hỏi lưu file. Vẫn tắt thì phần chưa lưu sẽ mất.",
        "Vẫn tắt", "Để anh xem lại", () => Work(() => PowerOff.Shutdown(true)));

    private string Summary() =>_objLast is LogRow r
        ? $"CPU {r.CpuC?.ToString() ?? "–"}°C · {(r.Ac ? $"~{r.WallW:0} W" : $"pin xả {r.DischargeW:0} W")} · Pin {r.BatteryPct:0}%"
        : "LaptopCare đang chạy";

    private NOTIFYICONDATA NewIcon(uint intFlags) => new()
    {
        cbSize = (uint)Marshal.SizeOf<NOTIFYICONDATA>(), hWnd = _ptrHwnd, uID = 1, uFlags = intFlags, uCallbackMessage = WM_TRAY, hIcon = _ptrIcon,
        szTip = $"LaptopCare\n{Summary()}", szInfo = "", szInfoTitle = ""
    };

    private void AddIcon() { NOTIFYICONDATA obj = NewIcon(1 | 2 | 4); Shell_NotifyIconW(0, ref obj); }
    private void UpdateTip() { NOTIFYICONDATA obj = NewIcon(4); Shell_NotifyIconW(1, ref obj); }
    private void RemoveIcon() { NOTIFYICONDATA obj = NewIcon(0); Shell_NotifyIconW(2, ref obj); }

    private void Balloon(string strText)
    {
        NOTIFYICONDATA obj = NewIcon(0x10 | 0x40); // NIF_INFO | NIF_REALTIME: lỡ thì thôi, không dồn lại
        obj.szInfoTitle = "LaptopCare";
        obj.szInfo = strText.Length > 250 ? strText[..250] : strText;
        obj.dwInfoFlags = 0x10; // không kêu
        Shell_NotifyIconW(1, ref obj);
    }

    // Gọi từ luồng phụ → chuyển về luồng cửa sổ. Flash: ô báo nhanh cho phím vừa bấm; Notify: thông báo Windows cho tin cần đọc kỹ
    private void Flash(string strText) { _strOsd = strText; PostMessageW(_ptrHwnd, WM_OSD, 0, 0); }
    private void Notify(string strText) { _strBalloon = strText; PostMessageW(_ptrHwnd, WM_BALLOON, 0, 0); }

    private static void OpenWindow(string strArgs = "")
    {
        string strExe = Path.Combine(AppContext.BaseDirectory, "LaptopCare.exe");
        if (File.Exists(strExe)) Process.Start(new ProcessStartInfo(strExe, strArgs) { UseShellExecute = true })?.Dispose();
    }

    // Lệnh phần cứng chạy lần lượt ở luồng phụ, không treo icon
    private void Work(Action fn) => Task.Run(() =>
    {
        lock (_objWork)
        {
            try { fn(); }
            catch (Exception ex)
            {
                WriteError(ex);
                Notify(ex.Message);
            }
        }
    });

    private static void WriteError(Exception ex)
    {
        try
        {
            string strFile = Path.Combine(ControlConfig.DIR, "agent-error.log");
            Directory.CreateDirectory(ControlConfig.DIR);
            if (File.Exists(strFile) && new FileInfo(strFile).Length > 200_000) File.Delete(strFile);
            File.AppendAllText(strFile, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {ex}\n");
        }
        catch (IOException) { }
    }

    public void Dispose()
    {
        if (_ptrPower != IntPtr.Zero) UnregisterSuspendResumeNotification(_ptrPower);
        Unsubscribe();
        _objSampler.Dispose();
        _objAcpi.Dispose();
    }
}
