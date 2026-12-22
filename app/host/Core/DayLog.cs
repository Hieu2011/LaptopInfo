// Nhật ký nhiệt/điện: 1 dòng mỗi phút, 1 file CSV mỗi ngày, giữ 90 ngày. Author: Nguyễn Trung Hiếu
using System.Globalization;

namespace LaptopCare.Core;

/// <param name="WallW">Ước tính W kéo từ ổ cắm (0 khi chạy pin)</param>
/// <param name="Dgpu">0 = ngắt, 1 = ngủ, 2 = thức</param>
internal sealed record LogRow(DateTime Time, bool Ac, double? BatteryPct, int? CpuC, int? GpuC, double? CpuW, double? GpuW, double ChargeW, double DischargeW, double WallW, double? CpuLoad, int Dgpu);

internal static class DayLog
{
    public const int KEEP_DAYS = 90;
    public static readonly string DIR = Path.Combine(ControlConfig.DIR, "log");
    private const string HEADER = "time,ac,battery,cpu_c,gpu_c,cpu_w,gpu_w,charge_w,discharge_w,wall_w,cpu_load,dgpu";

    public static string FileOf(DateTime dt) => Path.Combine(DIR, dt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".csv");

    public static void Append(IReadOnlyList<LogRow> lstRows)
    {
        Directory.CreateDirectory(DIR);
        foreach (IGrouping<DateTime, LogRow> objDay in lstRows.GroupBy(r => r.Time.Date))
        {
            string strFile = FileOf(objDay.Key);
            bool boolNew = !File.Exists(strFile);
            using var objFs = new FileStream(strFile, FileMode.Append, FileAccess.Write, FileShare.Read);
            using var objW = new StreamWriter(objFs);
            if (boolNew) objW.WriteLine(HEADER);
            foreach (LogRow r in objDay)
                objW.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"{r.Time:HH:mm},{(r.Ac ? 1 : 0)},{r.BatteryPct:0.#},{r.CpuC},{r.GpuC},{r.CpuW:0.#},{r.GpuW:0.#},{r.ChargeW:0.#},{r.DischargeW:0.#},{r.WallW:0.#},{r.CpuLoad:0.#},{r.Dgpu}"));
        }
    }

    public static List<LogRow> Read(DateTime dtDay)
    {
        var lst = new List<LogRow>();
        string strFile = FileOf(dtDay);
        if (!File.Exists(strFile)) return lst;
        using var objFs = new FileStream(strFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var objR = new StreamReader(objFs);
        while (objR.ReadLine() is string strLine)
        {
            string[] a = strLine.Split(',');
            // Bỏ dòng tiêu đề / dòng ghi dở khi mất điện
            if (a.Length != 12 || !TimeSpan.TryParseExact(a[0], @"hh\:mm", CultureInfo.InvariantCulture, out TimeSpan objT)) continue;
            lst.Add(new LogRow(dtDay.Date + objT, a[1] == "1", Dbl(a[2]), (int?)Dbl(a[3]), (int?)Dbl(a[4]), Dbl(a[5]), Dbl(a[6]),
                Dbl(a[7]) ?? 0, Dbl(a[8]) ?? 0, Dbl(a[9]) ?? 0, Dbl(a[10]), (int)(Dbl(a[11]) ?? 0)));
        }
        return lst;
    }

    /// <summary>Xoá file quá 90 ngày, chỉ trong thư mục log của app và đúng dạng yyyy-MM-dd.csv.</summary>
    public static void Cleanup()
    {
        if (!Directory.Exists(DIR)) return;
        foreach (string strFile in Directory.GetFiles(DIR, "*.csv"))
            if (DateTime.TryParseExact(Path.GetFileNameWithoutExtension(strFile), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime dt)
                && dt < DateTime.Today.AddDays(-KEEP_DAYS))
                try { File.Delete(strFile); } catch (IOException) { }
    }

    private static double? Dbl(string s) => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double d) ? d : null;
}
