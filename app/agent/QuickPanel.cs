// Bảng nhỏ ở góc khay: nhiệt, quạt, điện, đổi chế độ. Vẽ bằng Windows thuần nên hiện ngay, chỉ đọc số liệu lúc đang mở. Author: Nguyễn Trung Hiếu
using System.Runtime.InteropServices;
using LaptopCare.Core;
using LaptopCare.Services;
using static LaptopCare.Agent.ConfirmDialog;
using static LaptopCare.Agent.Win32;

namespace LaptopCare.Agent;

/// <param name="Mode">0/1/2 như MachineControl.ARR_MODE, -1 = không rõ</param>
/// <param name="Preset">Chế độ nhanh đang khớp, -1 = không có</param>
/// <param name="Hz">null = màn laptop đang tắt</param>
/// <param name="Fan">Kiểu quạt của chế độ đang dùng, như FanCurve.Kind; -1 = không rõ</param>
/// <param name="Cool">Giới hạn card: 0 theo hãng, 1 mát hơn, 2 tự chỉnh, -1 = không rõ</param>
internal sealed record PanelState(bool Active, string Note, int Mode, int Charge, bool ChargeFull, int Preset, int? Hz, int Light, int Fan, bool FanLocked, int Cool);

internal sealed class QuickPanel
{
    // Lệnh dùng chung với menu chuột phải
    internal const int ID_OPEN = 1, ID_EXIT = 2, ID_FULL = 3, ID_ECO = 4, ID_STANDARD = 5, ID_APPS = 6, ID_POWER = 7, ID_CLOSE = 8, ID_MODE = 10, ID_PRESET = 20, ID_FAN = 30, ID_COOL = 40, ID_LIGHT = 50, ID_CHARGE = 100, ID_HZ = 1000;

    private const uint BG = 0xFF111111, GROUP = 0xFF1F1F1F, SELECTED = 0xFF404040, HOVER = 0xFF2E2E2E, DISABLED = 0xFF8A8A8A, WARNING = 0xFFFBBF24;
    private const int WIDTH = 360, ROW = 60, PAD = 16, INNER = WIDTH - PAD * 2, HALF = 160, REFRESH_MS = 2000, WM_SNAP = 0x8001;
    private const string CLASS = "LaptopCare.Panel";

    private sealed record Snap(LogRow Row, int? CpuFan, int? GpuFan, bool? Eco, double RamPct, double RamUsed, double RamTotal);
    private sealed record Group(Func<string> Label, int X, int Y, int W);
    private sealed record Btn(int Id, string Label, int X, int Y, int W, int H);

    private static readonly WndProc FN_PROC = SafeMessage;
    private static QuickPanel? _objOpen;
    private static bool _boolClass;
    private static long _intClosedAt = -1000;

    private readonly AsusAcpi _objAcpi;
    private readonly Func<PanelState> _fnState;
    private readonly Action<int> _fnCommand;
    private readonly Action<Exception> _fnError;
    private readonly LogRow? _objLast;
    private readonly List<Btn> _lstBtn = [];
    private readonly List<Group> _lstGroup = [];
    private static readonly List<int> _lstHz = []; // hỏi 1 lần, màn gắn liền không đổi
    private readonly object _objLock = new();
    private readonly int _intDpi;
    private readonly IntPtr _ptrFontTitle, _ptrFontBig, _ptrFontMid, _ptrFontText, _ptrFontBtn;
    private readonly RECT _objSize;
    private IntPtr _ptrHwnd;
    private PanelState _objState;
    private volatile Snap? _objSnap;
    private Sampler? _objSampler; // riêng của bảng, không làm lệch mẫu 1 phút của nhật ký
    private int _intBusy, _intHover = -1, _intDown = -1, _intFocus = -1, _intAway;
    private bool _boolClosed;

