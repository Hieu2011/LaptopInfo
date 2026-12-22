// Đọc cảm biến qua driver ASUS ATKACPI (cùng cách G-Helper), chỉ đọc. Author: Nguyễn Trung Hiếu
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace LaptopCare.Services;

internal sealed class AsusAcpi : IDisposable
{
    private const uint CONTROL_CODE = 0x0022240C;
    private const uint DSTS = 0x53545344;
    public const uint TEMP_CPU = 0x00120094;
    public const uint TEMP_GPU = 0x00120097;
    public const uint FAN_CPU = 0x00110013;
    public const uint FAN_GPU = 0x00110014;

    private readonly SafeFileHandle _objHandle;
    private readonly object _objLock = new();

    public bool IsOpen => !_objHandle.IsInvalid;

    public AsusAcpi()
    {
        _objHandle = CreateFile(@"\\.\ATKACPI", 0xC0000000, 3, IntPtr.Zero, 3, 0x80, IntPtr.Zero);
    }

    /// <summary>Giá trị thô DSTS (đã trừ 65536 như G-Helper); null nếu lỗi.</summary>
    public int? DeviceGet(uint intDeviceId)
    {
        if (!IsOpen) return null;
        byte[] arrArgs = new byte[8];
        BitConverter.GetBytes(intDeviceId).CopyTo(arrArgs, 0);
        byte[] arrIn = new byte[8 + arrArgs.Length];
        BitConverter.GetBytes(DSTS).CopyTo(arrIn, 0);
        BitConverter.GetBytes((uint)arrArgs.Length).CopyTo(arrIn, 4);
        arrArgs.CopyTo(arrIn, 8);
        byte[] arrOut = new byte[16];
        lock (_objLock)
        {
            if (!DeviceIoControl(_objHandle, CONTROL_CODE, arrIn, (uint)arrIn.Length, arrOut, (uint)arrOut.Length, out _, IntPtr.Zero))
                return null;
        }
        return BitConverter.ToInt32(arrOut, 0) - 65536;
    }

    public void Dispose() => _objHandle.Dispose();

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern SafeFileHandle CreateFile(string strName, uint intAccess, uint intShare, IntPtr ptrSa, uint intDisposition, uint intFlags, IntPtr ptrTemplate);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool DeviceIoControl(SafeFileHandle objHandle, uint intCode, byte[] arrIn, uint intInSize, byte[] arrOut, uint intOutSize, out uint intReturned, IntPtr ptrOverlapped);
}
