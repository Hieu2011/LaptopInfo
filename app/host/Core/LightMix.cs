// Hiệu ứng đèn phím "Tự chế": dãy 2–7 màu, dạng đổi, tốc độ. Author: Nguyễn Trung Hiếu
using System.Globalization;

namespace LaptopCare.Core;

internal sealed record LightMix(int[] Colors, int Shape, int Speed)
{
    public const int MIN = 2, MAX = 7, SMOOTH = 0, JUMP = 1, BREATHE = 2, FLASH = 3;
    private const int FLASH_MS = 200;
    public static readonly (string Name, int[] Colors)[] ARR_THEME =
    [
        ("Cầu vồng", [0xFF0000, 0xFF6000, 0xFFD000, 0x00FF00, 0x0060FF, 0x3000FF, 0xB000FF]),
        ("Hoàng hôn", [0xFF5000, 0xFF0060, 0x8000FF]),
        ("Biển", [0x0030FF, 0x00D0C0, 0x00FF40]),
        ("Neon", [0xFF0090, 0x9000FF, 0x0060FF])
    ];
    // Thời gian mỗi màu (ms) theo Chậm / Vừa / Nhanh; chớp đôi tối đa 2 cái mỗi giây cho đỡ hại mắt
    private static readonly int[][] ARR_HOLD = [[6000, 3000, 1200], [4000, 2000, 1000], [5000, 3000, 1600], [2000, 1400, 1000]];

    /// <summary>Bao lâu tính màu 1 lần (ms).</summary>
    public uint Interval => Shape == JUMP || Shape == SMOOTH && Speed == 0 ? 200u : 100u;

    public static LightMix Load(ControlConfig objCfg)
    {
        int[] arr = Parse(objCfg.GetText("mix_colors", ""));
        return new(arr.Length is < MIN or > MAX ? ARR_THEME[0].Colors : arr, Math.Clamp(objCfg.Get("mix_shape", SMOOTH), SMOOTH, FLASH), Math.Clamp(objCfg.Get("mix_speed", 1), 0, 2));
    }

    public static void SaveColors(ControlConfig objCfg, int[] arr)
    {
        if (arr.Length is < MIN or > MAX) throw new ArgumentException($"Dãy màu từ {MIN} tới {MAX} màu");
        objCfg.SetText("mix_colors", string.Join(',', arr.Select(i => (i & 0xFFFFFF).ToString("x6", CultureInfo.InvariantCulture))));
    }

    // Có 1 màu hỏng thì bỏ cả dãy, dùng Cầu vồng
    private static int[] Parse(string strText)
    {
        string[] arr = strText.Split(',');
        var arrRgb = new int[arr.Length];
        for (int i = 0; i < arr.Length; i++)
            if (arr[i].Length != 6 || !int.TryParse(arr[i], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out arrRgb[i])) return [];
        return arrRgb;
    }

    public bool Same(LightMix? obj) => obj != null && Shape == obj.Shape && Speed == obj.Speed && Colors.AsSpan().SequenceEqual(obj.Colors);

    /// <summary>Màu tại thời điểm intMs tính từ lúc bắt đầu, hết dãy thì lặp lại.</summary>
    public int At(long intMs)
    {
        int intHold = ARR_HOLD[Shape][Speed], intPart = (int)(intMs % intHold);
        long n = intMs / intHold;
        int intColor = Colors[n % Colors.Length];
        double t = (double)intPart / intHold;
        return Shape switch
        {
            SMOOTH => Mix(intColor, Colors[(n + 1) % Colors.Length], t),
            BREATHE => Mix(0, intColor, Math.Pow(Math.Sin(Math.PI * t), 2)), // đổi màu đúng lúc tối
            FLASH => intPart / FLASH_MS is 0 or 2 ? intColor : 0,
            _ => intColor
        };
    }

    public static int Mix(int a, int b, double t)
    {
        int One(int intShift) => (int)Math.Round((a >> intShift & 255) * (1 - t) + (b >> intShift & 255) * t) << intShift;
        return One(16) | One(8) | One(0);
    }
}
