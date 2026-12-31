// RPC giữa giao diện (WebView2) và C#: {id, method, params} → {id, result | error}. Author: Nguyễn Trung Hiếu
using System.Text.Json;
using LaptopCare.Services;

namespace LaptopCare;

public sealed record CareInfo(int? ChargeLimit, double? Percent, bool PowerOnline, double? RecentMinPercent, string? RecentMinDate, Dictionary<string, string> Done);

public sealed class Bridge : IDisposable
{
    public static readonly JsonSerializerOptions JSON = new(JsonSerializerDefaults.Web);
    private const string CARE_DRAIN = "drain30";
    private const double DRAIN_PERCENT = 35;
    private static readonly string[] ARR_CARE_MANUAL = ["plugAfterBoot", CARE_DRAIN, "travel100"];
    private readonly SystemService _objSystem = new();
    private readonly BatteryService _objBattery = new();
    private readonly ChecklistStore _objChecklist = new();
    private readonly HealthService _objHealth = new();
    private readonly AsusAcpi _objAcpi = new();
    private readonly CleanerService _objCleaner = new();
    private readonly MaintenanceService _objMaint = new();
    private readonly AppService _objApps = new();
    private readonly ControlService _objControl;
    private readonly PowerReportService _objReport;
    private Task<object?>? _objFirstOverview;

    public Bridge()
    {
        _objControl = new ControlService(_objAcpi);
        _objReport = new PowerReportService(_objAcpi);
    }

    /// <summary>Lấy sẵn số liệu Tổng quan trong lúc WebView2 đang bật; lần gọi đầu dùng luôn.</summary>
    public void PrefetchOverview()
    {
        _ = Task.Run(_objSystem.WarmPower);
        _objFirstOverview = Task.Run(() => Dispatch("overview.get", false));
    }

    public async Task<string> HandleAsync(string strMessageJson, CancellationToken cancellationToken = default)
    {
        int intId = 0;
        try
        {
            using JsonDocument objDoc = JsonDocument.Parse(strMessageJson);
            JsonElement objRoot = objDoc.RootElement;
            intId = objRoot.GetProperty("id").GetInt32();
            string strMethod = objRoot.GetProperty("method").GetString() ?? "";
            bool boolForce = objRoot.TryGetProperty("params", out JsonElement objParams)
                && objParams.ValueKind == JsonValueKind.Object
                && objParams.TryGetProperty("force", out JsonElement objForce) && objForce.ValueKind == JsonValueKind.True;

            JsonElement objArgs = objRoot.TryGetProperty("params", out JsonElement objP) && objP.ValueKind == JsonValueKind.Object ? objP.Clone() : default;
            Task<object?>? objFirst = strMethod == "overview.get" ? Interlocked.Exchange(ref _objFirstOverview, null) : null;
            object? objResult = objFirst != null && !boolForce ? await objFirst : await Task.Run<object?>(() => Dispatch(strMethod, boolForce, objArgs, cancellationToken), cancellationToken);
            return JsonSerializer.Serialize(new { id = intId, result = objResult }, JSON);
        }
        catch (Exception ex)
        {
            return JsonSerializer.Serialize(new { id = intId, error = ex.Message }, JSON);
        }
    }