    /// <summary>Đang mở thì đóng. Bấm icon lúc đang mở: Windows đã đóng bảng trước đó nên không mở lại.</summary>
    public static void Toggle(AsusAcpi objAcpi, LogRow? objLast, Func<PanelState> fnState, Action<int> fnCommand, Action<Exception> fnError)
    {
        if (_objOpen != null) { Close(); return; }
        if (Environment.TickCount64 - _intClosedAt < 400) return;
        _objOpen = new QuickPanel(objAcpi, objLast, fnState, fnCommand, fnError);
        try { _objOpen.Open(); }
        catch { _objOpen?.Free(); _objOpen = null; throw; }
    }

    public static void Close() => _objOpen?.Destroy();

    /// <summary>Lệnh chạy xong → vẽ lại đúng trạng thái mới.</summary>
    public static void Sync()
    {
        if (_objOpen is not { _boolClosed: false } obj) return;
        obj._objState = obj._fnState();
        InvalidateRect(obj._ptrHwnd, IntPtr.Zero, false);
    }

    private QuickPanel(AsusAcpi objAcpi, LogRow? objLast, Func<PanelState> fnState, Action<int> fnCommand, Action<Exception> fnError)
    {
        (_objAcpi, _objLast, _fnState, _fnCommand, _fnError) = (objAcpi, objLast, fnState, fnCommand, fnError);
        _objState = fnState();
        GetCursorPos(out POINT objPt);
        _intDpi = GetDpiForMonitor(MonitorFromPoint(objPt, 2), 0, out uint intDpi, out _) == 0 ? (int)intDpi : 96;
        _ptrFontTitle = Font(16, 600, "Segoe UI Variable Display");
        _ptrFontBig = Font(25, 600, "Segoe UI Variable Display");
        _ptrFontMid = Font(17, 600, "Segoe UI Variable Display");
        _ptrFontText = Font(12, 400, "Segoe UI Variable Text");
        _ptrFontBtn = Font(13, 600, "Segoe UI Variable Text");

        List<Preset> lstPreset = Preset.Load(ControlConfig.Load());
        int y = 256;
        if (lstPreset.Count > 0) AddRow("Chế độ nhanh", [.. lstPreset.Select(p => (ID_PRESET + p.Slot, p.Name))]);
        AddRow("Chế độ máy", (ID_MODE + 2, MachineControl.ARR_MODE[2]), (ID_MODE, MachineControl.ARR_MODE[0]), (ID_MODE + 1, MachineControl.ARR_MODE[1]));
        AddGroup(() => "Card rời", PAD, y, HALF, (ID_ECO, "Eco"), (ID_STANDARD, "Standard"));
        AddGroup(() => _objState.Hz == null ? "Màn laptop: đang tắt" : "Màn laptop", PAD + 168, y, HALF, [.. HzList().Select(i => (ID_HZ + i, $"{i} Hz"))]);
        y += ROW;
        AddGroup(FanLabel, PAD, y, HALF, (ID_FAN, "Theo hãng"), (ID_FAN + 1, "Mát hơn"));
        AddGroup(() => _objState.Cool == 2 ? "Giới hạn card: tự chỉnh" : "Giới hạn card rời", PAD + 168, y, HALF, (ID_COOL, "Theo hãng"), (ID_COOL + 1, "Mát hơn"));
        y += ROW;
        AddRow("Đèn phím", (ID_LIGHT, "Tắt"), (ID_LIGHT + 1, "Thấp"), (ID_LIGHT + 2, "Vừa"), (ID_LIGHT + 3, "Sáng"));
        AddRow("Giới hạn sạc", [.. MachineControl.ARR_CHARGE.Select(i => (ID_CHARGE + i, $"{i}%")), (ID_FULL, "Đầy 1 lần")]);
        y -= 16;
        _lstBtn.Add(new Btn(ID_OPEN, "Mở đầy đủ", PAD, y, INNER - 208, 34));
        _lstBtn.Add(new Btn(ID_CLOSE, "Tắt hết app", PAD + INNER - 200, y, 96, 34));
        _lstBtn.Add(new Btn(ID_POWER, "Tắt máy", PAD + INNER - 96, y, 96, 34));
        _objSize = new RECT { Right = S(WIDTH), Bottom = S(y + 50) };

        void AddRow(string strLabel, params (int Id, string Label)[] arr) { AddGroup(() => strLabel, PAD, y, INNER, arr); y += ROW; }
    }

