// Trang Bảo dưỡng: lịch nhắc + phiên bản BIOS / driver. Author: Nguyễn Trung Hiếu
using LaptopCare.Core;
using Microsoft.Win32;

namespace LaptopCare.Services;

public sealed record MaintItem(string Id, string Title, string Hint, int Days, string? LastDate, string DueDate, int DaysLeft, bool Auto);
public sealed record DriverInfo(string Name, string Version, string? Date);
public sealed record MaintInfo(List<MaintItem> Items, string? BiosVersion, string? BiosDate, List<DriverInfo> Drivers);

internal sealed class MaintenanceService
{
    private const string DISPLAY_CLASS = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";
    private static readonly string[] ARR_AUTO = ["restart", "drain"];

    /// <param name="strDrain">Ngày xả pin app dò được từ báo cáo pin (yyyy-MM-dd)</param>
    public MaintInfo Get(string? strDrain)
    {
        Dictionary<string, DateTime> dic = Maintenance.Load();
        if (DateTime.TryParse(strDrain, out DateTime dtDrain) && (!dic.TryGetValue("drain", out DateTime dtOld) || dtOld < dtDrain))
        {
            Maintenance.Set("drain", dtDrain);
            dic["drain"] = dtDrain;
        }
        List<MaintItem> lst = Maintenance.TASKS.Select(t =>
        {
            DateTime dtDue = Maintenance.DueOf(t, dic);
            return new MaintItem(t.Id, t.Title, t.Hint, t.Days, dic.TryGetValue(t.Id, out DateTime dt) ? dt.ToString("yyyy-MM-dd") : null,
                dtDue.ToString("yyyy-MM-dd"), (int)(dtDue - DateTime.Today).TotalDays, ARR_AUTO.Contains(t.Id));
        }).OrderBy(i => i.DaysLeft).ToList();
        using RegistryKey? objBios = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS");
        return new MaintInfo(lst, objBios?.GetValue("BIOSVersion")?.ToString(), objBios?.GetValue("BIOSReleaseDate")?.ToString(), GetDrivers());
    }

    public static void Set(string strId, bool boolDone) => Maintenance.Set(strId, boolDone ? DateTime.Today : null);

    private static List<DriverInfo> GetDrivers()
    {
        var lst = new List<DriverInfo>();
        using RegistryKey? objClass = Registry.LocalMachine.OpenSubKey(DISPLAY_CLASS);
        foreach (string strSub in objClass?.GetSubKeyNames().Where(n => n.Length == 4 && n.All(char.IsDigit)) ?? [])
        {
            using RegistryKey? objKey = objClass!.OpenSubKey(strSub);
            if (objKey?.GetValue("DriverDesc") is string strName && objKey.GetValue("DriverVersion") is string strVer && lst.All(d => d.Name != strName))
                lst.Add(new DriverInfo(strName, strVer, objKey.GetValue("DriverDate")?.ToString()));
        }
        return lst;
    }
}
