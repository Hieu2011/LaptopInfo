// Lịch bảo dưỡng theo PLAN.md mục 7: việc → số ngày, ngày làm gần nhất ở maintenance.ini. Author: Nguyễn Trung Hiếu
using System.Globalization;

namespace LaptopCare.Core;

internal sealed record MaintTask(string Id, string Title, string Hint, int Days);

internal static class Maintenance
{
    public static readonly DateTime START = new(2026, 12, 13); // ngày chốt PLAN
    private static readonly string FILE = Path.Combine(ControlConfig.DIR, "maintenance.ini");

    public static readonly MaintTask[] TASKS =
    [
        new("restart", "Restart máy", "Để Windows cài xong bản cập nhật. App tự nhận ra khi anh Restart hoặc Shut down.", 7),
        new("drain", "Xả pin xuống ~30% rồi cắm lại", "App tự nhận ra khi pin xuống dưới 35%.", 30),
        new("clean", "Dọn rác, xem lại Sức khoẻ máy", "Mở trang Dọn rác và Sức khoẻ máy, xem có mục đỏ không.", 30),
        new("backup", "Sao lưu source và tài liệu", "Chép ra ổ ngoài hoặc đẩy lên Git.", 30),
        new("driver", "Kiểm tra BIOS / driver ASUS", "Chỉ cập nhật bản trên trang ASUS. Driver NVIDIA giữ bản ASUS đang ổn định.", 90),
        new("dust", "Thổi bụi khe tản nhiệt", "Tắt máy, thổi từ bên ngoài, giữ cánh quạt đứng yên.", 182),
        new("fan", "Mở đáy vệ sinh quạt", "Ra tiệm hoặc tự làm khi đã rút sạc, tắt hẳn máy.", 365),
        new("paste", "Thay keo tản nhiệt", "Chỉ làm khi máy nóng và ồn hơn trước ở cùng tác vụ.", 912),
    ];

    public static Dictionary<string, DateTime> Load()
    {
        var dic = new Dictionary<string, DateTime>();
        try
        {
            if (File.Exists(FILE))
                foreach (string strLine in File.ReadAllLines(FILE))
                {
                    string[] a = strLine.Split('=');
                    if (a.Length == 2 && DateTime.TryParseExact(a[1], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime dt)) dic[a[0]] = dt;
                }
        }
        catch (IOException) { }
        DateTime dtBoot = DateTime.Now.AddMilliseconds(-Environment.TickCount64).Date;
        if (!dic.TryGetValue("restart", out DateTime dtOld) || dtOld < dtBoot) dic["restart"] = dtBoot;
        return dic;
    }

    /// <summary>dt = null → bỏ đánh dấu.</summary>
    public static void Set(string strId, DateTime? dt)
    {
        if (TASKS.All(t => t.Id != strId)) throw new ArgumentException($"Việc bảo dưỡng không hợp lệ: '{strId}'");
        Dictionary<string, DateTime> dic = Load();
        if (dt == null) dic.Remove(strId); else dic[strId] = dt.Value;
        Directory.CreateDirectory(ControlConfig.DIR);
        File.WriteAllLines(FILE + ".tmp", dic.Select(p => $"{p.Key}={p.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}"));
        File.Move(FILE + ".tmp", FILE, true);
    }

    public static DateTime DueOf(MaintTask objTask, Dictionary<string, DateTime> dic) =>
        (dic.TryGetValue(objTask.Id, out DateTime dt) ? dt : START).AddDays(objTask.Days);
}