    // Kiểu quạt lưu riêng từng chế độ máy
    private string FanLabel()
    {
        string strMode = _objState.Mode is >= 0 and < 3 and var i ? $"Quạt khi {MachineControl.ARR_MODE[i]}" : "Quạt";
        return _objState.FanLocked ? "Quạt: đang khoá" : _objState.Fan == FanCurve.CUSTOM ? strMode + ": tự chỉnh" : strMode;
    }

    // Mức thấp nhất từ 60 Hz và mức cao nhất
    private static List<int> HzList()
    {
        if (_lstHz.Count == 0 && LaptopScreen.Find() is string strScreen && LaptopScreen.GetSupported(strScreen).Where(i => i >= 60).ToList() is { Count: > 0 } lst)
            _lstHz.AddRange(new[] { lst[0], lst[^1] }.Distinct());
        return _lstHz.Count > 0 ? _lstHz : [60, 144];
    }

    private void AddGroup(Func<string> fnLabel, int x, int y, int w, params (int Id, string Label)[] arr)
    {
        _lstGroup.Add(new Group(fnLabel, x, y, w));
        int intW = (w - 4) / arr.Length;
        for (int i = 0; i < arr.Length; i++) _lstBtn.Add(new Btn(arr[i].Id, arr[i].Label, x + 2 + i * intW, y + 2, intW, 28));
    }

    private int S(int i) => i * _intDpi / 96;
    private RECT Box(int x, int y, int w, int h) => new() { Left = S(x), Top = S(y), Right = S(x + w), Bottom = S(y + h) };
    private IntPtr Font(int intPx, int intWeight, string strName) => CreateFontW(-S(intPx), 0, 0, 0, intWeight, 0, 0, 0, 1, 0, 0, 5, 0, strName);

    private void Open()
    {
        IntPtr ptrInst = GetModuleHandleW(null);
        if (!_boolClass)
        {
            var objClass = new WNDCLASS { style = 0x20000, lpfnWndProc = Marshal.GetFunctionPointerForDelegate(FN_PROC), hInstance = ptrInst, hCursor = LoadCursorW(IntPtr.Zero, 32512), lpszClassName = CLASS };
            _boolClass = RegisterClassW(ref objClass) != 0;
        }
        GetCursorPos(out POINT objPt);
        var objMon = new MONITORINFO { cbSize = (uint)Marshal.SizeOf<MONITORINFO>() };
        GetMonitorInfoW(MonitorFromPoint(objPt, 2), ref objMon);
        RECT a = objMon.rcWork;
        // TOPMOST | TOOLWINDOW, WS_POPUP
        _ptrHwnd = CreateWindowExW(0x88, CLASS, "LaptopCare", 0x80000000, a.Right - _objSize.Right - S(12), Math.Max(a.Top, a.Bottom - _objSize.Bottom - S(12)),
            _objSize.Right, _objSize.Bottom, IntPtr.Zero, IntPtr.Zero, ptrInst, IntPtr.Zero);
        if (_ptrHwnd == IntPtr.Zero) throw new InvalidOperationException("Không mở được bảng nhỏ");
        int intRound = 2, intBorder = (int)Rgb(BORDER);
        _ = DwmSetWindowAttribute(_ptrHwnd, 33, ref intRound, 4);
        _ = DwmSetWindowAttribute(_ptrHwnd, 34, ref intBorder, 4);
        ShowWindow(_ptrHwnd, 5);
        SetForegroundWindow(_ptrHwnd);
        UpdateWindow(_ptrHwnd); // vẽ ngay bằng số của phút gần nhất, số mới tới sau
        Refresh();
        SetCoalescableTimer(_ptrHwnd, 1, REFRESH_MS, IntPtr.Zero, 100);
    }

