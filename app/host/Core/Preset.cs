// Chế độ nhanh: 1 nút đổi cùng lúc chế độ máy, card rời, Hz màn laptop. Lưu trong control.ini. Author: Nguyễn Trung Hiếu
namespace LaptopCare.Core;

/// <param name="Eco">-1 giữ nguyên, 0 Standard, 1 Eco</param>
/// <param name="Hz">0 = giữ nguyên</param>
/// <param name="GpuLimit">-1 giữ nguyên, 0 theo hãng, 1 mát hơn, 2 tự chỉnh</param>
internal sealed record Preset(int Slot, string Name, int Mode, int Eco, int Hz, int GpuLimit)
{
    public const int MAX = 4, MAX_NAME = 14;
    // 2 chế độ có sẵn, sửa hoặc xoá được
    private static readonly Preset[] ARR_DEFAULT = [new(0, "Làm việc", 2, 1, 60, -1), new(1, "Chơi game", 0, 0, 0, 1)];

    public static List<Preset> Load(ControlConfig objCfg)
    {
        var lst = new List<Preset>();
        for (int i = 0; i < MAX; i++)
        {
            Preset? objDefault = i < ARR_DEFAULT.Length ? ARR_DEFAULT[i] : null;
            int intOn = objCfg.Get($"pre_{i}_on", -1);
            if (intOn == 0 || intOn < 0 && objDefault == null) continue;
            if (intOn < 0) { lst.Add(objDefault!); continue; }
            lst.Add(new Preset(i, objCfg.GetText($"pre_{i}_name", $"Chế độ {i + 1}"), Math.Clamp(objCfg.Get($"pre_{i}_mode", 2), 0, 2),
                Math.Clamp(objCfg.Get($"pre_{i}_eco", -1), -1, 1), objCfg.Get($"pre_{i}_hz", 0), Math.Clamp(objCfg.Get($"pre_{i}_gpu", -1), -1, 2)));
        }
        return lst;
    }

    public void Save(ControlConfig objCfg)
    {
        objCfg.Set($"pre_{Slot}_on", 1);
        objCfg.SetText($"pre_{Slot}_name", Name);
        objCfg.Set($"pre_{Slot}_mode", Mode);
        objCfg.Set($"pre_{Slot}_eco", Eco);
        objCfg.Set($"pre_{Slot}_hz", Hz);
        objCfg.Set($"pre_{Slot}_gpu", GpuLimit);
    }

    public static void Delete(ControlConfig objCfg, int intSlot) => objCfg.Set($"pre_{intSlot}_on", 0);

    /// <summary>Máy đang đúng như chế độ này không; phần "giữ nguyên" không xét. Màn laptop tắt thì bỏ qua Hz.</summary>
    public bool IsActive(ControlConfig objCfg, bool? boolEco, int? intHz) =>
        objCfg.Mode(PowerPlan.IsAc()) == Mode && (Eco < 0 || boolEco == (Eco == 1)) && (Hz == 0 || intHz == null || intHz == Hz) && (GpuLimit < 0 || objCfg.Get("gpulim", 0) == GpuLimit);
}
