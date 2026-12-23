// Đọc cảm biến / gửi lệnh qua driver ASUS ATKACPI (cùng cách G-Helper). Author: Nguyễn Trung Hiếu
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace LaptopCare.Services;

internal sealed class AsusAcpi : IDisposable
{
    private const uint CONTROL_CODE = 0x0022240C;
    private const uint DSTS = 0x53545344;
    private const uint DEVS = 0x53564544;
    private const uint INIT = 0x54494E49;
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
        byte[] arrArgs = new byte[8];
        BitConverter.GetBytes(intDeviceId).CopyTo(arrArgs, 0);
        byte[]? arrOut = Call(DSTS, arrArgs);
        return arrOut == null ? null : BitConverter.ToInt32(arrOut, 0) - 65536;
    }

    /// <summary>16 byte thô (đường quạt); null nếu lỗi.</summary>
    public byte[]? DeviceGetBuffer(uint intDeviceId, uint intStatus)
    {
        byte[] arrArgs = new byte[8];
        BitConverter.GetBytes(intDeviceId).CopyTo(arrArgs, 0);
        BitConverter.GetBytes(intStatus).CopyTo(arrArgs, 4);
        return Call(DSTS, arrArgs);
    }

    /// <summary>Ghi giá trị; true khi firmware trả 1 (OK).</summary>
    public bool DeviceSet(uint intDeviceId, int intValue) => DeviceSet(intDeviceId, BitConverter.GetBytes(intValue));

    public bool DeviceSet(uint intDeviceId, byte[] arrParams)
    {
        byte[] arrArgs = new byte[4 + arrParams.Length];
        BitConverter.GetBytes(intDeviceId).CopyTo(arrArgs, 0);
        arrParams.CopyTo(arrArgs, 4);
        byte[]? arrOut = Call(DEVS, arrArgs);
        return arrOut != null && BitConverter.ToInt32(arrOut, 0) == 1;
    }

    /// <summary>Báo firmware bắt đầu gửi sự kiện phím Fn.</summary>
    public void DeviceInit() => Call(INIT, new byte[8]);

    private byte[]? Call(uint intMethod, byte[] arrArgs)
    {
        if (!IsOpen) return null;
        byte[] arrIn = new byte[8 + arrArgs.Length];
        BitConverter.GetBytes(intMethod).CopyTo(arrIn, 0);
        BitConverter.GetBytes((uint)arrArgs.Length).CopyTo(arrIn, 4);
        arrArgs.CopyTo(arrIn, 8);
        byte[] arrOut = new byte[16];
        lock (_objLock)
            return DeviceIoControl(_objHandle, CONTROL_CODE, arrIn, (uint)arrIn.Length, arrOut, (uint)arrOut.Length, out _, IntPtr.Zero) ? arrOut : null;
    }

    public void Dispose() => _objHandle.Dispose();

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern SafeFileHandle CreateFile(string strName, uint intAccess, uint intShare, IntPtr ptrSa, uint intDisposition, uint intFlags, IntPtr ptrTemplate);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool DeviceIoControl(SafeFileHandle objHandle, uint intCode, byte[] arrIn, uint intInSize, byte[] arrOut, uint intOutSize, out uint intReturned, IntPtr ptrOverlapped);
}