    // Lỗi trong bảng không được làm chết phần chạy nền
    private static IntPtr SafeMessage(IntPtr h, uint m, IntPtr w, IntPtr l)
    {
        QuickPanel? obj = _objOpen;
        try { return obj?.OnMessage(h, m, w, l) ?? DefWindowProcW(h, m, w, l); }
        catch (Exception ex) { obj?._fnError(ex); return 0; }
    }

    private IntPtr OnMessage(IntPtr ptrHwnd, uint intMsg, IntPtr ptrW, IntPtr ptrL)
    {
        switch (intMsg)
        {
            case 0x06: // ACTIVATE: bấm ra ngoài thì đóng
                if (((long)ptrW & 0xFFFF) == 0) Destroy();
                return 0;
            case 0x14: return 1;
            case 0x0F: Paint(ptrHwnd); return 0;
            case WM_TIMER: OnTick(); return 0;
            case WM_SNAP: InvalidateRect(ptrHwnd, IntPtr.Zero, false); return 0;
            case 0x200:
                var objTrack = new TRACKMOUSEEVENT { cbSize = (uint)Marshal.SizeOf<TRACKMOUSEEVENT>(), dwFlags = 2, hwndTrack = ptrHwnd };
                TrackMouseEvent(ref objTrack);
                Set(ref _intHover, Hit(ptrL));
                return 0;
            case 0x2A3: Set(ref _intHover, -1); return 0;
            case 0x201: Set(ref _intFocus, -1); Set(ref _intDown, Hit(ptrL)); return 0;
            case WM_LBUTTONUP:
                int intDown = _intDown;
                Set(ref _intDown, -1);
                if (intDown >= 0 && intDown == Hit(ptrL)) Press(intDown);
                return 0;
            case 0x100: OnKey((int)ptrW); return 0;
            case WM_CLOSE: Destroy(); return 0;
            case WM_DESTROY: Free(); _objOpen = null; return 0;
        }
        return DefWindowProcW(ptrHwnd, intMsg, ptrW, ptrL);
    }

    private void OnTick()
    {
        // Mở bằng phím ROG lúc đang ở app khác có thể không nhận được tiêu điểm → tự đóng sau ~10 giây
        _intAway = GetForegroundWindow() == _ptrHwnd || _intHover >= 0 ? 0 : _intAway + 1;
        if (_intAway >= 5) { Destroy(); return; }
        _objState = _fnState();
        Refresh();
    }

    private void OnKey(int intKey)
    {
        if (intKey == 0x1B) Destroy();
        else if (intKey is 0x09 or 0x27 or 0x28) MoveFocus(1);
        else if (intKey is 0x25 or 0x26) MoveFocus(-1);
        else if (intKey is 0x0D or 0x20 && _intFocus >= 0) Press(_intFocus);
    }

    private void MoveFocus(int intStep)
    {
        int i = _intFocus < 0 && intStep < 0 ? 0 : _intFocus;
        do i = (i + intStep + _lstBtn.Count) % _lstBtn.Count; while (!IsEnabled(_lstBtn[i]));
        Set(ref _intFocus, i);
    }

    private bool IsEnabled(Btn obj) => obj.Id is ID_OPEN or ID_CLOSE or ID_POWER || _objState.Active && obj.Id switch
    {
        > ID_HZ => _objState.Hz != null,
        ID_FAN + 1 => !_objState.FanLocked,
        _ => true
    };

