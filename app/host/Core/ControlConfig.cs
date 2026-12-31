// Cấu hình điều khiển máy: %LocalAppData%\LaptopCare\control.ini (key=số, riêng tên chế độ là chữ), dùng chung cửa sổ + chạy nền. Author: Nguyễn Trung Hiếu
using System.Globalization;

namespace LaptopCare.Core;

internal sealed class ControlConfig
{
    public static readonly string DIR = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LaptopCare");
    /// <summary>Tin Windows: phần chạy nền vừa đổi cấu hình → cửa sổ đọc lại ngay.</summary>
    public const string CHANGED_MESSAGE = "LaptopCare.ConfigChanged";
    public static Action? Saved { get; set; }
    private static readonly string FILE = Path.Combine(DIR, "control.ini");
    private readonly Dictionary<string, int> _dic = [];
    private readonly Dictionary<string, string> _dicText = []; // giá trị lưu có dấu " đứng đầu

    /// <summary>LaptopCare được quyền điều khiển (anh đã bấm chuyển từ G-Helper).</summary>
    public bool Enabled => Get("enabled", 0) == 1;
    public int ChargeLimit => Get("charge_limit", 60);
    public bool ChargeFull => Get("charge_full", 0) == 1;
    public int Mode(bool boolAc) => Math.Clamp(Get(boolAc ? "mode_ac" : "mode_dc", 2), 0, 2);
    public int Keyboard(bool boolAc) => Math.Clamp(Get(boolAc ? "kbd_ac" : "kbd_dc", 0), 0, 3);

    public int Get(string strKey, int intDefault) => _dic.TryGetValue(strKey, out int intValue) ? intValue : intDefault;
    public void Set(string strKey, int intValue) => _dic[strKey] = intValue;
    public string GetText(string strKey, string strDefault) => _dicText.GetValueOrDefault(strKey, strDefault);
    public void SetText(string strKey, string strValue) => _dicText[strKey] = strValue;

    public static ControlConfig Load()
    {
        var obj = new ControlConfig();
        for (int i = 0; i < 3; i++)
        {
            try
            {
                if (!File.Exists(FILE)) return obj;
                foreach (string strLine in File.ReadAllLines(FILE))
                {
                    int intPos = strLine.IndexOf('=');
                    if (intPos > 0 && strLine.AsSpan(intPos + 1).StartsWith("\"")) obj._dicText[strLine[..intPos]] = strLine[(intPos + 2)..];
                    else if (intPos > 0 && int.TryParse(strLine.AsSpan(intPos + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out int intValue))
                        obj._dic[strLine[..intPos]] = intValue;
                }
                return obj;
            }
            catch (IOException) { Thread.Sleep(30); } // bên kia đang ghi
        }
        throw new IOException("Không đọc được control.ini");
    }

    /// <summary>Đọc → sửa → ghi dưới khoá chung giữa 2 tiến trình.</summary>
    public static ControlConfig Update(Action<ControlConfig> fnChange)
    {
        using var objMutex = new Mutex(false, "LaptopCare.Config");
        bool boolOwn = false;
        try
        {
            try { boolOwn = objMutex.WaitOne(3000); } catch (AbandonedMutexException) { boolOwn = true; }
            if (!boolOwn) throw new TimeoutException("Cấu hình đang bận, thử lại");
            ControlConfig obj = Load();
            fnChange(obj);
            Directory.CreateDirectory(DIR);
            string strTmp = FILE + ".tmp";
            File.WriteAllLines(strTmp, obj._dic.Select(p => $"{p.Key}={p.Value.ToString(CultureInfo.InvariantCulture)}").Concat(obj._dicText.Select(p => $"{p.Key}=\"{p.Value}")));
            File.Move(strTmp, FILE, true);
            Saved?.Invoke();
            return obj;
        }
        finally { if (boolOwn) objMutex.ReleaseMutex(); }
    }
}
