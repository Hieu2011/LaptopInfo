// Lưu checklist "Giữ pin bền": id → ngày làm gần nhất (yyyy-MM-dd), file JSON trong %LocalAppData%\LaptopCare. Author: Nguyễn Trung Hiếu
using System.Text.Json;

namespace LaptopCare.Services;

public sealed class ChecklistStore
{
    private readonly object _objLock = new();
    private readonly string _strFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LaptopCare", "checklist.json");
    private Dictionary<string, string>? _dicCache;

    public Dictionary<string, string> GetAll()
    {
        lock (_objLock) return new Dictionary<string, string>(Load());
    }

    /// <summary>Tick = ghi ngày hôm nay, bỏ tick = xoá.</summary>
    public void Set(string strId, bool boolDone)
    {
        lock (_objLock)
        {
            Dictionary<string, string> dic = Load();
            if (boolDone) dic[strId] = DateTime.Today.ToString("yyyy-MM-dd");
            else dic.Remove(strId);
            Save(dic);
        }
    }

    /// <summary>Ghi ngày tự phát hiện, chỉ khi mới hơn ngày đang lưu.</summary>
    public void Touch(string strId, string strDate)
    {
        lock (_objLock)
        {
            Dictionary<string, string> dic = Load();
            if (dic.TryGetValue(strId, out string? strOld) && string.CompareOrdinal(strOld, strDate) >= 0) return;
            dic[strId] = strDate;
            Save(dic);
        }
    }

    private Dictionary<string, string> Load()
    {
        if (_dicCache != null) return _dicCache;
        try { _dicCache = File.Exists(_strFile) ? JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(_strFile)) : null; }
        catch (Exception ex) when (ex is IOException or JsonException) { _dicCache = null; }
        return _dicCache ??= [];
    }

    // Ghi file tạm rồi thay thế → không hỏng file nếu tắt ngang
    private void Save(Dictionary<string, string> dic)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_strFile)!);
        string strTmp = _strFile + ".tmp";
        File.WriteAllText(strTmp, JsonSerializer.Serialize(dic));
        File.Move(strTmp, _strFile, true);
        _dicCache = dic;
    }
}