    public async Task<object?> Dispatch(string strMethod, bool boolForce, JsonElement objArgs = default, CancellationToken cancellationToken = default)
    {
        switch (strMethod)
        {
            case "care.get":
                return await GetCareAsync(cancellationToken);
            case "care.set":
                string strId = objArgs.ValueKind == JsonValueKind.Object && objArgs.TryGetProperty("id", out JsonElement objId) ? objId.GetString() ?? "" : "";
                if (!ARR_CARE_MANUAL.Contains(strId)) throw new ArgumentException($"Mục checklist không hợp lệ: '{strId}'");
                _objChecklist.Set(strId, objArgs.TryGetProperty("done", out JsonElement objDone) && objDone.ValueKind == JsonValueKind.True);
                return await GetCareAsync(cancellationToken);
            case "overview.get":
                BatteryReport? objReport = await _objBattery.GetReportAsync(false, cancellationToken);
                return _objSystem.GetOverview(_objBattery.GetLive(objReport?.DesignMWh));
            case "battery.get":
                return await _objBattery.GetInfoAsync(boolForce, cancellationToken);
            case "health.get":
                return _objHealth.Get();
            case "control.get":
                return _objControl.Get();
            case "control.set":
                return _objControl.Set(Str(objArgs, "key"), Int(objArgs, "value"), Int(objArgs, "mode"));
            case "control.gpu":
                return _objControl.SetGpu(Bool(objArgs, "eco"));
            case "control.preset":
                return _objControl.ApplyPreset(Int(objArgs, "slot", -1));
            case "control.presetSave":
                return _objControl.SavePreset(Int(objArgs, "slot", -1), Str(objArgs, "name"), Int(objArgs, "mode", -1), Int(objArgs, "eco", -1), Int(objArgs, "hz"), Int(objArgs, "gpuLimit", -1));
            case "control.presetDelete":
                return _objControl.DeletePreset(Int(objArgs, "slot", -1));
            case "control.takeover":
                return _objControl.Takeover(Bool(objArgs, "on"));
            case "fan.get":
                return _objControl.GetFan();
            case "fan.kind":
                return _objControl.SetFanKind(Int(objArgs, "mode", -1), Int(objArgs, "kind", -1));
            case "fan.save":
                return _objControl.SaveFan(Int(objArgs, "mode", -1), Ints(objArgs, "cpu"), Ints(objArgs, "gpu"));
            case "fan.unlock":
                return _objControl.UnlockFan();
            case "cleaner.scan":
                return _objCleaner.Scan();
            case "cleaner.clean":
                return _objCleaner.Clean(objArgs.GetProperty("ids").EnumerateArray().Select(e => e.GetString() ?? "").ToList());
            case "live.get":
                return _objReport.GetLive();
            case "live.today":
                return _objReport.GetToday();
            case "apps.get":
                return _objApps.Get(Str(objArgs, "open"));
            case "apps.icons":
                return _objApps.GetIcons(objArgs.GetProperty("names").EnumerateArray().Select(e => e.GetString() ?? "").ToArray());
            case "apps.at":
                return _objApps.GetAt(Int(objArgs, "minute"), 5);
            case "apps.close":
                return await _objApps.CloseAsync(Str(objArgs, "name"), cancellationToken);
            case "apps.kill":
                return await _objApps.KillAsync(Str(objArgs, "name"), cancellationToken);
            case "apps.restartShell":
                return await _objApps.RestartShellAsync(cancellationToken);
            case "report.get":
                return _objReport.GetReport(Int(objArgs, "days"));
            case "report.tariff":
                PowerReportService.SetTariff(Int(objArgs, "tier"), Int(objArgs, "vat"));
                return _objReport.GetReport(Int(objArgs, "days"));
            case "maint.set":
                MaintenanceService.Set(Str(objArgs, "id"), Bool(objArgs, "done"));
                return _objMaint.Get(null);
            case "maint.get":
                await GetCareAsync(cancellationToken); // cập nhật ngày xả pin dò được
                return _objMaint.Get(_objChecklist.GetAll().GetValueOrDefault(CARE_DRAIN));
            case "app.info":
                return new { version = typeof(Bridge).Assembly.GetName().Version?.ToString(3), machine = Environment.MachineName };
            default:
                throw new InvalidOperationException($"Không có method '{strMethod}'");
        }
    }

    /// <summary>Dữ liệu checklist "Giữ pin bền": tự dò mục đo được, kèm ngày anh tự tick.</summary>
    private async Task<CareInfo> GetCareAsync(CancellationToken cancellationToken)
    {
        BatteryReport? objReport = await _objBattery.GetReportAsync(false, cancellationToken);
        if (objReport is { RecentMinPercent: <= DRAIN_PERCENT, RecentMinDate: not null })
            _objChecklist.Touch(CARE_DRAIN, objReport.RecentMinDate);
        BatteryLive objLive = _objBattery.GetLive(objReport?.DesignMWh);
        return new CareInfo(_objSystem.GetGHelper().ChargeLimit, objLive.Percent, objLive.PowerOnline,
            objReport?.RecentMinPercent, objReport?.RecentMinDate, _objChecklist.GetAll());
    }

    private static string Str(JsonElement obj, string strKey) => obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(strKey, out JsonElement v) ? v.GetString() ?? "" : "";
    private static bool Bool(JsonElement obj, string strKey) => obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(strKey, out JsonElement v) && v.ValueKind == JsonValueKind.True;
    private static int[] Ints(JsonElement obj, string strKey) => obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(strKey, out JsonElement v) && v.ValueKind == JsonValueKind.Array
        ? v.EnumerateArray().Select(e => e.TryGetInt32(out int i) ? i : -1).ToArray() : [];
    private static int Int(JsonElement obj, string strKey, int intDefault = 0) => obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(strKey, out JsonElement v) && v.TryGetInt32(out int i) ? i : intDefault;

    public void Dispose()
    {
        _objSystem.Dispose();
        _objReport.Dispose();
        _objAcpi.Dispose();
    }
}
