// App đang ăn máy + tắt app: nhờ đóng trước, anh bấm mới buộc tắt; khoá phần của Windows. Author: Nguyễn Trung Hiếu
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using LaptopCare.Core;

namespace LaptopCare.Services;

/// <param name="Action">close = tắt được, restart = khởi động lại (explorer), null = khoá</param>
/// <param name="Mine">App anh cài / mở; false = Windows và dịch vụ nền</param>
/// <param name="Procs">Chỉ có với app đang mở xem chi tiết</param>
public sealed record AppItem(string Name, string Title, int Count, double? Cpu, double MemMB, double? IoMB, bool Mine, bool Gpu, string? Action, string? Reason, string? Path, List<AppProc>? Procs);
public sealed record AppProc(int Pid, string Name, double? Cpu, double MemMB, double? IoMB);
/// <param name="GpuState">off = đã ngắt (Eco), sleep = đang ngủ, on = đang thức</param>
/// <param name="CpuGHz">Xung trung bình cả máy; null khi bộ đếm chưa nạp xong</param>
public sealed record AppsInfo(double? Cpu, double? CpuGHz, double? CpuMaxGHz, double UsedGB, double TotalGB, string GpuState, List<AppItem> Apps);
public sealed record AppPeak(string Name, string Title, double Value);
public sealed record AppsAt(string Time, double? MemPct, List<AppPeak> Cpu, List<AppPeak> Mem);
/// <param name="Left">Số tiến trình còn chạy</param>
/// <param name="Denied">Có tiến trình chạy quyền cao hơn, app không đụng được</param>
public sealed record AppCloseResult(int Left, bool HadWindow, bool Denied);

