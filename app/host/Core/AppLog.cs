// Nhật ký app ăn máy: mỗi phút 3 app ăn CPU + 3 app ăn RAM nhất, giữ 30 ngày. Chỉ ghi tên app. Author: Nguyễn Trung Hiếu
using System.Globalization;

namespace LaptopCare.Core;

internal sealed record AppUse(string Name, double Value);
internal sealed record AppLogRow(DateTime Time, double MemPct, List<AppUse> Cpu, List<AppUse> Mem);

internal static class AppLog
{
    public const int KEEP_DAYS = 30;
    private const int TOP = 3;
    private const double MIN_CPU = 0.5;
    public static readonly string DIR = Path.Combine(DayLog.DIR, "apps");

    private static string FileOf(DateTime dt) => Path.Combine(DIR, dt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".txt");

    public static AppLogRow ToRow(List<AppRow> lstApps) => new(DateTime.Now, AppUsage.Memory().Pct,
        lstApps.Where(a => a.Cpu >= MIN_CPU).OrderByDescending(a => a.Cpu).Take(TOP).Select(a => new AppUse(a.Name, a.Cpu ?? 0)).ToList(),
        lstApps.OrderByDescending(a => a.MemMB).Take(TOP).Select(a => new AppUse(a.Name, a.MemMB)).ToList());

    // giờ|% RAM|app:%CPU/app:%CPU|app:MB/app:MB — các dấu | : / không có trong tên file
    public static void Append(IReadOnlyList<AppLogRow> lstRows)
    {
        Directory.CreateDirectory(DIR);
        foreach (IGrouping<DateTime, AppLogRow> objDay in lstRows.GroupBy(r => r.Time.Date))
        {
            using var objFs = new FileStream(FileOf(objDay.Key), FileMode.Append, FileAccess.Write, FileShare.Read);
            using var objW = new StreamWriter(objFs);
            foreach (AppLogRow r in objDay)
                objW.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{r.Time:HH:mm}|{r.MemPct:0}|{Join(r.Cpu, "0.#")}|{Join(r.Mem, "0")}"));
        }
    }

    public static List<AppLogRow> Read(DateTime dtDay)
    {
        var lst = new List<AppLogRow>();
        string strFile = FileOf(dtDay);
        if (!File.Exists(strFile)) return lst;
        using var objFs = new FileStream(strFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var objR = new StreamReader(objFs);
        while (objR.ReadLine() is string strLine)
        {
            string[] a = strLine.Split('|');
            if (a.Length != 4 || !TimeSpan.TryParseExact(a[0], @"hh\:mm", CultureInfo.InvariantCulture, out TimeSpan objT)
                || !double.TryParse(a[1], CultureInfo.InvariantCulture, out double dblMem)) continue; // dòng ghi dở khi mất điện
            lst.Add(new AppLogRow(dtDay.Date + objT, dblMem, Split(a[2]), Split(a[3])));
        }
        return lst;
    }

    /// <summary>Xoá file quá 30 ngày, chỉ đúng dạng yyyy-MM-dd.txt trong thư mục của app.</summary>
    public static void Cleanup()
    {
        if (!Directory.Exists(DIR)) return;
        foreach (string strFile in Directory.GetFiles(DIR, "*.txt"))
            if (DateTime.TryParseExact(Path.GetFileNameWithoutExtension(strFile), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime dt)
                && dt < DateTime.Today.AddDays(-KEEP_DAYS))
                try { File.Delete(strFile); } catch (IOException) { }
    }

    private static string Join(List<AppUse> lst, string strFormat) =>
        string.Join('/', lst.Select(a => a.Name + ":" + a.Value.ToString(strFormat, CultureInfo.InvariantCulture)));

    private static List<AppUse> Split(string s)
    {
        var lst = new List<AppUse>();
        foreach (string strPart in s.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            int i = strPart.LastIndexOf(':');
            if (i > 0 && double.TryParse(strPart.AsSpan(i + 1), CultureInfo.InvariantCulture, out double d)) lst.Add(new AppUse(strPart[..i], d));
        }
        return lst;
    }
}
