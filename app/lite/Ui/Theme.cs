// Màu, cỡ, phông chữ dùng chung. Author: Nguyễn Trung Hiếu
using System.Runtime.InteropServices;

namespace LaptopCare.Lite.Ui;

internal static class Theme
{
    public static readonly Color BG = Hex(0x0A0A0A), CARD = Hex(0x171717), MUTED = Hex(0x262626), HOVER = Hex(0x202020), TEXT = Hex(0xFAFAFA), DIM = Hex(0xA1A1A1),
        BORDER = Color.FromArgb(26, 255, 255, 255), INPUT = Color.FromArgb(40, 255, 255, 255), PRIMARY = Hex(0xE5E5E5), RING = Hex(0x737373),
        BLUE = Hex(0x338CED), ORANGE = Hex(0xE76624), GREEN = Hex(0x00A888), GOOD = Hex(0x0AAC23), WARNING = Hex(0xFBB315), CRITICAL = Hex(0xF0595A), DANGER = Hex(0xFF6467);

    public static Color Hex(int i) => Color.FromArgb(255, i >> 16 & 255, i >> 8 & 255, i & 255);
    public static Color Alpha(Color c, double dbl) => Color.FromArgb((int)(dbl * 255), c);

    // 1 cửa sổ nên dùng chung 1 tỉ lệ phóng
    public static float Scale { get; private set; } = 1;
    public static int S(double d) => (int)Math.Round(d * Scale);

    private static readonly Dictionary<(int Size, int Weight), IntPtr> _dicFont = [];
    private static readonly Dictionary<(string Text, int Size, int Weight, int Width), Size> _dicSize = [];
    private static readonly IntPtr _ptrDc = CreateCompatibleDC(IntPtr.Zero);
    public const int ICON = 0; // Weight = 0 → phông icon

    public static void SetScale(float dbl)
    {
        if (Scale == dbl) return;
        Scale = dbl;
        _dicSize.Clear();
        foreach (IntPtr ptr in _dicFont.Values) DeleteObject(ptr);
        _dicFont.Clear();
    }

    public static IntPtr Font(double dblSize, int intWeight)
    {
        int intPx = S(dblSize);
        if (_dicFont.TryGetValue((intPx, intWeight), out IntPtr ptr)) return ptr;
        string strName = intWeight == ICON ? "Segoe Fluent Icons" : dblSize >= 18 ? "Segoe UI Variable Display" : intWeight >= 500 ? "Segoe UI" : "Segoe UI Variable Text";
        return _dicFont[(intPx, intWeight)] = CreateFontW(-intPx, 0, 0, 0, intWeight == ICON ? 400 : intWeight, 0, 0, 0, 1, 0, 0, 5, 0, strName);
    }

    /// <param name="intWidth">0 = 1 dòng</param>
    public static Size Measure(string strText, double dblSize, int intWeight, int intWidth = 0)
    {
        if (strText.Length == 0) return new Size(0, S(dblSize * 1.4));
        var objKey = (strText, S(dblSize), intWeight, intWidth);
        if (_dicSize.TryGetValue(objKey, out Size objSize)) return objSize;
        if (_dicSize.Count > 3000) _dicSize.Clear();
        SelectObject(_ptrDc, Font(dblSize, intWeight));
        var r = new RECT { Right = intWidth };
        DrawTextW(_ptrDc, strText, strText.Length, ref r, intWidth > 0 ? 0xC10u : 0xC20u); // CALCRECT | NOPREFIX | WORDBREAK / SINGLELINE
        return _dicSize[objKey] = new Size(r.Right, r.Bottom);
    }

    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr ptrDc);
    [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr ptrDc, IntPtr ptrObj);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr ptrObj);
    [DllImport("gdi32.dll")] public static extern int SetBkMode(IntPtr ptrDc, int intMode);
    [DllImport("gdi32.dll")] public static extern int SetTextColor(IntPtr ptrDc, int intColor);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] public static extern bool TextOutW(IntPtr ptrDc, int x, int y, string strText, int intLen);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateFontW(int h, int w, int esc, int ori, int weight, uint italic, uint under, uint strike, uint charset, uint outPrec, uint clipPrec, uint quality, uint pitch, string strFace);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int DrawTextW(IntPtr ptrDc, string strText, int intLen, ref RECT r, uint intFlags);
}
