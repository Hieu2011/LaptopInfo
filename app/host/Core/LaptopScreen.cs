// Tần số quét màn laptop (chỉ màn gắn liền, không đụng màn rời). Author: Nguyễn Trung Hiếu
using System.Runtime.InteropServices;
using System.Text;

namespace LaptopCare.Core;

internal static class LaptopScreen
{
    private const int PATH_SIZE = 72, MODE_SIZE = 64, DEVMODE_SIZE = 220;
    private const int OFS_SIZE = 68, OFS_WIDTH = 172, OFS_HEIGHT = 176, OFS_FREQ = 184;

    /// <summary>Tên GDI (\\.\DISPLAYn) của màn laptop; null khi màn đang tắt / gập máy.</summary>
    public static string? Find()
    {
        if (GetDisplayConfigBufferSizes(2, out uint intPaths, out uint intModes) != 0) return null;
        byte[] arrPaths = new byte[intPaths * PATH_SIZE], arrModes = new byte[intModes * MODE_SIZE];
        if (QueryDisplayConfig(2, ref intPaths, arrPaths, ref intModes, arrModes, IntPtr.Zero) != 0) return null;
        for (int i = 0; i < intPaths; i++)
        {
            int intBase = i * PATH_SIZE;
            uint intTech = BitConverter.ToUInt32(arrPaths, intBase + 36);
            if (intTech is not (0x80000000 or 11 or 6)) continue; // INTERNAL / eDP / LVDS
            byte[] arrName = new byte[84];
            BitConverter.GetBytes(1u).CopyTo(arrName, 0); // GET_SOURCE_NAME
            BitConverter.GetBytes(84u).CopyTo(arrName, 4);
            Array.Copy(arrPaths, intBase, arrName, 8, 12); // adapterId + id
            if (DisplayConfigGetDeviceInfo(arrName) != 0) continue;
            return Encoding.Unicode.GetString(arrName, 20, 64).TrimEnd('\0');
        }
        return null;
    }

    public static int? GetHz(string strDevice)
    {
        byte[] arr = NewMode();
        return EnumDisplaySettingsExW(strDevice, -1, arr, 0) ? BitConverter.ToInt32(arr, OFS_FREQ) : null;
    }

    /// <summary>Các mức Hz hỗ trợ ở đúng độ phân giải hiện tại.</summary>
    public static List<int> GetSupported(string strDevice)
    {
        byte[] arrNow = NewMode();
        if (!EnumDisplaySettingsExW(strDevice, -1, arrNow, 0)) return [];
        var set = new SortedSet<int>();
        byte[] arr = NewMode();
        for (int i = 0; EnumDisplaySettingsExW(strDevice, i, arr, 0); i++)
            if (BitConverter.ToInt32(arr, OFS_WIDTH) == BitConverter.ToInt32(arrNow, OFS_WIDTH) && BitConverter.ToInt32(arr, OFS_HEIGHT) == BitConverter.ToInt32(arrNow, OFS_HEIGHT))
                set.Add(BitConverter.ToInt32(arr, OFS_FREQ));
        return set.ToList();
    }

    public static void SetHz(int intHz)
    {
        string strDevice = Find() ?? throw new InvalidOperationException("Màn laptop đang tắt nên không đổi Hz được");
        if (!GetSupported(strDevice).Contains(intHz)) throw new InvalidOperationException($"Màn laptop không hỗ trợ {intHz} Hz");
        byte[] arr = NewMode();
        if (!EnumDisplaySettingsExW(strDevice, -1, arr, 0)) throw new InvalidOperationException("Không đọc được chế độ màn hình");
        if (BitConverter.ToInt32(arr, OFS_FREQ) == intHz) return;
        BitConverter.GetBytes(intHz).CopyTo(arr, OFS_FREQ);
        // CDS_TEST trước, đạt mới áp thật
        if (ChangeDisplaySettingsExW(strDevice, arr, IntPtr.Zero, 2, IntPtr.Zero) != 0 || ChangeDisplaySettingsExW(strDevice, arr, IntPtr.Zero, 1, IntPtr.Zero) != 0)
            throw new InvalidOperationException($"Windows từ chối {intHz} Hz");
    }

    private static byte[] NewMode()
    {
        byte[] arr = new byte[DEVMODE_SIZE];
        BitConverter.GetBytes((ushort)DEVMODE_SIZE).CopyTo(arr, OFS_SIZE);
        return arr;
    }

    [DllImport("user32.dll")] private static extern int GetDisplayConfigBufferSizes(uint intFlags, out uint intPaths, out uint intModes);
    [DllImport("user32.dll")] private static extern int QueryDisplayConfig(uint intFlags, ref uint intPaths, [Out] byte[] arrPaths, ref uint intModes, [Out] byte[] arrModes, IntPtr ptrTopology);
    [DllImport("user32.dll")] private static extern int DisplayConfigGetDeviceInfo([In, Out] byte[] arr);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool EnumDisplaySettingsExW(string strDevice, int intMode, [In, Out] byte[] arr, uint intFlags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int ChangeDisplaySettingsExW(string strDevice, byte[] arr, IntPtr ptrHwnd, uint intFlags, IntPtr ptrParam);
}
