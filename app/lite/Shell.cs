// Cửa sổ chính: thanh bên + trang đang mở. Author: Nguyễn Trung Hiếu
using System.Runtime.InteropServices;
using LaptopCare.Lite.Pages;
using LaptopCare.Lite.Ui;
using static LaptopCare.Lite.Ui.Kit;

namespace LaptopCare.Lite;

internal sealed class Shell : Form
{
    private static readonly int CHANGED_MESSAGE = (int)RegisterWindowMessageW(Core.ControlConfig.CHANGED_MESSAGE);
    private readonly Api _objApi = new();
    private readonly Canvas _objCanvas = new();
    private readonly Page?[] _arrPage = new Page?[Page.NAV.Length]; // mở tới đâu tạo tới đó
    private int _intPage;
    private bool _boolMin;

    public Shell(string strTitle, string strPage)
    {
        _objApi.Warm();
        Text = strTitle;
        // Kích thước theo DPI, không vượt 92% vùng làm việc
        Rectangle objArea = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1920, 1080);
        Size objWant = LogicalToDeviceUnits(new Size(1400, 900));
        Size = new Size(Math.Min(objWant.Width, (int)(objArea.Width * 0.92)), Math.Min(objWant.Height, (int)(objArea.Height * 0.92)));
        MinimumSize = LogicalToDeviceUnits(new Size(1100, 620));
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Theme.BG;
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);

        _intPage = Math.Max(0, Page.IndexOf(strPage));
        _objCanvas.BuildSide = BuildSide;
        _objCanvas.BuildPage = () => Current.Build();
        _objCanvas.BuildDialog = () => Current.Dialog;
        _objCanvas.CancelDialog = () => Current.CancelDialog();
        Controls.Add(_objCanvas);

        Shown += (_, _) =>
        {
            _objCanvas.Focus();
            Current.Show();
            _ = Task.Run(Services.AgentLink.EnsureRunning);
        };
        Resize += (_, _) => OnMinimize();
        FormClosed += (_, _) => { Current.Hide(); _objApi.Dispose(); };
    }

    private Page Current => _arrPage[_intPage] ??= Page.NAV[_intPage].Key switch
    {
        "control" => new ControlPage(_objApi, _objCanvas),
        "apps" => new AppsPage(_objApi, _objCanvas),
        "battery" => new BatteryPage(_objApi, _objCanvas),
        "health" => new HealthPage(_objApi, _objCanvas),
        "cleaner" => new CleanerPage(_objApi, _objCanvas),
        "realtime" => new RealtimePage(_objApi, _objCanvas),
        "reports" => new ReportsPage(_objApi, _objCanvas),
        "maintenance" => new MaintenancePage(_objApi, _objCanvas),
        _ => new OverviewPage(_objApi, _objCanvas)
    };

    private void Go(int intPage)
    {
        if (intPage == _intPage || intPage < 0 || intPage >= _arrPage.Length) return;
        Current.Hide();
        _intPage = intPage;
        _objCanvas.ScrollTop();
        if (_boolMin) return; // mở lại cửa sổ mới đọc
        Current.Show();
        _objCanvas.Rebuild();
    }

    private El BuildSide()
    {
        var arr = new List<El?>
        {
            Rows(10, new Logo(), Cols(1, T("LaptopCare", 14, 600), Dim("TUF F16 · bền 10 năm")).Flex()),
            new Space(12)
        };
        for (int n = 0; n < Page.NAV.Length; n++)
        {
            int i = n;
            bool boolOn = i == _intPage;
            Color c = boolOn ? Theme.TEXT : Theme.DIM;
            arr.Add(new Pad(Rows(10, new Ico(Page.NAV[i].Icon, 16, boolOn ? Theme.BLUE : c), T(Page.NAV[i].Label, 14, boolOn ? 600 : 400, c).Flex()), 10, 8)
                { Id = "nav:" + Page.NAV[i].Key, Click = () => Go(i), HoverFill = !boolOn, Fill = boolOn ? Theme.MUTED : null, Radius = 8 });
        }
        arr.Add(new Space(8));
        arr.Add(new Pad(Note("Đóng cửa sổ là app thoát hẳn, icon khay lo phần chạy nền"), 10, 0));
        return new Pad(new Col(3, arr), 12, 20) { Fill = Theme.CARD, Radius = 0 };
    }

    // Thu nhỏ → ngừng đọc số liệu
    private void OnMinimize()
    {
        bool boolMin = WindowState == FormWindowState.Minimized;
        if (boolMin == _boolMin) return;
        _boolMin = boolMin;
        if (boolMin) Current.Hide(); else Current.Show();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int intDark = 1; // thanh tiêu đề tối
        _ = DwmSetWindowAttribute(Handle, 20, ref intDark, sizeof(int));
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == Program.PAGE_MESSAGE && m.Msg != 0) { Go((int)m.WParam); return; }
        if (m.Msg == CHANGED_MESSAGE && m.Msg != 0) { if (!_boolMin) Current.Sync(); return; }
        base.WndProc(ref m);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern uint RegisterWindowMessageW(string strName);
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr ptrHwnd, int intAttr, ref int intValue, int intSize);

    private sealed class Logo : El
    {
        public override int Natural(int intMax) => Theme.S(36);
        public override void Layout(int w) { W = H = Theme.S(36); }
        public override void Paint(Painter p)
        {
            var r = new Rectangle(Box.X, Box.Y + p.OffsetY, W, H);
            using var objBrush = new System.Drawing.Drawing2D.LinearGradientBrush(r, Theme.BLUE, Theme.GREEN, 45f);
            using var objPath = Painter.Round(r, Theme.S(10));
            p.G.FillPath(objBrush, objPath);
            p.Icon(Glyph.HEALTH, Box, 20, Color.White);
        }
    }
}
