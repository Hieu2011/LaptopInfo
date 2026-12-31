// Gọi thẳng các service đọc số liệu / gửi lệnh, không qua JSON. Author: Nguyễn Trung Hiếu
using LaptopCare.Services;

namespace LaptopCare.Lite;

internal sealed record CareInfo(int? ChargeLimit, double? Percent, bool PowerOnline, double? RecentMinPercent, string? RecentMinDate, Dictionary<string, string> Done);

internal sealed class Api : IDisposable
{
    public const string CARE_DRAIN = "drain30";
    private const double DRAIN_PERCENT = 35;
    private readonly AsusAcpi _objAcpi = new();
    private readonly SystemService _objSystem = new();
    private readonly ChecklistStore _objChecklist = new();
    private readonly MaintenanceService _objMaint = new();

    public readonly BatteryService Battery = new();
    public readonly HealthService Health = new();
    public readonly CleanerService Cleaner = new();
    public readonly AppService Apps = new();
    public readonly ControlService Control;
    public readonly PowerReportService Report;

    public Api()
    {
        Control = new ControlService(_objAcpi);
        Report = new PowerReportService(_objAcpi);
    }

    /// <summary>Gọi trước khi dựng cửa sổ: phần chậm chạy song song, hiện khung là có số.</summary>
    public void Warm()
    {
        _ = Task.Run(_objSystem.WarmPower);
        _ = Task.Run(() => Battery.GetReportAsync());
    }

    public async Task<OverviewInfo> GetOverviewAsync()
    {
        BatteryReport? objReport = await Battery.GetReportAsync().ConfigureAwait(false);
        return _objSystem.GetOverview(Battery.GetLive(objReport?.DesignMWh));
    }

    /// <summary>Checklist "Giữ pin bền": tự dò mục đo được, kèm ngày anh tự tick.</summary>
    public async Task<CareInfo> GetCareAsync()
    {
        BatteryReport? objReport = await Battery.GetReportAsync().ConfigureAwait(false);
        if (objReport is { RecentMinPercent: <= DRAIN_PERCENT, RecentMinDate: not null }) _objChecklist.Touch(CARE_DRAIN, objReport.RecentMinDate);
        BatteryLive objLive = Battery.GetLive(objReport?.DesignMWh);
        return new CareInfo(_objSystem.GetGHelper().ChargeLimit, objLive.Percent, objLive.PowerOnline, objReport?.RecentMinPercent, objReport?.RecentMinDate, _objChecklist.GetAll());
    }

    public Task<CareInfo> SetCareAsync(string strId, bool boolDone) { _objChecklist.Set(strId, boolDone); return GetCareAsync(); }

    public async Task<MaintInfo> GetMaintAsync()
    {
        await GetCareAsync().ConfigureAwait(false); // cập nhật ngày xả pin dò được
        return _objMaint.Get(_objChecklist.GetAll().GetValueOrDefault(CARE_DRAIN));
    }

    public MaintInfo SetMaint(string strId, bool boolDone) { MaintenanceService.Set(strId, boolDone); return _objMaint.Get(null); }

    public void Dispose()
    {
        _objSystem.Dispose();
        Report.Dispose();
        _objAcpi.Dispose();
    }
}
