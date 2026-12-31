// CPU/RAM/đọc ghi từng app: 1 lệnh hỏi Windows lấy hết tiến trình, không cần admin, gộp theo tên. Author: Nguyễn Trung Hiếu
using System.Runtime.InteropServices;

namespace LaptopCare.Core;

/// <param name="Created">Cùng Pid để phân biệt khi Windows cấp lại số cũ</param>
/// <param name="IoMB">MB đọc + ghi mỗi giây, gồm cả phần không phải ổ cứng</param>
internal sealed record ProcRow(int Pid, long Created, int Session, string Name, double? Cpu, double MemMB, double? IoMB);
internal sealed record AppRow(string Name, double? Cpu, double MemMB, double? IoMB, List<ProcRow> Procs);

internal sealed class AppUsage
{
    private const string WEBVIEW = "msedgewebview2";
    private const int INFO_PROCESS = 5, STATUS_TOO_SMALL = unchecked((int)0xC0000004);
    private Dictionary<(int, long), (long Cpu, long Io)> _dicOld = [];
    private long _intAt;
    private int _intSize = 1 << 19;

    /// <summary>% CPU và đọc/ghi tính từ lần gọi trước; lần đầu chưa có nên null.</summary>
    public List<AppRow> Take()
    {
        List<Raw> lstRaw = ReadAll();
        QueryUnbiasedInterruptTime(out long intNow); // không tính lúc máy ngủ
        double dblSpan = (double)(intNow - _intAt) * Environment.ProcessorCount, dblSec = (intNow - _intAt) / 1e7;
        bool boolFirst = _intAt == 0 || dblSpan <= 0;
        var dicNew = new Dictionary<(int, long), (long, long)>(lstRaw.Count);
        var dicPid = new Dictionary<int, Raw>(lstRaw.Count);
        foreach (Raw r in lstRaw) dicPid[r.Pid] = r;

        var lst = new List<ProcRow>(lstRaw.Count);
        foreach (Raw r in lstRaw)
        {
            dicNew[(r.Pid, r.Created)] = (r.Cpu, r.Io);
            (long intCpu, long intIo) = _dicOld.GetValueOrDefault((r.Pid, r.Created));
            double? dblCpu = boolFirst ? null : Math.Clamp(100.0 * (r.Cpu - intCpu) / dblSpan, 0, 100);
            double? dblIo = boolFirst ? null : Math.Max(0, r.Io - intIo) / 1048576.0 / dblSec;
            lst.Add(new ProcRow(r.Pid, r.Created, r.Session, OwnerName(r, dicPid), dblCpu, r.Mem / 1048576.0, dblIo));
        }
        (_dicOld, _intAt) = (dicNew, intNow);
        return lst.GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .Select(g => new AppRow(g.Key, boolFirst ? null : g.Sum(p => p.Cpu), g.Sum(p => p.MemMB), boolFirst ? null : g.Sum(p => p.IoMB), g.ToList())).ToList();
    }

    public static (double UsedGB, double TotalGB, double Pct) Memory()
    {
        var obj = new MEMORYSTATUSEX { dwLength = 64 };
        if (!GlobalMemoryStatusEx(ref obj) || obj.ullTotalPhys == 0) return (0, 0, 0);
        double dblTotal = obj.ullTotalPhys / 1073741824.0, dblUsed = dblTotal - obj.ullAvailPhys / 1073741824.0;
        return (dblUsed, dblTotal, 100 * dblUsed / dblTotal);
    }

    // WebView2 là phần hiển thị của app khác → tính vào app chứa nó
    private static string OwnerName(Raw objProc, Dictionary<int, Raw> dicPid)
    {
        Raw r = objProc;
        for (int i = 0; i < 8 && r.Name.Equals(WEBVIEW, StringComparison.OrdinalIgnoreCase); i++)
        {
            if (!dicPid.TryGetValue(r.Parent, out Raw objParent) || objParent.Created > r.Created) return objProc.Name;
            r = objParent;
        }
        return r.Name;
    }

    private List<Raw> ReadAll()
    {
        for (int i = 0; i < 6; i++)
        {
            IntPtr ptrBuf = Marshal.AllocHGlobal(_intSize);
            try
            {
                int intStatus = NtQuerySystemInformation(INFO_PROCESS, ptrBuf, _intSize, out int intNeed);
                if (intStatus == STATUS_TOO_SMALL) { _intSize = Math.Max(intNeed, _intSize) + 65536; continue; }
                if (intStatus != 0) throw new InvalidOperationException($"Không đọc được danh sách app (0x{intStatus:X8})");
                return Parse(ptrBuf);
            }
            finally { Marshal.FreeHGlobal(ptrBuf); }
        }
        throw new InvalidOperationException("Không đọc được danh sách app");
    }

    // Vị trí từng ô trong SYSTEM_PROCESS_INFORMATION bản 64-bit
    private static List<Raw> Parse(IntPtr p)
    {
        var lst = new List<Raw>(320);
        while (true)
        {
            int intPid = (int)Marshal.ReadInt64(p, 80);
            if (intPid != 0) // 0 = lúc rảnh
            {
                int intLen = (ushort)Marshal.ReadInt16(p, 56) / 2;
                IntPtr ptrName = Marshal.ReadIntPtr(p, 64);
                string strName = ptrName == IntPtr.Zero || intLen == 0 ? "System" : Marshal.PtrToStringUni(ptrName, intLen);
                if (strName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) strName = strName[..^4];
                lst.Add(new Raw(intPid, (int)Marshal.ReadInt64(p, 88), Marshal.ReadInt32(p, 100), Marshal.ReadInt64(p, 32), Marshal.ReadInt64(p, 40) + Marshal.ReadInt64(p, 48), Marshal.ReadInt64(p, 8), Marshal.ReadInt64(p, 232) + Marshal.ReadInt64(p, 240), strName));
            }
            int intNext = Marshal.ReadInt32(p);
            if (intNext == 0) return lst;
            p += intNext;
        }
    }

    private readonly record struct Raw(int Pid, int Parent, int Session, long Created, long Cpu, long Mem, long Io, string Name);

    [StructLayout(LayoutKind.Sequential)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength, dwMemoryLoad;
        public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual;
    }

    [DllImport("ntdll.dll")] private static extern int NtQuerySystemInformation(int intClass, IntPtr ptrBuf, int intSize, out int intNeed);
    [DllImport("kernel32.dll")] private static extern bool QueryUnbiasedInterruptTime(out long intTime);
    [DllImport("kernel32.dll")] private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX obj);
}
