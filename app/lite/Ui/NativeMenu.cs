// Menu sổ xuống có sẵn của Windows, nền tối. Author: Nguyễn Trung Hiếu
using System.Runtime.InteropServices;

namespace LaptopCare.Lite.Ui;

internal static class NativeMenu
{
    private static bool _boolDark;
    internal static Canvas? Owner;

    /// <returns>Vị trí mục đã chọn, -1 = bấm ra ngoài</returns>
    public static int Show(Point objAt, int intWidth, (string Label, bool Checked)[] arr) => Track(objAt, ptr =>
    {
        for (int i = 0; i < arr.Length; i++) AppendMenuW(ptr, arr[i].Checked ? 0x8u : 0, i + 1, arr[i].Label.Replace("&", "&&"));
    });

    /// <summary>Menu 2 tầng: chọn nhóm rồi chọn mục (chọn giờ rồi phút).</summary>
    public static int ShowGroups(Point objAt, IEnumerable<(string Label, (int Id, string Label)[] Items)> lst) => Track(objAt, ptr =>
    {
        foreach ((string strLabel, (int Id, string Label)[] arr) in lst)
        {
            IntPtr ptrSub = CreatePopupMenu(); // huỷ theo menu cha
            foreach ((int intId, string strItem) in arr) AppendMenuW(ptrSub, 0, intId + 1, strItem);
            AppendMenuW(ptr, 0x10, ptrSub, strLabel);
        }
    });

    private static int Track(Point objAt, Action<IntPtr> fnFill)
    {
        if (Owner == null) return -1;
        if (!_boolDark)
        {
            _boolDark = true;
            try { SetPreferredAppMode(2); } catch (EntryPointNotFoundException) { }
        }
        IntPtr ptr = CreatePopupMenu();
        fnFill(ptr);
        Point p = Owner.PointToScreen(new Point(objAt.X, objAt.Y + Owner.ScrollShift));
        int i = TrackPopupMenuEx(ptr, 0x100, p.X, p.Y, Owner.Handle, IntPtr.Zero); // RETURNCMD
        DestroyMenu(ptr);
        return i - 1;
    }

    [DllImport("user32.dll")] private static extern IntPtr CreatePopupMenu();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool AppendMenuW(IntPtr ptrMenu, uint intFlags, IntPtr ptrId, string strText);
    [DllImport("user32.dll")] private static extern int TrackPopupMenuEx(IntPtr ptrMenu, uint intFlags, int x, int y, IntPtr ptrHwnd, IntPtr ptrTpm);
    [DllImport("user32.dll")] private static extern bool DestroyMenu(IntPtr ptrMenu);
    [DllImport("uxtheme.dll", EntryPoint = "#135")] private static extern int SetPreferredAppMode(int intMode);
}
