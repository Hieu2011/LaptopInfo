// Pin: số liệu tức thời (WMI root\wmi) + lịch sử dung lượng (powercfg /batteryreport). Author: Nguyễn Trung Hiếu
using System.Diagnostics;
using System.Management;
using System.Xml;
using System.Xml.Linq;

namespace LaptopCare.Services;

public sealed record BatteryLive(
    int? RemainingMWh, int? FullMWh, int? DesignMWh, double? Percent, double? HealthPercent,
    int? CycleCount, bool PowerOnline, bool Charging, bool Discharging, double? ChargeW, double? DischargeW);

public sealed record BatteryHistoryPoint(string Date, int FullMWh, int DesignMWh, double HealthPercent, int CycleCount, double AcHours, double DcHours);

public sealed record BatteryReport(
    string? Manufacturer, string? Chemistry, int DesignMWh, int FullMWh, int CycleCount,
    List<BatteryHistoryPoint> History, string GeneratedAt, double? RecentMinPercent, string? RecentMinDate);

public sealed record BatteryInfo(BatteryLive Live, BatteryReport? Report, string? ReplaceEstimate);

public sealed class BatteryService
{
    private static readonly XNamespace NS = "http://schemas.microsoft.com/battery/2012";
    private readonly SemaphoreSlim _objReportLock = new(1, 1);
    private BatteryReport? _objReport;
    private DateTime _dtReportAt = DateTime.MinValue;

    public BatteryLive GetLive(int? intDesignMWh)
    {
        int? intRemaining = null, intFull = null, intCycle = null, intChargeRate = null, intDischargeRate = null;
        bool boolOnline = false, boolCharging = false, boolDischarging = false;

        foreach (ManagementObject objRow in Query("BatteryStatus"))
        {
            intRemaining = ToInt(objRow["RemainingCapacity"]);
            intChargeRate = ToInt(objRow["ChargeRate"]);
            intDischargeRate = ToInt(objRow["DischargeRate"]);
            boolOnline = objRow["PowerOnline"] is true;
            boolCharging = objRow["Charging"] is true;
            boolDischarging = objRow["Discharging"] is true;
        }
        foreach (ManagementObject objRow in Query("BatteryFullChargedCapacity")) intFull = ToInt(objRow["FullChargedCapacity"]);
        foreach (ManagementObject objRow in Query("BatteryCycleCount")) intCycle = ToInt(objRow["CycleCount"]);

        double? dblPercent = intRemaining.HasValue && intFull > 0 ? Math.Round(intRemaining.Value * 100.0 / intFull.Value, 1) : null;
        double? dblHealth = intFull.HasValue && intDesignMWh > 0 ? Math.Round(intFull.Value * 100.0 / intDesignMWh.Value, 1) : null;
        return new BatteryLive(intRemaining, intFull, intDesignMWh, dblPercent, dblHealth, intCycle,
            boolOnline, boolCharging, boolDischarging,
            intChargeRate > 0 ? intChargeRate / 1000.0 : null, intDischargeRate > 0 ? intDischargeRate / 1000.0 : null);
    }

    /// <summary>Báo cáo pin, cache 30 phút (powercfg mất ~1–2 giây).</summary>
    public async Task<BatteryReport?> GetReportAsync(bool boolForce = false, CancellationToken cancellationToken = default)
    {
        await _objReportLock.WaitAsync(cancellationToken);
        try
        {
            if (!boolForce && _objReport != null && DateTime.Now - _dtReportAt < TimeSpan.FromMinutes(30)) return _objReport;
            string strDir = Path.Combine(Path.GetTempPath(), "LaptopCare");
            Directory.CreateDirectory(strDir);
            string strFile = Path.Combine(strDir, "battery.xml");
            using (var objProc = Process.Start(new ProcessStartInfo("powercfg", $"/batteryreport /xml /output \"{strFile}\"")
                   { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true }))
            {
                if (objProc == null) return _objReport;
                using var objCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                objCts.CancelAfter(TimeSpan.FromSeconds(20));
                await objProc.WaitForExitAsync(objCts.Token);
            }
            _objReport = Parse(XDocument.Load(strFile));
            _dtReportAt = DateTime.Now;
            return _objReport;
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            return _objReport;
        }
        finally { _objReportLock.Release(); }
    }

    public async Task<BatteryInfo> GetInfoAsync(bool boolForce, CancellationToken cancellationToken = default)
    {
        BatteryReport? objReport = await GetReportAsync(boolForce, cancellationToken);
        BatteryLive objLive = GetLive(objReport?.DesignMWh);
        return new BatteryInfo(objLive, objReport, EstimateReplace(objReport));
    }

