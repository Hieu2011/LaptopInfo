// Tính màu đèn phím cho các hiệu ứng do app tự đổi: nhiệt, card, pin, màn hình, nhạc, tự chế. Author: Nguyễn Trung Hiếu
using System.Runtime.InteropServices;
using LaptopCare.Core;
using LaptopCare.Services;
using static LaptopCare.Agent.ConfirmDialog;

namespace LaptopCare.Agent;

internal sealed class LightEffect(AsusAcpi objAcpi, MachineControl objControl)
{
    private const int GREEN = 0x00FF00, YELLOW = 0xFFFF00, RED = 0xFF0000, BLUE = 0x0000FF;
    private const int SCREEN_W = 64, SCREEN_H = 5, METER_TICKS = 50; // ~5 giây hỏi lại loa mặc định
    private static readonly (int At, int Rgb)[] ARR_HEAT = [(20, BLUE), (40, GREEN), (65, YELLOW), (90, RED)];

    private volatile int _intColor = 0xFFFFFF, _intFull = 60;
    private double _dblPeak, _dblR, _dblG, _dblB;
    private IAudioMeterInformation? _objMeter;
    private int _intMeterTick;

    // Tự chế: đổi dãy màu / dạng / tốc độ thì chạy lại từ màu đầu
    private volatile LightMix? _objMix;
    private long _intMixAt;

    /// <summary>Gọi sau Load.</summary>
    public uint Interval(int intEffect) => intEffect switch
    {
        MachineControl.EFFECT_SCREEN => 1_000,
        MachineControl.EFFECT_MUSIC => 100,
        MachineControl.EFFECT_BATTERY => 10_000,
        MachineControl.EFFECT_MIX => _objMix?.Interval ?? 200,
        _ => 3_000
    };

    public void Load(ControlConfig objCfg)
    {
        (_intColor, _intFull) = (objCfg.Get("kbd_color", 0xFFFFFF), Math.Clamp(objCfg.ChargeLimit, 60, 100));
        LightMix objNew = LightMix.Load(objCfg);
        if (objNew.Same(_objMix)) return;
        Interlocked.Exchange(ref _intMixAt, Environment.TickCount64);
        _objMix = objNew;
    }

    /// <summary>Màu cần hiện lúc này; null = không đọc được thì giữ màu cũ. Gọi lần lượt, không song song.</summary>
    public int? Next(int intEffect)
    {
        if (intEffect != MachineControl.EFFECT_MUSIC) ReleaseMeter();
        return intEffect switch
        {
            MachineControl.EFFECT_HEAT => objAcpi.DeviceGet(AsusAcpi.TEMP_CPU) is > 0 and < 120 and var i ? Scale(ARR_HEAT, i) : null,
            MachineControl.EFFECT_GPU => objControl.GetEco() switch { true => GREEN, false => RED, _ => null },
            MachineControl.EFFECT_BATTERY => GetSystemPowerStatus(out SYSTEM_POWER_STATUS obj) && obj.BatteryLifePercent <= 100 ? Battery(obj.BatteryLifePercent, _intFull) : null,
            MachineControl.EFFECT_SCREEN => Screen(),
            MachineControl.EFFECT_MUSIC => Music(),
            MachineControl.EFFECT_MIX => _objMix?.At(Environment.TickCount64 - Interlocked.Read(ref _intMixAt)),
            _ => null
        };
    }

    /// <summary>Xanh lá = đầy tới giới hạn sạc, không phải 100%.</summary>
    internal static int Battery(int intPct, int intFull) => Scale([(20, RED), ((20 + intFull) / 2, YELLOW), (intFull, GREEN)], intPct);

    internal static int Scale((int At, int Rgb)[] arr, int intValue)
    {
        if (intValue <= arr[0].At) return arr[0].Rgb;
        for (int i = 1; i < arr.Length; i++)
            if (intValue <= arr[i].At) return LightMix.Mix(arr[i - 1].Rgb, arr[i].Rgb, (double)(intValue - arr[i - 1].At) / (arr[i].At - arr[i - 1].At));
        return arr[^1].Rgb;
    }

    // ---- Theo nhạc: chỉ đọc mức âm lượng Windows đã tính sẵn, không thu âm ----

    private int? Music()
    {
        if (_objMeter == null || ++_intMeterTick >= METER_TICKS) OpenMeter();
        float fltPeak = 0;
        if (_objMeter != null && _objMeter.GetPeakValue(out fltPeak) != 0) { ReleaseMeter(); fltPeak = 0; }
        _dblPeak = Math.Max(fltPeak, _dblPeak * 0.7); // lên ngay, xuống từ từ
        int intStep = (int)Math.Round(Math.Clamp(_dblPeak, 0, 1) * 12); // 12 nấc → ít phải gửi lệnh
        return LightMix.Mix(0, _intColor, 0.1 + 0.9 * intStep / 12);
    }

