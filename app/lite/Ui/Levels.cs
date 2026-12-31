// Ngưỡng theo PLAN.md mục 6 và cách viết số. Author: Nguyễn Trung Hiếu
using System.Globalization;
using static LaptopCare.Lite.Ui.Theme;

namespace LaptopCare.Lite.Ui;

internal enum Level { Good, Warning, Critical, Unknown }

internal static class Levels
{
    public static readonly string[] TEXT_OF = ["Tốt", "Chú ý", "Cần xử lý", "Không rõ"];
    public static Color ColorOf(Level lv) => lv switch { Level.Good => GOOD, Level.Warning => WARNING, Level.Critical => CRITICAL, _ => DIM };

    public static Level CpuTemp(int? i, bool boolGaming) => i == null ? Level.Unknown
        : boolGaming ? i < 80 ? Level.Good : i < 90 ? Level.Warning : Level.Critical
        : i <= 55 ? Level.Good : i <= 70 ? Level.Warning : Level.Critical;
    public static Level GpuTemp(int? i) => i == null ? Level.Unknown : i < 75 ? Level.Good : i <= 85 ? Level.Warning : Level.Critical;
    public static Level BatteryHealth(double? d) => d == null ? Level.Unknown : d > 80 ? Level.Good : d >= 60 ? Level.Warning : Level.Critical;
    /// <summary>Đang cắm điện mà pin vượt giới hạn (lọt sạc).</summary>
    public static Level Charge(double? d, int? intLimit, bool boolPlugged) => d == null ? Level.Unknown : !boolPlugged || d <= (intLimit ?? 60) + 2 ? Level.Good : d <= 70 ? Level.Warning : Level.Critical;
    public static Level DiskFree(double d) => d > 20 ? Level.Good : d >= 15 ? Level.Warning : Level.Critical;
    /// <summary>% tuổi thọ ghi đã dùng; có lỗi đọc/ghi hoặc ổ tự báo nguy → đỏ luôn.</summary>
    public static Level Ssd(int? i, bool boolBad) => boolBad ? Level.Critical : i == null ? Level.Unknown : i < 70 ? Level.Good : i < 90 ? Level.Warning : Level.Critical;
    public static Level Ram(double d) => d < 75 ? Level.Good : d < 90 ? Level.Warning : Level.Critical;
}

internal static class Fmt
{
    private static readonly NumberFormatInfo VN = new() { NumberGroupSeparator = ".", NumberDecimalSeparator = "," };

    public static string Num(double? d, int intDigits = 0) => d is double v ? (Math.Round(v, intDigits, MidpointRounding.AwayFromZero) + 0.0).ToString("N" + intDigits, VN) : "—";
    public static string Money(double? d) => d == null ? "—" : Num(d) + " đ";
    public static string MB(double d) => d >= 1024 ? Num(d / 1024, 1) + " GB" : Num(d) + " MB";
    public static string Cpu(double? d) => Num(d, 1) + "%";
    public static string Bytes(double d) => d >= 1L << 30 ? Num(d / (1L << 30), 2) + " GB" : d >= 1 << 20 ? Num(d / (1 << 20)) + " MB" : Num(d / 1024) + " KB";
    /// <summary>yyyy-MM-dd → dd/MM hoặc dd/MM/yyyy.</summary>
    public static string Day(string? s, bool boolYear = false) => s is { Length: >= 10 } ? $"{s[8..10]}/{s[5..7]}{(boolYear ? "/" + s[..4] : "")}" : "—";
    /// <summary>yyyy-MM-dd HH:mm → dd/MM HH:mm.</summary>
    public static string Time(string s) => s.Length > 11 ? $"{s[8..10]}/{s[5..7]} {s[11..]}" : s;
}