    private static BatteryReport Parse(XDocument objDoc)
    {
        XElement? objBat = objDoc.Root?.Element(NS + "Batteries")?.Element(NS + "Battery");
        int intDesign = ToInt(objBat?.Element(NS + "DesignCapacity")?.Value) ?? 0;
        int intFull = ToInt(objBat?.Element(NS + "FullChargeCapacity")?.Value) ?? 0;
        int intCycle = ToInt(objBat?.Element(NS + "CycleCount")?.Value) ?? 0;

        var lstHistory = new List<BatteryHistoryPoint>();
        foreach (XElement objEntry in objDoc.Root?.Element(NS + "History")?.Elements(NS + "HistoryEntry") ?? [])
        {
            int intD = ToInt(objEntry.Attribute("DesignCapacity")?.Value) ?? 0;
            int intF = ToInt(objEntry.Attribute("FullChargeCapacity")?.Value) ?? 0;
            if (intD <= 0 || intF <= 0) continue;
            string strStart = objEntry.Attribute("LocalStartDate")?.Value ?? "";
            string strEnd = objEntry.Attribute("LocalEndDate")?.Value ?? "";
            // Mốc gộp nhiều ngày có thể ghi giờ AC sai → giới hạn theo độ dài kỳ
            double dblPeriodH = DateTime.TryParse(strStart, out DateTime dtS) && DateTime.TryParse(strEnd, out DateTime dtE) ? (dtE - dtS).TotalHours : 24;
            double dblAc = Hours(objEntry.Attribute("ActiveAcTime")?.Value), dblDc = Hours(objEntry.Attribute("ActiveDcTime")?.Value);
            lstHistory.Add(new BatteryHistoryPoint(strStart.Split('T')[0], intF, intD, Math.Round(intF * 100.0 / intD, 1),
                ToInt(objEntry.Attribute("CycleCount")?.Value) ?? 0,
                dblAc > dblPeriodH ? 0 : dblAc, dblDc > dblPeriodH ? 0 : dblDc));
        }
        (double? dblMin, string? strMinDate) = RecentMin(objDoc);
        return new BatteryReport(objBat?.Element(NS + "Manufacturer")?.Value, objBat?.Element(NS + "Chemistry")?.Value,
            intDesign, intFull, intCycle, lstHistory, DateTime.Now.ToString("yyyy-MM-dd HH:mm"), dblMin, strMinDate);
    }

    /// <summary>% pin thấp nhất trong "Recent usage" (~7 ngày gần nhất) → dò lần xả sâu hằng tháng.</summary>
    private static (double? Percent, string? Date) RecentMin(XDocument objDoc)
    {
        double? dblMin = null;
        string? strDate = null;
        foreach (XElement objEntry in objDoc.Root?.Element(NS + "RecentUsage")?.Elements(NS + "UsageEntry") ?? [])
        {
            int intCharge = ToInt(objEntry.Attribute("ChargeCapacity")?.Value) ?? 0;
            int intFull = ToInt(objEntry.Attribute("FullChargeCapacity")?.Value) ?? 0;
            if (intCharge <= 0 || intFull <= 0) continue;
            double dblPct = Math.Round(intCharge * 100.0 / intFull, 1);
            if (dblMin.HasValue && dblPct >= dblMin) continue;
            dblMin = dblPct;
            strDate = objEntry.Attribute("LocalTimestamp")?.Value.Split('T')[0];
        }
        return (dblMin, strDate);
    }

    /// <summary>Hồi quy tuyến tính sức khoẻ theo ngày → năm chạm 60% (ngưỡng thay pin trong PLAN).</summary>
    private static string? EstimateReplace(BatteryReport? objReport)
    {
        if (objReport == null || objReport.History.Count < 2) return null;
        var lstPts = objReport.History
            .Select(p => (Day: DateTime.TryParse(p.Date, out DateTime dt) ? dt : (DateTime?)null, p.HealthPercent))
            .Where(p => p.Day.HasValue).Select(p => (X: (p.Day!.Value - DateTime.Today).TotalDays, Y: p.HealthPercent)).ToList();
        if (lstPts.Count < 2) return null;
        double dblSpan = lstPts.Max(p => p.X) - lstPts.Min(p => p.X);
        if (dblSpan < 60) return "Cần ≥ 2 tháng dữ liệu để ước tính";
        double dblMx = lstPts.Average(p => p.X), dblMy = lstPts.Average(p => p.Y);
        double dblSlope = lstPts.Sum(p => (p.X - dblMx) * (p.Y - dblMy)) / lstPts.Sum(p => (p.X - dblMx) * (p.X - dblMx));
        if (dblSlope >= 0) return "Chưa thấy chai";
        double dblDays = (60 - (dblMy - dblSlope * dblMx)) / dblSlope;
        return dblDays <= 0 ? "Đã dưới 60% — nên thay pin" : $"Khoảng {DateTime.Today.AddDays(dblDays):MM/yyyy} chạm 60%";
    }

    private static IEnumerable<ManagementObject> Query(string strClass)
    {
        var lst = new List<ManagementObject>();
        try
        {
            using var objSearcher = new ManagementObjectSearcher(@"root\wmi", $"SELECT * FROM {strClass}");
            foreach (ManagementObject objRow in objSearcher.Get()) lst.Add(objRow);
        }
        catch (ManagementException) { }
        return lst;
    }

    private static int? ToInt(object? objValue) =>
        objValue == null ? null : int.TryParse(objValue.ToString(), out int intValue) ? intValue : null;

    private static double Hours(string? strDuration)
    {
        if (string.IsNullOrEmpty(strDuration)) return 0;
        try { return Math.Round(Math.Min(XmlConvert.ToTimeSpan(strDuration).TotalHours, 24 * 366), 1); }
        catch (FormatException) { return 0; }
    }
}
