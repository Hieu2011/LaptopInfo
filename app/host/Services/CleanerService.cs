// Dọn rác: chỉ các thư mục cache cố định trong danh sách, anh tick mới xoá, không theo junction. Author: Nguyễn Trung Hiếu
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace LaptopCare.Services;

/// <param name="Blocked">Lý do chưa dọn được (vd: Chrome đang mở)</param>
public sealed record CleanItem(string Id, string Name, string Note, long Bytes, int Files, bool Suggested, string? Blocked);
public sealed record CleanResult(string Id, string Name, long FreedBytes, int DeletedFiles, int SkippedFiles);

internal sealed class CleanerService
{
    private sealed record Target(string Id, string Name, string Note, bool Suggested, int MinDays, string[] Processes, Func<IEnumerable<string>> Roots, string[]? Exclude = null);

    private const string RECYCLE = "recycle";
    private static readonly string LOCAL = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    private static readonly string ROAMING = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
    private static readonly string[] ARR_BROWSER_CACHE = ["Cache", "Code Cache", "GPUCache", "DawnGraphiteCache", "DawnWebGPUCache"];
    private readonly object _objLock = new();

    private static readonly Target[] ARR_TARGET =
    [
        new("temp", "File tạm của Windows và app", "Chỉ xoá file cũ hơn 3 ngày, file đang mở thì bỏ qua", true, 3, [], () => [Path.Combine(LOCAL, "Temp")],
            ["claude", ".net", "LaptopCare"]),
        new("crash", "Báo cáo lỗi, file dump của app", "Chỉ dùng khi cần gửi lỗi cho hãng", true, 0, [], () =>
            [Path.Combine(LOCAL, "CrashDumps"), Path.Combine(LOCAL, @"Microsoft\Windows\WER\ReportArchive"), Path.Combine(LOCAL, @"Microsoft\Windows\WER\ReportQueue")]),
        new("chrome", "Cache Chrome", "Không mất mật khẩu, lịch sử hay đăng nhập. Trang web tải lại lần đầu hơi chậm", true, 0, ["chrome"], () => BrowserRoots(@"Google\Chrome\User Data")),
        new("edge", "Cache Edge", "Không mất mật khẩu, lịch sử hay đăng nhập", true, 0, ["msedge"], () => BrowserRoots(@"Microsoft\Edge\User Data")),
        new("vsix", "File cài extension VS Code đã dùng xong", "Extension vẫn giữ nguyên", true, 0, [], () => [Path.Combine(ROAMING, @"Code\CachedExtensionVSIXs")]),
        new("vscode", "Cache VS Code", "Không mất cài đặt hay file đang làm", false, 0, ["Code"], () =>
            [Path.Combine(ROAMING, @"Code\Cache"), Path.Combine(ROAMING, @"Code\CachedData"), Path.Combine(ROAMING, @"Code\Code Cache"), Path.Combine(ROAMING, @"Code\GPUCache")]),
        new("nuget", "Cache tải NuGet", "Package đã cài vẫn còn. Restore gói mới sẽ phải tải lại", false, 0, ["dotnet", "devenv", "MSBuild"], () =>
            [Path.Combine(LOCAL, @"NuGet\v3-cache"), Path.Combine(LOCAL, @"NuGet\http-cache")]),
        new("npm", "Cache npm", "npm install lần sau phải tải lại", false, 0, ["node"], () =>
            [Path.Combine(Environment.GetEnvironmentVariable("npm_config_cache") ?? Path.Combine(LOCAL, "npm-cache"), "_cacache")]),
        new("shader", "Cache shader card đồ hoạ", "Game sẽ khựng nhẹ vài phút đầu để tạo lại. Chỉ dọn khi game lỗi hình", false, 0,
            ["League of Legends", "LeagueClient", "VALORANT-Win64-Shipping"], () => [Path.Combine(LOCAL, @"NVIDIA\DXCache"), Path.Combine(LOCAL, "D3DSCache")]),
    ];

    public List<CleanItem> Scan()
    {
        lock (_objLock)
        {
            // Mỗi mục đo song song, ổ SSD chịu tốt
            List<CleanItem> lst = ARR_TARGET.AsParallel().AsOrdered().WithDegreeOfParallelism(4).Select(t =>
            {
                long intBytes = 0;
                int intFiles = 0;
                foreach (FileInfo f in Files(t)) { intBytes += f.Length; intFiles++; }
                return new CleanItem(t.Id, t.Name, t.Note, intBytes, intFiles, t.Suggested, Blocked(t));
            }).ToList();
            var objBin = new SHQUERYRBINFO { cbSize = Marshal.SizeOf<SHQUERYRBINFO>() };
            if (SHQueryRecycleBinW(null, ref objBin) == 0)
                lst.Add(new CleanItem(RECYCLE, "Thùng rác", "Xoá hẳn, không khôi phục được. Anh xem lại thùng rác trước khi tick", objBin.i64Size, (int)objBin.i64NumItems, false, null));
            return lst.OrderByDescending(i => i.Bytes).ToList();
        }
    }

