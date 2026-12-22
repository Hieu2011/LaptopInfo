// Sức khoẻ máy: khởi động, lỗi card đồ hoạ, app tự chạy, độ mòn SSD. Chỉ đọc, không cần admin. Author: Nguyễn Trung Hiếu
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace LaptopCare.Services;

/// <param name="Kind">full = khởi động từ đầu, fast = Fast Startup, resume = thức từ ngủ đông</param>
/// <param name="Unclean">Kernel-Power 41; đi kèm FastFailed thì là báo nhầm do Fast Startup</param>
public sealed record BootInfo(string Time, string Kind, bool FastFailed, bool Unclean, double? FirmwareSec, double? WindowsSec);
public sealed record GpuErrorInfo(string Time, string Code);
public sealed record StartupItem(string Name, string Source, bool Enabled, bool Expected);
public sealed record HealthInfo(
    string GeneratedAt, int Days, bool? FastStartupOn, List<BootInfo> Boots, List<GpuErrorInfo> GpuErrors,
    List<SsdInfo> Ssds, List<StartupItem> Startups);

public sealed partial class HealthService
{
    private const int DAYS = 30;
    private const string RUN = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RUN32 = @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run";
    private const string APPROVED = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";
    private const int TASK_TRIGGER_LOGON = 9;

    // PLAN: chỉ UniKey, G-Helper, Windows Security; thêm dịch vụ âm thanh Realtek
    private static readonly string[] ARR_EXPECTED = ["UniKey", "GHelper", "LaptopCare", "SecurityHealth", "RtkAud"];

    public HealthInfo Get() => new(DateTime.Now.ToString("HH:mm dd/MM/yyyy"), DAYS, GetFastStartup(), GetBoots(), GetGpuErrors(), SsdReader.GetAll(), GetStartups());

    private static bool? GetFastStartup()
    {
        using RegistryKey? objKey = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager\Power");
        return objKey?.GetValue("HiberbootEnabled") is int intValue ? intValue != 0 : null;
    }

    private sealed record Ev(string Provider, int Id, DateTime Time, object?[] Props);

    private static List<BootInfo> GetBoots()
    {
        string strXPath = $"*[System[(Provider[@Name='Microsoft-Windows-Kernel-Boot'] and (EventID=27 or EventID=29 or EventID=30)"
            + " or Provider[@Name='Microsoft-Windows-Kernel-Power'] and EventID=41"
            + " or Provider[@Name='Microsoft-Windows-Kernel-General'] and EventID=12"
            + $" or Provider[@Name='EventLog'] and EventID=6005) and TimeCreated[timediff(@SystemTime) <= {DAYS * 86_400_000L}]]]";
        List<Ev> lstEv = Read("System", strXPath);

        var lstBoot = new List<BootInfo>();
        foreach (Ev objBoot in lstEv.Where(e => e.Id == 27))
        {
            // Các sự kiện của cùng một lần mở máy nằm sát mốc 27
            Ev? Near(int intId, int intBeforeSec, int intAfterSec) => lstEv.FirstOrDefault(e => e.Id == intId
                && e.Time >= objBoot.Time.AddSeconds(-intBeforeSec) && e.Time <= objBoot.Time.AddSeconds(intAfterSec));

            uint intType = ToUInt(objBoot.Props.ElementAtOrDefault(0)) ?? 0;
            Ev? objStart = Near(12, 5, 5), objLogReady = Near(6005, 0, 180);
            // Id 30: ms từ lúc bật nguồn, phần tử cuối = ExitBootServices (BIOS bàn giao cho Windows)
            uint? intFirmware = ToUInt(Near(30, 5, 5)?.Props.ElementAtOrDefault(4));
            lstBoot.Add(new BootInfo(objBoot.Time.ToString("yyyy-MM-dd HH:mm"),
                intType switch { 0 => "full", 1 => "fast", _ => "resume" },
                Near(29, 5, 5) != null, Near(41, 5, 60) != null,
                intFirmware is > 0 and < 600_000 ? Math.Round(intFirmware.Value / 1000.0, 1) : null,
                intType == 0 && objStart != null && objLogReady != null ? Math.Round((objLogReady.Time - objStart.Time).TotalSeconds, 1) : null));
        }
        lstBoot.Reverse();
        return lstBoot;
    }

    /// <summary>WER ghi lặp lại cả hàng đợi báo cáo cũ → chỉ đếm theo Report Id, ngày lấy từ tên file dump.</summary>
    private static List<GpuErrorInfo> GetGpuErrors()
    {
        var dic = new Dictionary<string, (DateTime Time, string Code)>();
        foreach (Ev objEv in Read("Application", "*[System[Provider[@Name='Windows Error Reporting'] and EventID=1001] and EventData[Data='LiveKernelEvent']]"))
        {
            if (objEv.Props.Length < 20 || objEv.Props[2]?.ToString() != "LiveKernelEvent") continue;
            string strKey = objEv.Props[19]?.ToString() ?? "";
            if (dic.ContainsKey(strKey)) continue;
            Match objMatch = DumpName().Match(objEv.Props[15]?.ToString() ?? "");
            DateTime dtTime = objMatch.Success && DateTime.TryParseExact(objMatch.Groups[1].Value, "yyyyMMdd-HHmm", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime dt) ? dt : objEv.Time;
            dic[strKey] = (dtTime, objEv.Props[5]?.ToString() ?? "?");
        }
        return dic.Values.Where(v => v.Time >= DateTime.Now.AddDays(-DAYS)).OrderByDescending(v => v.Time)
            .Select(v => new GpuErrorInfo(v.Time.ToString("yyyy-MM-dd HH:mm"), v.Code)).ToList();
    }

