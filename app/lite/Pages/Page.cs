// Khung chung của 1 trang: tự lấy số liệu theo chu kỳ khi đang hiện. Author: Nguyễn Trung Hiếu
using LaptopCare.Lite.Ui;

namespace LaptopCare.Lite.Pages;

internal abstract class Page
{
    public static readonly (string Key, string Label, int Icon)[] NAV =
    [
        ("overview", "Tổng quan", Glyph.DASHBOARD), ("control", "Điều khiển máy", Glyph.SLIDERS), ("apps", "App đang chạy", Glyph.APPS),
        ("battery", "Pin", Glyph.BATTERY), ("health", "Sức khoẻ máy", Glyph.HEALTH), ("cleaner", "Dọn rác", Glyph.BROOM),
        ("realtime", "Nhiệt & điện", Glyph.GAUGE), ("reports", "Báo cáo tiền điện", Glyph.MONEY), ("maintenance", "Bảo dưỡng", Glyph.CALENDAR)
    ];
    public static int IndexOf(string strKey) => Array.FindIndex(NAV, a => a.Key == strKey);

    private readonly List<Poll> _lstPoll = [];
    protected readonly Api Api;
    private readonly Canvas _objCanvas;

    protected Page(Api objApi, Canvas objCanvas) => (Api, _objCanvas) = (objApi, objCanvas);

    public abstract El Build();
    public virtual El? Dialog => null;
    public virtual void CancelDialog() { }
    public virtual void Show() { foreach (Poll p in _lstPoll) p.Start(); }
    public virtual void Hide() { foreach (Poll p in _lstPoll) p.Stop(); }

    /// <summary>Phần chạy nền vừa đổi cấu hình (phím Fn, bảng ở khay).</summary>
    public virtual void Sync() { }
    protected void RestartAll() { foreach (Poll p in _lstPoll) p.Restart(); }

    protected void Changed() => _objCanvas.Changed();
    protected IntPtr Handle => _objCanvas.Handle;

    /// <param name="intMs">0 = chỉ đọc 1 lần mỗi khi mở trang</param>
    protected Rpc<T> Every<T>(int intMs, Func<bool, Task<T>> fn) where T : class { var obj = new Rpc<T>(fn, intMs, Changed); _lstPoll.Add(obj); return obj; }
    protected Rpc<T> Every<T>(int intMs, Func<T> fn) where T : class => Every(intMs, _ => Task.FromResult(fn()));

    /// <summary>Chạy lệnh ở luồng phụ; trả null nếu xong, hoặc câu báo lỗi.</summary>
    protected static async Task<string?> TryRun(Func<Task> fn)
    {
        try { await Task.Run(fn); return null; }
        catch (Exception ex) { return ex.Message; }
    }
    protected static Task<string?> TryRun(Action fn) => TryRun(() => { fn(); return Task.CompletedTask; });
}

internal abstract class Poll
{
    public abstract void Start();
    public abstract void Stop();
    public abstract void Restart();
}

internal sealed class Rpc<T>(Func<bool, Task<T>> fn, int intMs, Action fnChanged) : Poll where T : class
{
    private readonly System.Windows.Forms.Timer _objTimer = new() { Interval = Math.Max(1, intMs) };
    private bool _boolBusy, _boolHooked;
    private int _intSeq;

    public T? Data { get; private set; }
    public string? Error { get; private set; }
    public bool Loading { get; private set; }
    /// <summary>Có số liệu mới từ lần đọc theo chu kỳ.</summary>
    public Action<T>? Got;

    public override void Start()
    {
        if (!_boolHooked) { _boolHooked = true; _objTimer.Tick += (_, _) => Refresh(); }
        Refresh();
        if (intMs > 0) _objTimer.Start();
    }

    public override void Stop() => _objTimer.Stop();

    /// <summary>Tham số đổi → bỏ lần đọc đang bay, đọc lại ngay.</summary>
    public override void Restart() { _intSeq++; _boolBusy = false; Refresh(); }

    public async void Refresh(bool boolForce = false)
    {
        if (_boolBusy) return;
        _boolBusy = Loading = true;
        int intMine = ++_intSeq;
        if (Data == null || boolForce || intMs == 0) fnChanged();
        try
        {
            T obj = await Task.Run(() => fn(boolForce));
            if (intMine != _intSeq) return;
            (Data, Error) = (obj, null);
            Got?.Invoke(obj);
        }
        catch (Exception ex) { if (intMine == _intSeq) Error = ex.Message; }
        if (intMine != _intSeq) return;
        _boolBusy = Loading = false;
        fnChanged();
    }

    /// <summary>Ghi đè bằng kết quả vừa nhận từ lệnh ghi; lần đọc đang bay bị bỏ.</summary>
    public void Override(T obj)
    {
        _intSeq++;
        _boolBusy = Loading = false;
        (Data, Error) = (obj, null);
        fnChanged();
    }
}
