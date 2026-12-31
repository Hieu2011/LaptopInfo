// Nhiệt & điện thời gian thực + báo cáo tiền điện từ nhật ký phút. Author: Nguyễn Trung Hiếu
using LaptopCare.Core;

namespace LaptopCare.Services;

public sealed record LivePoint(string Time, bool Ac, double? CpuW, double? GpuW, double RestW, double ChargeW, double DischargeW, double WallW, int? CpuC, int? GpuC, double? CpuLoad, string Dgpu);
public sealed record DayPoint(string Time, double? WallW, double? CpuC, double? GpuC);
public sealed record TodayInfo(double Kwh, double Cost, double WorkCost, double Hours, List<DayPoint> Points, bool AgentRunning, bool RestLearned);
public sealed record ReportDay(string Date, double Hours, double BatteryHours, double Kwh, double Cost, double WorkCost, double HomeCost, double AvgW, double MaxW, double? AvgCpuC, int? MaxCpuC, int? MaxGpuC, double DgpuHours);
public sealed record Tariff(int Tier, string Range, double Price);
/// <param name="Vat">0 = tự tính theo ngày</param>
public sealed record ReportInfo(List<ReportDay> Days, double Kwh, double Cost, double WorkCost, double HomeCost, double Hours, double AvgCostPerDay, double PricePerKwh, int Tier, int Vat, int VatNow, List<Tariff> Tariffs, string TariffFrom, bool AgentRunning);

internal sealed class PowerReportService(AsusAcpi objAcpi) : IDisposable
{
    private const int DEFAULT_TIER = 3, VAT_AUTO = 0, BUCKET_MIN = 5;
    private const string TARIFF_FROM = "01/11/2026";
    private static readonly DateTime DT_VAT_10 = new(2027, 1, 1); // hết đợt giảm thuế còn 8%
    // Giờ ở công ty Thứ 2–6; ngày lễ cố định theo dương lịch thì tính ở nhà
    private static readonly TimeSpan TS_WORK_FROM = new(8, 0, 0), TS_WORK_TO = new(16, 30, 0);
    private static readonly (int Day, int Month)[] ARR_HOLIDAY = [(1, 1), (30, 4), (1, 5), (2, 9)];
    // Giá bán lẻ sinh hoạt EVN 5 bậc, chưa VAT, QĐ 2892/QĐ-BCT
    private static readonly List<Tariff> LST_TARIFF =
    [
        new(1, "0–100 kWh", 1901), new(2, "101–200 kWh", 2289), new(3, "201–400 kWh", 2894), new(4, "401–700 kWh", 3456), new(5, "Từ 701 kWh", 3844)
    ];
    private readonly Lazy<Sampler> _objSampler = new(() => new Sampler(objAcpi));

    public LivePoint GetLive()
    {
        double? dblRest = Rest(ControlConfig.Load());
        LogRow r = _objSampler.Value.Take(dblRest);
        double dblRestW = r.Ac ? Math.Max(0, r.WallW * Sampler.ADAPTER_EFFICIENCY - (r.CpuW ?? 0) - (r.GpuW ?? 0) - r.ChargeW) : Math.Max(0, r.DischargeW - (r.CpuW ?? 0) - (r.GpuW ?? 0));
        return new LivePoint(r.Time.ToString("HH:mm:ss"), r.Ac, r.CpuW, r.GpuW, Math.Round(dblRestW, 1), Math.Round(r.ChargeW, 1), Math.Round(r.DischargeW, 1), r.WallW,
            r.CpuC, r.GpuC, r.CpuLoad, r.Dgpu switch { 0 => "off", 1 => "sleep", _ => "on" });
    }

    public TodayInfo GetToday()
    {
        AgentLink.Flush();
        ControlConfig objCfg = ControlConfig.Load();
        List<LogRow> lst = DayLog.Read(DateTime.Today);
        List<DayPoint> lstPoints = lst.GroupBy(r => (int)r.Time.TimeOfDay.TotalMinutes / BUCKET_MIN)
            .Select(g => new DayPoint($"{g.Key * BUCKET_MIN / 60:00}:{g.Key * BUCKET_MIN % 60:00}", Avg(g.Select(r => (double?)r.WallW)), Avg(g.Select(r => (double?)r.CpuC)), Avg(g.Select(r => (double?)r.GpuC))))
            .ToList();
        // Chèn khoảng trống khi máy ngủ/tắt để đường không nối liền
        for (int i = lstPoints.Count - 1; i > 0; i--)
            if (TimeSpan.Parse(lstPoints[i].Time) - TimeSpan.Parse(lstPoints[i - 1].Time) > TimeSpan.FromMinutes(BUCKET_MIN * 2))
                lstPoints.Insert(i, new DayPoint(TimeSpan.Parse(lstPoints[i - 1].Time).Add(TimeSpan.FromMinutes(BUCKET_MIN)).ToString(@"hh\:mm"), null, null, null));
        double dblKwh = lst.Sum(r => r.WallW) / 60_000;
        return new TodayInfo(Math.Round(dblKwh, 3), Math.Round(dblKwh * Price(objCfg, DateTime.Today)), Math.Round(WorkKwh(lst) * Price(objCfg, DateTime.Today)), Math.Round(lst.Count / 60.0, 1), lstPoints, AgentLink.IsRunning, Rest(objCfg) != null);
    }

