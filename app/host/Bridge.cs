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
            object? objResult = await Task.Run<object?>(() => Dispatch(strMethod, boolForce, objArgs, cancellationToken), cancellationToken);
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

    public void Dispose() => _objSystem.Dispose();
}