    private bool IsSelected(Btn obj) => obj.Id switch
    {
        ID_ECO => _objSnap?.Eco == true,
        ID_STANDARD => _objSnap?.Eco == false,
        ID_FULL => _objState.ChargeFull,
        >= ID_MODE and < ID_MODE + 3 => _objState.Mode == obj.Id - ID_MODE,
        >= ID_PRESET and < ID_PRESET + Core.Preset.MAX => _objState.Preset == obj.Id - ID_PRESET,
        >= ID_FAN and < ID_FAN + 2 => _objState.Fan == obj.Id - ID_FAN,
        >= ID_COOL and < ID_COOL + 2 => _objState.Cool == obj.Id - ID_COOL,
        >= ID_LIGHT and < ID_LIGHT + 4 => _objState.Light == obj.Id - ID_LIGHT,
        > ID_HZ => _objState.Hz == obj.Id - ID_HZ,
        > ID_CHARGE => !_objState.ChargeFull && _objState.Charge == obj.Id - ID_CHARGE,
        _ => false
    };

    private void Press(int intIndex)
    {
        Btn obj = _lstBtn[intIndex];
        if (!IsEnabled(obj)) return;
        if (obj.Id is ID_OPEN or ID_CLOSE or ID_POWER) Destroy();
        else if (obj.Id != ID_FULL && IsSelected(obj)) return; // đang ở mức này rồi, khỏi gửi lại
        _fnCommand(obj.Id);
        if (_boolClosed) return;
        _objState = _fnState();
        InvalidateRect(_ptrHwnd, IntPtr.Zero, false);
    }

    // ---- Số liệu: đọc ở luồng phụ, chỉ khi bảng đang mở ----

    private void Refresh()
    {
        if (Interlocked.Exchange(ref _intBusy, 1) == 1) return;
        Task.Run(() =>
        {
            try
            {
                lock (_objLock)
                {
                    if (_boolClosed) return;
                    bool boolFirst = _objSampler == null;
                    _objSampler ??= new Sampler(_objAcpi);
                    LogRow objRow = _objSampler.Take(ControlConfig.Load().Get("rest_dw", 0) is > 0 and var i ? i / 10.0 : null);
                    if (boolFirst) objRow = objRow with { CpuW = _objLast?.CpuW, WallW = _objLast?.WallW ?? 0 }; // bộ đếm W cần 2 lần đọc
                    var objMem = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
                    GlobalMemoryStatusEx(ref objMem);
                    double dblTotal = objMem.ullTotalPhys / 1073741824.0, dblUsed = dblTotal - objMem.ullAvailPhys / 1073741824.0;
                    bool? boolEco = _objAcpi.DeviceGet(0x00090020) switch { 1 => true, 0 => false, _ => null };
                    _objSnap = new Snap(objRow, Rpm(AsusAcpi.FAN_CPU), Rpm(AsusAcpi.FAN_GPU), boolEco, dblTotal > 0 ? dblUsed * 100 / dblTotal : 0, dblUsed, dblTotal);
                }
                PostMessageW(_ptrHwnd, WM_SNAP, 0, 0);
            }
            catch (Exception ex) { _fnError(ex); }
            finally { Interlocked.Exchange(ref _intBusy, 0); }
        });
    }

    // Firmware trả đơn vị 100 vòng/phút
    private int? Rpm(uint intId)
    {
        if (_objAcpi.DeviceGet(intId) is not int i) return null;
        if (i < 0) i += 65536;
        return i is >= 0 and < 200 ? i * 100 : null;
    }

    // ---- Vẽ ----

