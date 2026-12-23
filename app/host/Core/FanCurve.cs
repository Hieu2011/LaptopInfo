// Đường quạt 8 điểm: đọc của hãng, tính sẵn "Mát hơn", kiểm tra trước khi gửi. Author: Nguyễn Trung Hiếu
using LaptopCare.Services;

namespace LaptopCare.Core;

/// <summary>Raw = 8 nhiệt độ + 8 % đúng như BIOS trả; Duty = quy về mốc TEMPS; Min = mức thấp nhất được đặt.</summary>
internal sealed record FanFactory(byte[] Raw, int[] Duty, int[] Min);

internal static class FanCurve
{
    public const int FACTORY = 0, COOLER = 1, CUSTOM = 2;
    public static readonly int[] TEMPS = [40, 50, 60, 65, 70, 80, 90, 97];
    private static readonly int[] ARR_COOLER = [8, 18, 28, 35, 45, 62, 82, 95];
    private static readonly int[] ARR_FLOOR = [0, 0, 0, 0, 20, 25, 52, 52]; // sàn FX608 ở 30, 40… 100°C, dùng khi BIOS không trả
    private const int COOLER_EXTRA = 5;

    private const uint CPU_CURVE = 0x00110024, GPU_CURVE = 0x00110025, CPU_FLOOR = 0x00110026, GPU_FLOOR = 0x00110027;

    /// <summary>null = BIOS không hỗ trợ hoặc trả số lạ → không cho chỉnh quạt.</summary>
    public static FanFactory? ReadFactory(AsusAcpi objAcpi, int intMode, bool boolGpu)
    {
        uint intStatus = intMode switch { 1 => 2u, 2 => 1u, _ => 0u }; // ASUS đảo Turbo / Silent ở lệnh này
        return Parse(objAcpi.DeviceGetBuffer(boolGpu ? GPU_CURVE : CPU_CURVE, intStatus), objAcpi.DeviceGetBuffer(boolGpu ? GPU_FLOOR : CPU_FLOOR, 0));
    }

    public static FanFactory? Parse(byte[]? arrRaw, byte[]? arrFloorRaw)
    {
        if (arrRaw is not { Length: >= 16 }) return null;
        arrRaw = arrRaw[..16];
        if (!IsAscending(arrRaw[..8].Select(b => (int)b)) || !IsAscending(arrRaw[8..].Select(b => (int)b))) return null;
        if (arrRaw[7] is < 80 or > 110 || arrRaw[15] is < 50 or > 100) return null;

        int[] arrFloor = arrFloorRaw is { Length: >= 8 } ? arrFloorRaw[..8].Select(b => (int)b).ToArray() : ARR_FLOOR;
        if (!IsAscending(arrFloor) || arrFloor[7] is 0 or > 100) arrFloor = ARR_FLOOR;
        int[] arrDuty = TEMPS.Select(t => FactoryAt(arrRaw, t)).ToArray();
        int[] arrMin = TEMPS.Select(t => FloorAt(arrFloor, t)).ToArray();
        arrMin[7] = Math.Max(arrMin[7], arrRaw[15]); // mốc nóng nhất không được thua hãng
        for (int i = 0; i < 8; i++) arrDuty[i] = Math.Max(arrDuty[i], arrMin[i]);
        return new FanFactory(arrRaw, arrDuty, arrMin);
    }

    /// <summary>Luôn cao hơn hãng ở mọi mốc.</summary>
    public static int[] Cooler(FanFactory obj)
    {
        int[] arr = new int[8];
        for (int i = 0; i < 8; i++)
            arr[i] = Math.Max(i == 0 ? 0 : arr[i - 1], Math.Min(100, Math.Max(ARR_COOLER[i], obj.Duty[i] + COOLER_EXTRA)));
        return arr;
    }

    /// <summary>Lý do không được gửi; null = hợp lệ.</summary>
    public static string? Validate(int[]? arrDuty, FanFactory obj)
    {
        if (arrDuty is not { Length: 8 }) return "Đường quạt phải đủ 8 điểm";
        for (int i = 0; i < 8; i++)
        {
            if (arrDuty[i] is < 0 or > 100) return $"Mốc {TEMPS[i]}°C: phải từ 0 đến 100%";
            if (arrDuty[i] < obj.Min[i]) return $"Mốc {TEMPS[i]}°C: thấp nhất là {obj.Min[i]}% để máy không quá nóng";
            if (i > 0 && arrDuty[i] < arrDuty[i - 1]) return $"Mốc {TEMPS[i]}°C: nóng hơn thì quạt không được chậm lại";
        }
        return null;
    }

