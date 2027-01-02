// Bật/tắt micro mặc định, đo mức âm lượng loa (Core Audio). Author: Nguyễn Trung Hiếu
using System.Runtime.InteropServices;

namespace LaptopCare.Agent;

internal static class Mic
{
    /// <summary>Trả true nếu sau khi bấm micro đang tắt.</summary>
    public static bool Toggle()
    {
        var objEnum = (IMMDeviceEnumerator)new MMDeviceEnumerator();
        Marshal.ThrowExceptionForHR(objEnum.GetDefaultAudioEndpoint(1, 2, out IMMDevice objDevice));
        Guid objIid = typeof(IAudioEndpointVolume).GUID;
        Marshal.ThrowExceptionForHR(objDevice.Activate(ref objIid, 1, IntPtr.Zero, out object objRaw));
        var objVolume = (IAudioEndpointVolume)objRaw;
        Marshal.ThrowExceptionForHR(objVolume.GetMute(out bool boolMute));
        Marshal.ThrowExceptionForHR(objVolume.SetMute(!boolMute, IntPtr.Zero));
        return !boolMute;
    }

    /// <summary>Đồng hồ mức âm thanh của loa mặc định; null khi không có loa.</summary>
    public static IAudioMeterInformation? OpenMeter()
    {
        var objEnum = (IMMDeviceEnumerator)new MMDeviceEnumerator();
        IMMDevice? objDevice = null;
        try
        {
            if (objEnum.GetDefaultAudioEndpoint(0, 1, out objDevice) != 0) return null;
            Guid objIid = typeof(IAudioMeterInformation).GUID;
            return objDevice.Activate(ref objIid, 1, IntPtr.Zero, out object objRaw) == 0 ? (IAudioMeterInformation)objRaw : null;
        }
        finally
        {
            if (objDevice != null) Marshal.ReleaseComObject(objDevice);
            Marshal.ReleaseComObject(objEnum);
        }
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] private class MMDeviceEnumerator;

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int intFlow, int intState, out IntPtr ptr);
        [PreserveSig] int GetDefaultAudioEndpoint(int intFlow, int intRole, out IMMDevice obj);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid objIid, int intContext, IntPtr ptrParams, [MarshalAs(UnmanagedType.IUnknown)] out object obj);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(IntPtr ptr);
        [PreserveSig] int UnregisterControlChangeNotify(IntPtr ptr);
        [PreserveSig] int GetChannelCount(out uint intCount);
        [PreserveSig] int SetMasterVolumeLevel(float fltDb, IntPtr ptr);
        [PreserveSig] int SetMasterVolumeLevelScalar(float flt, IntPtr ptr);
        [PreserveSig] int GetMasterVolumeLevel(out float fltDb);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float flt);
        [PreserveSig] int SetChannelVolumeLevel(uint i, float fltDb, IntPtr ptr);
        [PreserveSig] int SetChannelVolumeLevelScalar(uint i, float flt, IntPtr ptr);
        [PreserveSig] int GetChannelVolumeLevel(uint i, out float fltDb);
        [PreserveSig] int GetChannelVolumeLevelScalar(uint i, out float flt);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool boolMute, IntPtr ptr);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool boolMute);
    }
}

[ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioMeterInformation
{
    [PreserveSig] int GetPeakValue(out float fltPeak);
}