    private void Paint(IntPtr ptrHwnd)
    {
        IntPtr ptrScreen = BeginPaint(ptrHwnd, out PAINTSTRUCT objPs);
        IntPtr ptrDc = CreateCompatibleDC(ptrScreen), ptrBmp = CreateCompatibleBitmap(ptrScreen, _objSize.Right, _objSize.Bottom);
        IntPtr ptrOldBmp = SelectObject(ptrDc, ptrBmp), ptrOldFont = SelectObject(ptrDc, _ptrFontText);

        var objStart = new GDIPLUSSTARTUP { Version = 1 };
        if (GdiplusStartup(out IntPtr ptrToken, ref objStart, IntPtr.Zero) == 0)
        {
            GdipCreateFromHDC(ptrDc, out IntPtr ptrG);
            GdipSetSmoothingMode(ptrG, 4);
            GdipSetPixelOffsetMode(ptrG, 4);
            GdipGraphicsClear(ptrG, BG);
            for (int i = 0; i < 2; i++) Round(ptrG, Box(PAD + i * 168, 62, 160, 84), S(10), GROUP);
            for (int i = 0; i < 3; i++) Round(ptrG, Box(PAD + i * 112, 154, 104, 68), S(10), GROUP);
            foreach (Group o in _lstGroup) Round(ptrG, Box(o.X, o.Y, o.W, 32), S(8), GROUP);
            for (int i = 0; i < _lstBtn.Count; i++)
            {
                Btn b = _lstBtn[i];
                RECT r = Box(b.X, b.Y, b.W, b.H);
                bool boolPower = b.Id == ID_POWER, boolClose = b.Id == ID_CLOSE, boolOpen = b.Id == ID_OPEN || boolClose || boolPower, boolHot = IsEnabled(b) && (_intHover == i || _intDown == i);
                int intR = S(boolOpen ? 8 : 6);
                if (_intFocus == i)
                {
                    int e = S(2);
                    Round(ptrG, new RECT { Left = r.Left - e, Top = r.Top - e, Right = r.Right + e, Bottom = r.Bottom + e }, intR + e, RING);
                    if (!boolOpen) Round(ptrG, r, intR, GROUP);
                }
                if (boolPower) Round(ptrG, r, intR, boolHot ? DANGER_HOVER : DANGER_BG);
                else if (boolClose) Round(ptrG, r, intR, boolHot ? SELECTED : HOVER);
                else if (boolOpen) Round(ptrG, r, intR, boolHot ? PRIMARY_HOVER : PRIMARY);
                else if (IsSelected(b)) Round(ptrG, r, intR, SELECTED);
                else if (boolHot) Round(ptrG, r, intR, HOVER);
            }
            GdipDeleteGraphics(ptrG);
            GdiplusShutdown(ptrToken);
        }

        SetBkMode(ptrDc, 1);
        PaintText(ptrDc);
        BitBlt(ptrScreen, 0, 0, _objSize.Right, _objSize.Bottom, ptrDc, 0, 0, 0xCC0020);
        SelectObject(ptrDc, ptrOldFont);
        SelectObject(ptrDc, ptrOldBmp);
        DeleteObject(ptrBmp);
        DeleteDC(ptrDc);
        EndPaint(ptrHwnd, ref objPs);
    }