    private void OpenMeter()
    {
        ReleaseMeter();
        _intMeterTick = 0;
        _objMeter = Mic.OpenMeter();
    }

    private void ReleaseMeter()
    {
        if (_objMeter != null) Marshal.ReleaseComObject(_objMeter);
        _objMeter = null;
    }

    // ---- Theo màn hình: lấy 5 hàng điểm ngang màn chính (đọc cả màn 4K tốn CPU gấp ~60 lần), không lưu ảnh ----

    private int? Screen()
    {
        IntPtr ptrScreen = GetDC(IntPtr.Zero), ptrDc = CreateCompatibleDC(ptrScreen), ptrBmp = IntPtr.Zero, ptrOld = IntPtr.Zero;
        try
        {
            var objInfo = new BITMAPINFOHEADER { biSize = 40, biWidth = SCREEN_W, biHeight = -SCREEN_H, biPlanes = 1, biBitCount = 32 };
            ptrBmp = CreateDIBSection(ptrDc, ref objInfo, 0, out IntPtr ptrBits, IntPtr.Zero, 0);
            if (ptrBmp == IntPtr.Zero) return null;
            ptrOld = SelectObject(ptrDc, ptrBmp);
            SetStretchBltMode(ptrDc, 3); // COLORONCOLOR: nhẹ nhất
            int intW = GetSystemMetrics(0), intH = GetSystemMetrics(1);
            for (int i = 0; i < SCREEN_H; i++)
                if (!StretchBlt(ptrDc, 0, i, SCREEN_W, 1, ptrScreen, 0, intH * (2 * i + 1) / (2 * SCREEN_H), intW, 1, 0x00CC0020)) return null; // màn khoá
            GdiFlush();
            int[] arr = new int[SCREEN_W * SCREEN_H];
            Marshal.Copy(ptrBits, arr, 0, arr.Length);
            return Smooth(Dominant(arr));
        }
        finally
        {
            if (ptrOld != IntPtr.Zero) SelectObject(ptrDc, ptrOld);
            if (ptrBmp != IntPtr.Zero) DeleteObject(ptrBmp);
            DeleteDC(ptrDc);
            _ = ReleaseDC(IntPtr.Zero, ptrScreen);
        }
    }

    /// <summary>Trung bình, điểm càng đậm màu càng nặng → chữ trắng nền xám không át màu chính; rồi đẩy sáng cho hợp đèn.</summary>
    internal static (double R, double G, double B) Dominant(int[] arr)
    {
        double r = 0, g = 0, b = 0, dblSum = 0;
        foreach (int i in arr)
        {
            int x = i >> 16 & 255, y = i >> 8 & 255, z = i & 255;
            double w = 4 + Math.Max(x, Math.Max(y, z)) - Math.Min(x, Math.Min(y, z));
            (r, g, b, dblSum) = (r + x * w, g + y * w, b + z * w, dblSum + w);
        }
        (r, g, b) = (r / dblSum, g / dblSum, b / dblSum);
        double dblMax = Math.Max(r, Math.Max(g, b)), dblGray = Math.Min(r, Math.Min(g, b)) * 0.5;
        if (dblMax < 8) return (0, 0, 0);
        double k = Math.Clamp(dblMax * 1.5, 0, 255) / (dblMax - dblGray);
        return ((r - dblGray) * k, (g - dblGray) * k, (b - dblGray) * k);
    }

    private int Smooth((double R, double G, double B) c)
    {
        (_dblR, _dblG, _dblB) = ((_dblR + c.R) / 2, (_dblG + c.G) / 2, (_dblB + c.B) / 2);
        static int Step(double d) => Math.Min(255, (int)Math.Round(d / 8) * 8); // bỏ thay đổi li ti
        return Step(_dblR) << 16 | Step(_dblG) << 8 | Step(_dblB);
    }

    [StructLayout(LayoutKind.Sequential)] private struct SYSTEM_POWER_STATUS { public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag; public int BatteryLifeTime, BatteryFullLifeTime; }
    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFOHEADER { public uint biSize; public int biWidth, biHeight; public ushort biPlanes, biBitCount; public uint biCompression, biSizeImage; public int biXPelsPerMeter, biYPelsPerMeter; public uint biClrUsed, biClrImportant; }

    [DllImport("kernel32.dll")] private static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS obj);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int intIndex);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateDIBSection(IntPtr ptrDc, ref BITMAPINFOHEADER obj, uint intUsage, out IntPtr ptrBits, IntPtr ptrSection, uint intOffset);
    [DllImport("gdi32.dll")] private static extern int SetStretchBltMode(IntPtr ptrDc, int intMode);
    [DllImport("gdi32.dll")] private static extern bool StretchBlt(IntPtr ptrTo, int x, int y, int w, int h, IntPtr ptrFrom, int x2, int y2, int w2, int h2, uint intRop);
    [DllImport("gdi32.dll")] private static extern bool GdiFlush();
}
