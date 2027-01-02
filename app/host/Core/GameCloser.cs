// Thoát game trước khi về Eco: nhờ đóng trước, còn thì buộc tắt. Không đụng Vanguard (vgc, vgtray). Author: Nguyễn Trung Hiếu
using System.ComponentModel;
using System.Diagnostics;

namespace LaptopCare.Core;

/// <param name="Closed">Tên game đã thoát, rỗng = không có game nào mở</param>
/// <param name="Left">Tên game chưa thoát được</param>
internal sealed record GameResult(string Closed, string Left);

internal static class GameCloser
{
    private const int ASK_MS = 5000, FORCE_MS = 6000;

    // Cha đứng trước con: LeagueClient tự mở lại giao diện nếu chỉ giao diện bị tắt
    private static readonly (string Name, string Title)[] ARR_GAMES =
    [
        ("League of Legends", "Liên Minh"), ("VALORANT-Win64-Shipping", "Valorant"), ("VALORANT", "Valorant"),
        ("LeagueClient", "Liên Minh"), ("LeagueClientUx", "Liên Minh"), ("LeagueClientUxRender", "Liên Minh"),
        ("RiotClientServices", "Riot Client"), ("Riot Client", "Riot Client"), ("RiotClientUx", "Riot Client"), ("RiotClientUxRender", "Riot Client")
    ];

    /// <summary>Liên Minh: chỉ có lúc trong trận. Valorant: sảnh và trận chung 1 tiến trình nên cứ coi là trong trận.</summary>
    public static bool InMatch()
    {
        List<Process> lst = Find(ARR_GAMES[..2]);
        Free(lst);
        return lst.Count > 0;
    }

    public static GameResult Close() => Close(ARR_GAMES);

    internal static GameResult Close((string Name, string Title)[] arrGames)
    {
        List<Process> lst = Find(arrGames);
        if (lst.Count == 0) return new GameResult("", "");
        List<string> lstTitles = Titles(lst, arrGames);
        foreach (Process obj in lst) Try(obj, p => p.CloseMainWindow());
        Free(lst);

        WaitGone(arrGames, ASK_MS, false);
        List<string> lstLeft = WaitGone(arrGames, FORCE_MS, true);
        return new GameResult(string.Join(", ", lstTitles.Except(lstLeft)), string.Join(", ", lstLeft));
    }

    // Mỗi vòng tìm lại từ đầu, vì game có thể tự mở lại tiến trình con
    private static List<string> WaitGone((string Name, string Title)[] arrGames, int intMs, bool boolForce)
    {
        long intEnd = Environment.TickCount64 + intMs;
        while (true)
        {
            List<Process> lst = Find(arrGames);
            List<string> lstLeft = Titles(lst, arrGames);
            if (boolForce) foreach (Process obj in lst) Try(obj, p => p.Kill());
            Free(lst);
            if (lstLeft.Count == 0 || Environment.TickCount64 >= intEnd) return lstLeft;
            Thread.Sleep(300);
        }
    }

    private static List<Process> Find((string Name, string Title)[] arrGames)
    {
        var lst = new List<Process>();
        foreach (Process obj in Process.GetProcesses())
            if (Order(obj, arrGames) >= 0) lst.Add(obj); else obj.Dispose();
        return [.. lst.OrderBy(p => Order(p, arrGames))];
    }

    private static int Order(Process obj, (string Name, string Title)[] arrGames)
    {
        try { return Array.FindIndex(arrGames, g => g.Name.Equals(obj.ProcessName, StringComparison.OrdinalIgnoreCase)); }
        catch (InvalidOperationException) { return -1; } // vừa thoát
    }

    private static List<string> Titles(List<Process> lst, (string Name, string Title)[] arrGames) =>
        [.. lst.Select(p => Order(p, arrGames)).Where(i => i >= 0).Select(i => arrGames[i].Title).Distinct()];

    // Vừa thoát hoặc Windows không cho: bỏ qua, vòng sau kiểm lại
    private static void Try(Process obj, Action<Process> fn)
    {
        try { fn(obj); }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception) { }
    }

    private static void Free(List<Process> lst) { foreach (Process obj in lst) obj.Dispose(); }
}