    public ReportInfo GetReport(int intDays)
    {
        intDays = Math.Clamp(intDays, 1, DayLog.KEEP_DAYS);
        AgentLink.Flush();
        ControlConfig objCfg = ControlConfig.Load();
        var lstDays = new List<ReportDay>();
        for (int i = intDays - 1; i >= 0; i--)
        {
            DateTime dt = DateTime.Today.AddDays(-i);
            List<LogRow> lst = DayLog.Read(dt);
            if (lst.Count == 0) continue;
            List<LogRow> lstAc = lst.Where(r => r.Ac).ToList();
            double dblKwh = lst.Sum(r => r.WallW) / 60_000, dblPrice = Price(objCfg, dt); // mỗi dòng = 1 phút
            double dblCost = Math.Round(dblKwh * dblPrice), dblWork = Math.Round(WorkKwh(lst) * dblPrice);
            lstDays.Add(new ReportDay(dt.ToString("yyyy-MM-dd"), Math.Round(lst.Count / 60.0, 1), Math.Round((lst.Count - lstAc.Count) / 60.0, 1),
                Math.Round(dblKwh, 3), dblCost, dblWork, dblCost - dblWork, lstAc.Count > 0 ? Math.Round(lstAc.Average(r => r.WallW), 1) : 0, Math.Round(lst.Max(r => r.WallW), 1),
                Avg(lst.Select(r => (double?)r.CpuC)), lst.Max(r => r.CpuC), lst.Max(r => r.GpuC), Math.Round(lst.Count(r => r.Dgpu == 2) / 60.0, 1)));
        }
        return new ReportInfo(lstDays, Math.Round(lstDays.Sum(d => d.Kwh), 2), lstDays.Sum(d => d.Cost), lstDays.Sum(d => d.WorkCost), lstDays.Sum(d => d.HomeCost), Math.Round(lstDays.Sum(d => d.Hours), 1),
            lstDays.Count > 0 ? Math.Round(lstDays.Average(d => d.Cost)) : 0, Math.Round(Price(objCfg, DateTime.Today)), Tier(objCfg), objCfg.Get("vat", VAT_AUTO), VatOf(objCfg, DateTime.Today), LST_TARIFF, TARIFF_FROM, AgentLink.IsRunning);
    }

    public static void SetTariff(int intTier, int intVat) => ControlConfig.Update(c =>
    {
        c.Set("price_tier", Math.Clamp(intTier, 1, LST_TARIFF.Count));
        c.Set("vat", Math.Clamp(intVat, 0, 20));
    });

    private static int Tier(ControlConfig c) => Math.Clamp(c.Get("price_tier", DEFAULT_TIER), 1, LST_TARIFF.Count);
    private static int VatOf(ControlConfig c, DateTime dt) => c.Get("vat", VAT_AUTO) is > 0 and var i ? i : dt < DT_VAT_10 ? 8 : 10;
    private static double Price(ControlConfig c, DateTime dt) => LST_TARIFF[Tier(c) - 1].Price * (1 + VatOf(c, dt) / 100.0);
    private static double WorkKwh(List<LogRow> lst) => lst.Where(r => IsWork(r.Time)).Sum(r => r.WallW) / 60_000;
    private static bool IsWork(DateTime dt) => dt.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday) && !ARR_HOLIDAY.Contains((dt.Day, dt.Month)) && dt.TimeOfDay >= TS_WORK_FROM && dt.TimeOfDay < TS_WORK_TO;
    private static double? Rest(ControlConfig c) => c.Get("rest_dw", 0) is > 0 and var i ? i / 10.0 : null;
    private static double? Avg(IEnumerable<double?> lst) => lst.Average() is double d ? Math.Round(d, 1) : null;

    public void Dispose() { if (_objSampler.IsValueCreated) _objSampler.Value.Dispose(); }
}