internal sealed class AppService
{
    private const int TOP = 5, WAIT_MS = 5000, FORCE_WITHIN_MS = 120_000, STALE_MS = 10_000, GPU_MS = 30_000;
    private const string SHELL = "explorer";
    private static readonly Dictionary<string, string> DIC_BLOCK = new(StringComparer.OrdinalIgnoreCase)
    {
        ["LaptopCare"] = "Chính là app này", ["LaptopCare.Agent"] = "Phần chạy nền của app này",
        ["Memory Compression"] = "Do RAM gần đầy, đóng bớt app là giảm",
        ["GHelper"] = "Đang giữ quạt và giới hạn sạc, muốn tắt thì thoát từ icon khay",
        ["vgtray"] = "Chống gian lận của Riot", ["vgc"] = "Chống gian lận của Riot", ["vgm"] = "Chống gian lận của Riot"
    };
    private static readonly HashSet<string> SET_WINDOWS = new(StringComparer.OrdinalIgnoreCase) { "System", "Registry", "Memory Compression", "Secure System", "csrss", "winlogon", "dwm", "fontdrvhost" };
    private readonly AppUsage _objUsage = new();
    private readonly CpuClock _objClock = new();
    private readonly object _objLock = new();
    // tên exe → tên dễ đọc
    private readonly Dictionary<string, string> _dicTitle = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Memory Compression"] = "RAM nén của Windows", ["svchost"] = "Dịch vụ Windows", ["System"] = "Nhân Windows", ["dwm"] = "Vẽ màn hình Windows", ["MsMpEng"] = "Defender quét virus"
    };
    private readonly string _strWindows = Environment.GetFolderPath(Environment.SpecialFolder.Windows) + "\\";
    private readonly int _intSession = Process.GetCurrentProcess().SessionId;
    private readonly ConcurrentDictionary<(int, long), string?> _dicPath = new(); // khớp cả giờ mở nên không nhầm app
    private readonly ConcurrentDictionary<string, string> _dicIcon = new(StringComparer.OrdinalIgnoreCase);
    private List<AppRow>? _lstLast;
    private long _intTakenAt, _intGpuAt = -GPU_MS;
    private HashSet<int> _setGpu = [];
    private (string Name, long At) _objAsked = ("", 0);

    /// <param name="strOpen">App đang mở xem chi tiết, kèm từng tiến trình</param>
    public AppsInfo Get(string strOpen)
    {
        lock (_objLock)
        {
            // Cần 2 lần đo mới ra % CPU; lâu quá không đo thì đo lại từ đầu cho đúng lúc này
            if (_lstLast == null || Environment.TickCount64 - _intTakenAt > STALE_MS) { _objClock.Take(); _objUsage.Take(); Thread.Sleep(500); }
            else if (Environment.TickCount64 - _intTakenAt is < 500 and var intAgo) Thread.Sleep(500 - (int)intAgo); // sát quá thì % CPU nhảy lung tung
            List<AppRow> lst = _lstLast = _objUsage.Take();
            _intTakenAt = Environment.TickCount64;
            var setLive = lst.SelectMany(a => a.Procs).Select(p => (p.Pid, p.Created)).ToHashSet();
            foreach ((int, long) objKey in _dicPath.Keys) if (!setLive.Contains(objKey)) _dicPath.TryRemove(objKey, out _);
            string strGpu = ReadGpu();
            (double dblUsed, double dblTotal, _) = AppUsage.Memory();
            (double? dblGHz, double? dblMaxGHz) = _objClock.Get();
            return new AppsInfo(Math.Round(lst.Sum(a => a.Cpu ?? 0), 1), dblGHz, dblMaxGHz, Math.Round(dblUsed, 1), Math.Round(dblTotal, 1), strGpu,
                lst.Select(a => ToItem(a, a.Name.Equals(strOpen, StringComparison.OrdinalIgnoreCase))).ToList());
        }
    }

    /// <summary>Icon của các app đang chạy (PNG base64); app không có icon thì trả chuỗi rỗng.</summary>
    public Dictionary<string, string> GetIcons(string[] arrNames)
    {
        List<AppRow> lst;
        lock (_objLock) lst = _lstLast ?? [];
        var dic = new Dictionary<string, string>();
        foreach (string strName in arrNames)
            if (lst.Find(a => a.Name.Equals(strName, StringComparison.OrdinalIgnoreCase)) is { } objApp)
                dic[strName] = MainPath(objApp) is string strPath ? _dicIcon.GetOrAdd(strPath, ReadIcon) : "";
        return dic;
    }

    private static string ReadIcon(string strPath)
    {
        try
        {
            using Icon? objIcon = Icon.ExtractAssociatedIcon(strPath);
            if (objIcon == null) return "";
            using Bitmap objBmp = objIcon.ToBitmap();
            using var objMs = new MemoryStream();
            objBmp.Save(objMs, ImageFormat.Png);
            return Convert.ToBase64String(objMs.ToArray());
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or ExternalException or System.ComponentModel.Win32Exception) { return ""; }
    }

    // Chỉ hỏi driver khi card đang thức và hỏi thưa → card còn ngủ được
    private string ReadGpu()
    {
        DgpuState objState = DgpuInfo.GetState();
        if (objState is not { Power: "on", Problem: 0 }) { _setGpu = []; _intGpuAt = -GPU_MS; return objState.Power; }
        if (Environment.TickCount64 - _intGpuAt <= GPU_MS) return "on";
        _intGpuAt = Environment.TickCount64;
        if (DgpuInfo.GetProcs() is { } dic) _setGpu = [.. dic.Keys];
        return "on";
    }

    /// <summary>Mức cao nhất của từng app trong khoảng phút, đọc từ nhật ký hôm nay.</summary>
    public AppsAt GetAt(int intMinute, int intSpan)
    {
        AgentLink.Flush();
        List<AppLogRow> lst = AppLog.Read(DateTime.Today).Where(r => (int)r.Time.TimeOfDay.TotalMinutes is var m && m >= intMinute && m < intMinute + intSpan).ToList();
        return new AppsAt($"{intMinute / 60:00}:{intMinute % 60:00}", lst.Count > 0 ? lst.Max(r => r.MemPct) : null, Peak(lst.SelectMany(r => r.Cpu)), Peak(lst.SelectMany(r => r.Mem)));
    }

    /// <summary>Nhờ app tự đóng như bấm dấu X, chờ tối đa 5 giây.</summary>
    public async Task<AppCloseResult> CloseAsync(string strName, CancellationToken cancellationToken)
    {
        List<ProcRow> lstProcs = FindAllowed(strName, "close");
        List<IntPtr> lstWindows = Windows(lstProcs.Select(p => p.Pid).ToHashSet());
        bool boolDenied = false;
        foreach (IntPtr ptrHwnd in lstWindows) boolDenied |= !PostMessageW(ptrHwnd, 0x0010, 0, 0); // WM_CLOSE
        _objAsked = (strName, Environment.TickCount64);
        if (lstWindows.Count == 0) return new AppCloseResult(lstProcs.Count, false, false); // app chạy ẩn, không có cửa sổ để đóng
        return new AppCloseResult(await WaitAsync(lstProcs, cancellationToken), true, boolDenied);
    }

    /// <summary>Buộc tắt: chỉ sau khi đã nhờ đóng mà app chưa đóng.</summary>
    public async Task<AppCloseResult> KillAsync(string strName, CancellationToken cancellationToken)
    {
        if (!strName.Equals(_objAsked.Name, StringComparison.OrdinalIgnoreCase) || Environment.TickCount64 - _objAsked.At > FORCE_WITHIN_MS)
            throw new InvalidOperationException("Bấm Tắt trước, app không đóng mới buộc tắt được");
        List<ProcRow> lstProcs = FindAllowed(strName, "close");
        bool boolDenied = false;
        foreach (ProcRow p in lstProcs) boolDenied |= !Terminate(p);
        return new AppCloseResult(await WaitAsync(lstProcs, cancellationToken), true, boolDenied);
    }

    /// <summary>Khởi động lại explorer (taskbar, cửa sổ thư mục).</summary>
    public async Task<AppCloseResult> RestartShellAsync(CancellationToken cancellationToken)
    {
        List<ProcRow> lstProcs = FindAllowed(SHELL, "restart");
        bool boolDenied = false;
        foreach (ProcRow p in lstProcs) boolDenied |= !Terminate(p);
        int intLeft = await WaitAsync(lstProcs, cancellationToken);
        // Windows thường tự mở lại; sau 3 giây chưa có thì app mở
        for (int i = 0; i < 10 && !IsShellUp(); i++) await Task.Delay(300, CancellationToken.None);
        if (!IsShellUp()) Process.Start(new ProcessStartInfo(_strWindows + "explorer.exe") { UseShellExecute = true })?.Dispose();
        return new AppCloseResult(intLeft, true, boolDenied);
    }

    // ---- Khoá an toàn ----

    private List<ProcRow> FindAllowed(string strName, string strAction)
    {
        AppRow objApp = new AppUsage().Take().Find(a => a.Name.Equals(strName, StringComparison.OrdinalIgnoreCase)) ?? throw new InvalidOperationException("App này đã tắt rồi");
        (string? strCan, string? strReason) = Rule(objApp);
        if (strCan != strAction) throw new InvalidOperationException($"Không tắt '{strName}': {strReason ?? "không hợp lệ"}");
        return objApp.Procs;
    }

    private (string? Action, string? Reason) Rule(AppRow objApp)
    {
        if (DIC_BLOCK.TryGetValue(objApp.Name, out string? strReason)) return (null, strReason);
        if (objApp.Name.StartsWith("Asus", StringComparison.OrdinalIgnoreCase) || objApp.Name.StartsWith("ArmouryCrate", StringComparison.OrdinalIgnoreCase)) return (null, "Dịch vụ của ASUS");
        if (objApp.Procs.Exists(p => p.Session != _intSession)) return (null, "Dịch vụ chạy nền của Windows hoặc của máy");
        foreach (ProcRow p in objApp.Procs)
        {
            string? strPath = PathOf(p);
            if (strPath == null) return (null, "Chạy quyền cao hơn, muốn tắt thì mở Task Manager");
            if (strPath.Equals(_strWindows + "explorer.exe", StringComparison.OrdinalIgnoreCase)) return ("restart", null);
            if (strPath.StartsWith(_strWindows, StringComparison.OrdinalIgnoreCase)) return (null, "Phần của Windows");
            if (strPath.Contains(@"\Windows Defender", StringComparison.OrdinalIgnoreCase)) return (null, "Defender, giữ an toàn cho máy");
            if (strPath.Contains(@"\ASUS\", StringComparison.OrdinalIgnoreCase)) return (null, "Dịch vụ của ASUS");
            if (strPath.Contains(@"\Riot Vanguard\", StringComparison.OrdinalIgnoreCase)) return (null, "Chống gian lận của Riot");
        }
        return ("close", null);
    }

    // ---- Tiến trình ----

    private AppItem ToItem(AppRow a, bool boolOpen)
    {
        (string? strAction, string? strReason) = Rule(a);
        return new AppItem(a.Name, TitleOf(a), a.Procs.Count, Round(a.Cpu, 1), Math.Round(a.MemMB), Round(a.IoMB, 2), IsMine(a), a.Procs.Exists(p => _setGpu.Contains(p.Pid)), strAction, strReason,
            boolOpen ? MainPath(a) : null,
            boolOpen ? a.Procs.OrderByDescending(p => p.MemMB).Select(p => new AppProc(p.Pid, PathOf(p) is string s ? Path.GetFileName(s) : p.Name, Round(p.Cpu, 1), Math.Round(p.MemMB, 1), Round(p.IoMB, 2))).ToList() : null);
    }

    private static double? Round(double? dbl, int intDigits) => dbl is double d ? Math.Round(d, intDigits) : null;

    private bool IsMine(AppRow a) => !SET_WINDOWS.Contains(a.Name) && a.Procs.TrueForAll(p => p.Session == _intSession) && MainPath(a)?.StartsWith(_strWindows, StringComparison.OrdinalIgnoreCase) != true;

    // Tiến trình chính mở trước; đúng tên app thì mới lấy (WebView2 mồ côi thì không)
    private string? MainPath(AppRow a) => a.Procs.OrderBy(p => p.Created).Select(PathOf).FirstOrDefault(s => s != null && Path.GetFileNameWithoutExtension(s).Equals(a.Name, StringComparison.OrdinalIgnoreCase));

    private string TitleOf(AppRow a)
    {
        if (_dicTitle.TryGetValue(a.Name, out string? strTitle)) return strTitle;
        strTitle = a.Name;
        if (MainPath(a) is string strPath)
            try { if (FileVersionInfo.GetVersionInfo(strPath).FileDescription?.Trim() is { Length: > 0 and <= 48 } s) strTitle = s; }
            catch (FileNotFoundException) { }
        return _dicTitle[a.Name] = strTitle;
    }

    private List<AppPeak> Peak(IEnumerable<AppUse> lst) => lst.GroupBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
        .Select(g => new AppPeak(g.Key, TitleByName(g.Key), Math.Round(g.Max(a => a.Value), 1))).OrderByDescending(a => a.Value).Take(TOP).ToList();

    private string TitleByName(string strName) { lock (_objLock) return _dicTitle.GetValueOrDefault(strName, strName); }

    private static async Task<int> WaitAsync(List<ProcRow> lstProcs, CancellationToken cancellationToken)
    {
        long intEnd = Environment.TickCount64 + WAIT_MS;
        while (true)
        {
            int intLeft = lstProcs.Count(IsAlive);
            if (intLeft == 0 || Environment.TickCount64 >= intEnd) return intLeft;
            await Task.Delay(200, cancellationToken);
        }
    }

    private bool IsShellUp() => FindWindowW("Shell_TrayWnd", null) != IntPtr.Zero;

    private string? PathOf(ProcRow p) => _dicPath.GetOrAdd((p.Pid, p.Created), _ => ReadPath(p));

    private static string? ReadPath(ProcRow p) => Use(p, 0x1000, ptr =>
    {
        var sb = new StringBuilder(1024);
        int intSize = sb.Capacity;
        return QueryFullProcessImageNameW(ptr, 0, sb, ref intSize) ? sb.ToString() : null;
    });

    private static bool Terminate(ProcRow p) => !IsAlive(p) || Use(p, 0x1000 | 0x0001, ptr => TerminateProcess(ptr, 1) ? "ok" : null) != null || !IsAlive(p);

    // Mở được mà đã có mã thoát = đã tắt; không mở được vì thiếu quyền = còn chạy
    private static bool IsAlive(ProcRow p)
    {
        IntPtr ptr = OpenProcess(0x1000 | 0x00100000, false, p.Pid);
        if (ptr == IntPtr.Zero) return Marshal.GetLastWin32Error() == 5;
        try { return IsSame(ptr, p) && WaitForSingleObject(ptr, 0) == 0x102; }
        finally { CloseHandle(ptr); }
    }

    // Đúng tiến trình đã thấy (khớp giờ mở), tránh đụng nhầm app khác dùng lại số Pid
    private static string? Use(ProcRow p, int intAccess, Func<IntPtr, string?> fn)
    {
        IntPtr ptr = OpenProcess(intAccess, false, p.Pid);
        if (ptr == IntPtr.Zero) return null;
        try { return IsSame(ptr, p) ? fn(ptr) : null; }
        finally { CloseHandle(ptr); }
    }

    private static bool IsSame(IntPtr ptr, ProcRow p) => GetProcessTimes(ptr, out long intCreated, out _, out _, out _) && intCreated == p.Created;

    // Cửa sổ chính đang hiện; chủ của nó bị ẩn (app không lên taskbar) vẫn tính là cửa sổ chính
    private static List<IntPtr> Windows(HashSet<int> setPid)
    {
        var lst = new List<IntPtr>();
        EnumWindows((ptrHwnd, _) =>
        {
            GetWindowThreadProcessId(ptrHwnd, out int intPid);
            if (setPid.Contains(intPid) && IsWindowVisible(ptrHwnd) && !IsWindowVisible(GetWindow(ptrHwnd, 4))) lst.Add(ptrHwnd);
            return true;
        }, IntPtr.Zero);
        return lst;
    }

    private delegate bool EnumProc(IntPtr ptrHwnd, IntPtr ptrParam);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc fn, IntPtr ptrParam);
    [DllImport("user32.dll")] private static extern int GetWindowThreadProcessId(IntPtr ptrHwnd, out int intPid);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr ptrHwnd);
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr ptrHwnd, uint intCmd);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool PostMessageW(IntPtr ptrHwnd, uint intMsg, IntPtr ptrW, IntPtr ptrL);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowW(string strClass, string? strTitle);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr OpenProcess(int intAccess, bool boolInherit, int intPid);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr ptr);
    [DllImport("kernel32.dll")] private static extern uint WaitForSingleObject(IntPtr ptr, uint intMs);
    [DllImport("kernel32.dll")] private static extern bool TerminateProcess(IntPtr ptr, uint intCode);
    [DllImport("kernel32.dll")] private static extern bool GetProcessTimes(IntPtr ptr, out long intCreated, out long intExit, out long intKernel, out long intUser);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool QueryFullProcessImageNameW(IntPtr ptr, uint intFlags, StringBuilder sb, ref int intSize);
}