    private void PaintText(IntPtr ptrDc)
    {
        const uint LEFT = 0x24, CENTER = 0x825, DOTS = 0x8000; // SINGLELINE | VCENTER, + CENTER | NOPREFIX, END_ELLIPSIS
        Snap? s = _objSnap;
        LogRow? r = s?.Row ?? _objLast;
        void Line(string strText, IntPtr ptrFont, uint intColor, int x, int y, int w, int h) => Text(ptrDc, strText, ptrFont, intColor, Box(x, y, w, h), LEFT | DOTS);
        void Card(int x, string strLabel, string strValue, uint intColor, string strSub)
        {
            Line(strLabel, _ptrFontText, MUTED, x + 12, 70, 136, 16);
            Line(strValue, _ptrFontBig, intColor, x + 12, 88, 136, 32);
            Line(strSub, _ptrFontText, MUTED, x + 12, 122, 140, 16);
        }
        void Tile(int i, string strLabel, string strValue, string strSub)
        {
            int x = PAD + i * 112 + 10;
            Line(strLabel, _ptrFontText, MUTED, x, 161, 90, 16);
            Line(strValue, _ptrFontMid, TEXT, x, 178, 90, 22);
            Line(strSub, _ptrFontText, MUTED, x, 200, 92, 16);
        }

        Line("LaptopCare", _ptrFontTitle, TEXT, PAD, 12, INNER, 22);
        Line(_objState.Note, _ptrFontText, _objState.Active ? MUTED : WARNING, PAD, 35, INNER, 18);

        Card(PAD, "CPU", r?.CpuC is int c ? $"{c}°C" : "–", Heat(r?.CpuC, 80, 90), Join(Fan(s?.CpuFan), Watt(r?.CpuW)));
        bool boolOff = r?.Dgpu == 0;
        Card(PAD + 168, "Card rời", boolOff ? "Tắt" : r?.GpuC is int g ? $"{g}°C" : r?.Dgpu == 1 ? "Ngủ" : "–", boolOff ? TEXT : Heat(r?.GpuC, 75, 86), Join(Fan(s?.GpuFan), Watt(r?.GpuW)));

        Tile(0, "Cả máy", r == null ? "–" : r.Ac ? r.WallW > 0 ? $"~{r.WallW:0} W" : "–" : $"{r.DischargeW:0} W", r is { Ac: false } ? "đang xả pin" : "từ ổ cắm");
        Tile(1, "Pin", r?.BatteryPct is double p ? $"{p:0}%" : "–", r is { Ac: true } ? r.ChargeW >= 1 ? $"đang sạc {r.ChargeW:0} W" : "cắm điện" : "chạy pin");
        Tile(2, "RAM", s == null ? "–" : $"{s.RamPct:0}%", s == null ? "" : $"{Num(s.RamUsed)}/{Num(s.RamTotal)} GB");

        foreach (Group o in _lstGroup) Line(o.Label(), _ptrFontText, MUTED, o.X, o.Y - 20, o.W, 16);
        foreach (Btn b in _lstBtn)
            Text(ptrDc, b.Label, _ptrFontBtn, b.Id == ID_OPEN ? CARD : b.Id == ID_POWER ? DANGER : b.Id == ID_CLOSE || IsSelected(b) ? TEXT : IsEnabled(b) ? MUTED : DISABLED, Box(b.X, b.Y, b.W, b.H), CENTER | DOTS);
    }

    // Ngưỡng lúc chơi game trong PLAN.md: dưới mức này để màu thường, khỏi báo động nhầm
    private static uint Heat(int? intC, int intWarn, int intHot) => intC >= intHot ? DANGER : intC >= intWarn ? WARNING : TEXT;
    private static string Fan(int? i) => i switch { null => "", 0 => "quạt nghỉ", _ => (i >= 1000 ? $"{i / 1000}.{i % 1000:000}" : $"{i}") + " RPM" };
    private static string Watt(double? d) => d is double w ? $"{w:0} W" : "";
    private static string Join(string a, string b) => a.Length > 0 && b.Length > 0 ? $"{a} · {b}" : a + b;
    private static string Num(double d) => d.ToString("0.0").Replace('.', ',');

    private int Hit(IntPtr ptrL)
    {
        int x = (short)((long)ptrL & 0xFFFF), y = (short)((long)ptrL >> 16 & 0xFFFF);
        return _lstBtn.FindIndex(b => Box(b.X, b.Y, b.W, b.H) is var r && x >= r.Left && x < r.Right && y >= r.Top && y < r.Bottom);
    }

    private void Set(ref int intField, int intValue)
    {
        if (intField == intValue) return;
        intField = intValue;
        InvalidateRect(_ptrHwnd, IntPtr.Zero, false);
    }

    private void Destroy()
    {
        if (_boolClosed) return;
        _boolClosed = true;
        _intClosedAt = Environment.TickCount64;
        DestroyWindow(_ptrHwnd);
    }

    private void Free()
    {
        _boolClosed = true;
        foreach (IntPtr ptr in new[] { _ptrFontTitle, _ptrFontBig, _ptrFontMid, _ptrFontText, _ptrFontBtn }) DeleteObject(ptr);
        Task.Run(() => { lock (_objLock) { _objSampler?.Dispose(); _objSampler = null; } }); // có thể đang đọc dở
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength, dwMemoryLoad;
        public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll")] private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX obj);
    [DllImport("user32.dll")] private static extern bool UpdateWindow(IntPtr ptrHwnd);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
}