    public static byte[] ToBytes(int[] arrDuty) => TEMPS.Concat(arrDuty).Select(i => (byte)i).ToArray();

    public static bool Send(AsusAcpi objAcpi, byte[] arrCpu, byte[] arrGpu) => objAcpi.DeviceSet(CPU_CURVE, arrCpu) && objAcpi.DeviceSet(GPU_CURVE, arrGpu);

    // ---- Cấu hình ----

    public static int Kind(ControlConfig objCfg, int intMode) => Math.Clamp(objCfg.Get($"fan_{intMode}", FACTORY), FACTORY, CUSTOM);
    public static bool IsLocked(ControlConfig objCfg) => objCfg.Get("fan_lock", 0) == 1;
    private static string Key(int intMode, bool boolGpu, int i) => $"fan_{(boolGpu ? "gpu" : "cpu")}_{intMode}_{i}";
    /// <summary>Đường tự chỉnh đã lưu; chưa lưu hoặc hỏng → null.</summary>
    public static int[]? Saved(ControlConfig objCfg, int intMode, bool boolGpu, FanFactory obj)
    {
        int[] arr = Enumerable.Range(0, 8).Select(i => objCfg.Get(Key(intMode, boolGpu, i), -1)).ToArray();
        return Validate(arr, obj) == null ? arr : null;
    }
    public static void Save(ControlConfig objCfg, int intMode, bool boolGpu, int[] arrDuty)
    {
        for (int i = 0; i < 8; i++) objCfg.Set(Key(intMode, boolGpu, i), arrDuty[i]);
    }

    // Nhiều điểm trùng nhiệt độ (hãng hay để vậy) → lấy điểm cao nhất
    private static int FactoryAt(byte[] arr, int intTemp)
    {
        int intLast = -1;
        for (int i = 0; i < 8; i++) if (arr[i] <= intTemp) intLast = i;
        if (intLast < 0) return arr[8];
        if (intLast == 7) return arr[15];
        return Lerp(arr[intLast], arr[intLast + 8], arr[intLast + 1], arr[intLast + 9], intTemp);
    }

    private static int FloorAt(int[] arrFloor, int intTemp)
    {
        int i = Math.Clamp((intTemp - 30) / 10, 0, 7);
        return i == 7 ? arrFloor[7] : Lerp(30 + i * 10, arrFloor[i], 40 + i * 10, arrFloor[i + 1], intTemp);
    }

    private static int Lerp(int x0, int y0, int x1, int y1, int x) => (int)Math.Ceiling(y0 + (double)(y1 - y0) * (x - x0) / (x1 - x0)); // làm tròn lên = mát hơn

    private static bool IsAscending(IEnumerable<int> lst)
    {
        int intOld = 0;
        foreach (int i in lst) { if (i < intOld) return false; intOld = i; }
        return true;
    }
}

internal enum FanAction { None, Rescue, Alert }

/// <summary>Canh quạt: nóng mà quạt đứng 2 lần đo liền → cứu; đã cứu mà vẫn đứng → báo anh.</summary>
internal sealed class FanWatch
{
    public const int HOT_C = 75;
    private int _intBad;
    public bool IsRescued { get; private set; }

    /// <param name="intCpuFan">Số đọc thô: 0 = đứng, âm / null = không đọc được (bỏ qua)</param>
    public FanAction Step(int? intCpuC, int? intCpuFan, int? intGpuC, int? intGpuFan)
    {
        bool boolBad = intCpuC >= HOT_C && intCpuFan == 0 || intGpuC >= HOT_C && intGpuFan == 0;
        if (!boolBad)
        {
            _intBad = 0;
            if (intCpuFan > 0) IsRescued = false; // quay lại bình thường
            return FanAction.None;
        }
        if (++_intBad < 2) return FanAction.None;
        _intBad = 0;
        if (IsRescued) { IsRescued = false; return FanAction.Alert; }
        IsRescued = true;
        return FanAction.Rescue;
    }

    public void Reset() { _intBad = 0; IsRescued = false; }
}
