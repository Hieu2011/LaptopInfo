// Đọc SMART của SSD NVMe (log page 02h) qua IOCTL_STORAGE_QUERY_PROPERTY, không cần admin. Author: Nguyễn Trung Hiếu
using System.Management;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace LaptopCare.Services;

/// <param name="UsedPercent">% tuổi thọ ghi đã dùng, null nếu ổ không đọc được SMART</param>
public sealed record SsdInfo(
    int Index, string Model, string Letters, int? UsedPercent, int? SparePercent, int? TempC,
    double? WrittenTB, long? PowerOnHours, long? UnsafeShutdowns, long? MediaErrors, bool CriticalWarning);

public static class SsdReader
{
    private const uint IOCTL_STORAGE_QUERY_PROPERTY = 0x002D1400;
    private const int HEADER = 8, PROTOCOL_DATA = 40, LOG_SIZE = 512;

    public static List<SsdInfo> GetAll()
    {
        var lst = new List<SsdInfo>();
        try
        {
            using var objSearcher = new ManagementObjectSearcher("SELECT Index, Model, DeviceID FROM Win32_DiskDrive");
            foreach (ManagementObject objDisk in objSearcher.Get())
                using (objDisk)
                {
                    int intIndex = Convert.ToInt32(objDisk["Index"]);
                    string strModel = (objDisk["Model"]?.ToString() ?? "?").Replace("NVMe ", "").Trim();
                    lst.Add(Build(intIndex, strModel, GetLetters(objDisk), ReadSmart(intIndex)));
                }
        }
        catch (ManagementException) { }
        return lst.OrderBy(d => d.Index).ToList();
    }

    private static SsdInfo Build(int intIndex, string strModel, string strLetters, byte[]? arrLog)
    {
        if (arrLog == null) return new SsdInfo(intIndex, strModel, strLetters, null, null, null, null, null, null, null, false);
        int intKelvin = BitConverter.ToUInt16(arrLog, 1);
        return new SsdInfo(intIndex, strModel, strLetters, arrLog[5], arrLog[3], intKelvin > 0 ? intKelvin - 273 : null,
            Math.Round(BitConverter.ToUInt64(arrLog, 48) * 512_000.0 / 1e12, 1), // 1 đơn vị = 1000 × 512 byte
            BitConverter.ToInt64(arrLog, 128), BitConverter.ToInt64(arrLog, 144), BitConverter.ToInt64(arrLog, 160), arrLog[0] != 0);
    }

    private static string GetLetters(ManagementObject objDisk)
    {
        var lst = new List<string>();
        foreach (ManagementObject objPart in objDisk.GetRelated("Win32_DiskPartition"))
            using (objPart)
                foreach (ManagementObject objVol in objPart.GetRelated("Win32_LogicalDisk"))
                    using (objVol) lst.Add(objVol["DeviceID"]?.ToString() ?? "");
        return string.Join(" ", lst.Where(s => s.Length > 0).Order());
    }

    private static byte[]? ReadSmart(int intIndex)
    {
        // Mở với quyền 0: chỉ hỏi thuộc tính, không đọc/ghi dữ liệu ổ
        using SafeFileHandle objHandle = CreateFileW($@"\\.\PhysicalDrive{intIndex}", 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
        if (objHandle.IsInvalid) return null;
        byte[] arrBuf = new byte[HEADER + PROTOCOL_DATA + LOG_SIZE];
        void Put(int intOffset, int intValue) => BitConverter.TryWriteBytes(arrBuf.AsSpan(intOffset), intValue);
        Put(0, 50);              // StorageDeviceProtocolSpecificProperty
        Put(HEADER, 3);          // ProtocolTypeNvme
        Put(HEADER + 4, 2);      // NVMeDataTypeLogPage
        Put(HEADER + 8, 2);      // Log page 02h: SMART / Health
        Put(HEADER + 16, PROTOCOL_DATA);
        Put(HEADER + 20, LOG_SIZE);
        return DeviceIoControl(objHandle, IOCTL_STORAGE_QUERY_PROPERTY, arrBuf, arrBuf.Length, arrBuf, arrBuf.Length, out int intRead, IntPtr.Zero)
            && intRead >= arrBuf.Length ? arrBuf[(HEADER + PROTOCOL_DATA)..] : null;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string strName, uint intAccess, uint intShare, IntPtr ptrSecurity, uint intCreation, uint intFlags, IntPtr ptrTemplate);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool DeviceIoControl(SafeFileHandle objHandle, uint intCode, byte[] arrIn, int intInLen, byte[] arrOut, int intOutLen, out int intRead, IntPtr ptrOverlapped);
}