    public List<CleanResult> Clean(IReadOnlyCollection<string> lstIds)
    {
        lock (_objLock)
        {
            var lst = new List<CleanResult>();
            foreach (string strId in lstIds.Distinct())
            {
                if (strId == RECYCLE) { lst.Add(EmptyRecycle()); continue; }
                Target objT = ARR_TARGET.FirstOrDefault(t => t.Id == strId) ?? throw new ArgumentException($"Mục dọn không hợp lệ: '{strId}'");
                if (Blocked(objT) is string strWhy) throw new InvalidOperationException($"{objT.Name}: {strWhy}");
                long intFreed = 0;
                int intDeleted = 0, intSkipped = 0;
                foreach (FileInfo f in Files(objT).ToList())
                {
                    long intLen = f.Length;
                    try { f.Delete(); intFreed += intLen; intDeleted++; }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { intSkipped++; } // đang mở / chỉ đọc → bỏ qua
                }
                foreach (string strRoot in Roots(objT)) RemoveEmpty(new DirectoryInfo(strRoot), objT, true);
                lst.Add(new CleanResult(objT.Id, objT.Name, intFreed, intDeleted, intSkipped));
            }
            return lst;
        }
    }

    private static CleanResult EmptyRecycle()
    {
        var objBin = new SHQUERYRBINFO { cbSize = Marshal.SizeOf<SHQUERYRBINFO>() };
        SHQueryRecycleBinW(null, ref objBin);
        if (objBin.i64NumItems > 0 && SHEmptyRecycleBinW(IntPtr.Zero, null, 7) != 0) throw new InvalidOperationException("Windows không dọn được thùng rác");
        return new CleanResult(RECYCLE, "Thùng rác", objBin.i64Size, (int)objBin.i64NumItems, 0);
    }

    private static string? Blocked(Target objT)
    {
        foreach (string strName in objT.Processes)
        {
            Process[] arr = Process.GetProcessesByName(strName);
            foreach (Process obj in arr) obj.Dispose();
            if (arr.Length > 0) return $"Đóng {strName} trước rồi dọn";
        }
        return null;
    }

    private static IEnumerable<string> BrowserRoots(string strUserData)
    {
        string strRoot = Path.Combine(LOCAL, strUserData);
        if (!Directory.Exists(strRoot)) return [];
        return Directory.GetDirectories(strRoot).Where(d => Path.GetFileName(d) is var n && (n == "Default" || n.StartsWith("Profile ", StringComparison.Ordinal)))
            .SelectMany(d => ARR_BROWSER_CACHE.Select(c => Path.Combine(d, c)));
    }

    // Thư mục gốc phải là thư mục thật, không phải junction/symlink trỏ đi nơi khác
    private static IEnumerable<string> Roots(Target objT) =>
        objT.Roots().Where(r => Path.IsPathFullyQualified(r) && Directory.Exists(r) && (File.GetAttributes(r) & FileAttributes.ReparsePoint) == 0);

    private static IEnumerable<FileInfo> Files(Target objT) => Roots(objT).SelectMany(r => Walk(new DirectoryInfo(r), objT, true));

    private static IEnumerable<FileInfo> Walk(DirectoryInfo objDir, Target objT, bool boolTop)
    {
        var objOpt = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
        DateTime dtLimit = DateTime.UtcNow.AddDays(-objT.MinDays);
        foreach (FileSystemInfo obj in objDir.EnumerateFileSystemInfos("*", objOpt))
        {
            if (boolTop && objT.Exclude?.Contains(obj.Name, StringComparer.OrdinalIgnoreCase) == true) continue;
            if (obj is DirectoryInfo objSub)
                foreach (FileInfo f in Walk(objSub, objT, false)) yield return f;
            else if (obj is FileInfo objFile && (objT.MinDays == 0 || objFile.LastWriteTimeUtc < dtLimit && objFile.CreationTimeUtc < dtLimit))
                yield return objFile;
        }
    }

    private static void RemoveEmpty(DirectoryInfo objDir, Target objT, bool boolTop)
    {
        var objOpt = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
        foreach (DirectoryInfo objSub in objDir.EnumerateDirectories("*", objOpt).ToList())
        {
            if (boolTop && objT.Exclude?.Contains(objSub.Name, StringComparer.OrdinalIgnoreCase) == true) continue;
            if (objT.MinDays > 0 && objSub.CreationTimeUtc >= DateTime.UtcNow.AddDays(-objT.MinDays)) continue;
            RemoveEmpty(objSub, objT, false);
            try { objSub.Delete(false); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } // còn file → giữ
        }
    }

    [StructLayout(LayoutKind.Sequential)] private struct SHQUERYRBINFO { public int cbSize; public long i64Size, i64NumItems; }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern int SHQueryRecycleBinW(string? strRoot, ref SHQUERYRBINFO obj);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern int SHEmptyRecycleBinW(IntPtr ptrHwnd, string? strRoot, uint intFlags);
}