    private static List<Ev> Read(string strLog, string strXPath)
    {
        var lst = new List<Ev>();
        try
        {
            using var objReader = new EventLogReader(new EventLogQuery(strLog, PathType.LogName, strXPath));
            while (objReader.ReadEvent() is { } objRec)
                using (objRec)
                    if (objRec.TimeCreated is { } dtTime) lst.Add(new Ev(objRec.ProviderName, objRec.Id, dtTime, objRec.Properties.Select(p => (object?)p.Value).ToArray()));
        }
        catch (Exception ex) when (ex is EventLogException or UnauthorizedAccessException) { }
        return lst;
    }

    private static uint? ToUInt(object? objValue) => uint.TryParse(objValue?.ToString(), out uint intValue) ? intValue : null;

    private static List<StartupItem> GetStartups()
    {
        var lst = new List<StartupItem>();
        AddRun(lst, Registry.CurrentUser, RUN, "Run");
        AddRun(lst, Registry.LocalMachine, RUN, "Run");
        AddRun(lst, Registry.LocalMachine, RUN32, "Run32");
        AddFolder(lst, Registry.CurrentUser, Environment.SpecialFolder.Startup);
        AddFolder(lst, Registry.LocalMachine, Environment.SpecialFolder.CommonStartup);
        AddLogonTasks(lst);
        return lst.OrderByDescending(i => i.Enabled).ThenBy(i => i.Expected).ThenBy(i => i.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static void AddRun(List<StartupItem> lst, RegistryKey objRoot, string strRun, string strApproved)
    {
        using RegistryKey? objRun = objRoot.OpenSubKey(strRun);
        foreach (string strName in objRun?.GetValueNames() ?? [])
            if (strName.Length > 0) Add(lst, strName, "Registry", IsApproved(objRoot, strApproved, strName));
    }

    private static void AddFolder(List<StartupItem> lst, RegistryKey objRoot, Environment.SpecialFolder objFolder)
    {
        string strDir = Environment.GetFolderPath(objFolder);
        if (!Directory.Exists(strDir)) return;
        foreach (string strFile in Directory.GetFiles(strDir).Select(f => Path.GetFileName(f)))
            if (!strFile.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) Add(lst, strFile, "Thư mục Startup", IsApproved(objRoot, "StartupFolder", strFile));
    }

    // Byte đầu chẵn (02/06) = bật, lẻ (03/07) = tắt; không có mục → Windows coi là bật
    private static bool IsApproved(RegistryKey objRoot, string strKind, string strName)
    {
        using RegistryKey? objKey = objRoot.OpenSubKey(APPROVED + strKind);
        return objKey?.GetValue(strName) is not byte[] { Length: > 0 } arrValue || (arrValue[0] & 1) == 0;
    }

    /// <summary>Task Scheduler chạy lúc đăng nhập, bỏ qua task của Windows (\Microsoft).</summary>
    private static void AddLogonTasks(List<StartupItem> lst)
    {
        try
        {
            if (Type.GetTypeFromProgID("Schedule.Service") is not { } objType || Activator.CreateInstance(objType) is not { } objCom) return;
            dynamic objService = objCom;
            objService.Connect();
            WalkTasks(lst, objService.GetFolder("\\"));
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or UnauthorizedAccessException or IOException) { }
    }

    private static void WalkTasks(List<StartupItem> lst, dynamic objFolder)
    {
        foreach (dynamic objTask in objFolder.GetTasks(0))
            foreach (dynamic objTrigger in objTask.Definition.Triggers)
                if ((int)objTrigger.Type == TASK_TRIGGER_LOGON)
                {
                    Add(lst, SidSuffix().Replace((string)objTask.Name, ""), "Task Scheduler", (bool)objTask.Enabled && (bool)objTrigger.Enabled);
                    break;
                }
        foreach (dynamic objSub in objFolder.GetFolders(0))
            if (!string.Equals((string)objSub.Name, "Microsoft", StringComparison.OrdinalIgnoreCase)) WalkTasks(lst, objSub);
    }

    private static void Add(List<StartupItem> lst, string strName, string strSource, bool boolEnabled) =>
        lst.Add(new StartupItem(strName, strSource, boolEnabled, ARR_EXPECTED.Any(e => strName.Contains(e, StringComparison.OrdinalIgnoreCase))));

    [GeneratedRegex(@"-(\d{8}-\d{4})[^\\]*\.dmp", RegexOptions.IgnoreCase)] private static partial Regex DumpName();
    [GeneratedRegex(@"[-_]?S-1-5-21-[\d-]+$")] private static partial Regex SidSuffix();
}
