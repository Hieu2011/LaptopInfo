// Cửa sổ chính: WebView2 nạp giao diện React từ wwwroot (hoặc Vite dev server). Author: Nguyễn Trung Hiếu
using System.Runtime.InteropServices;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace LaptopCare;

public sealed class MainForm : Form
{
    private const string HOST = "laptopcare.example"; // không dùng .local: chờ dò mạng ~2 giây
    private readonly WebView2 _objWeb = new() { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.FromArgb(10, 10, 10) };
    private readonly Bridge _objBridge = new();
    private readonly int _intAppsMsg = Program.AppsMessage();
    private string _strPage = StartPage();

    public MainForm()
    {
        Text = "LaptopCare";
        // Kích thước theo DPI (màn 150% → nhân 1.5), không vượt 92% vùng làm việc
        Rectangle objArea = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1920, 1080);
        Size objWant = LogicalToDeviceUnits(new Size(1400, 900));
        Size = new Size(Math.Min(objWant.Width, (int)(objArea.Width * 0.92)), Math.Min(objWant.Height, (int)(objArea.Height * 0.92)));
        MinimumSize = LogicalToDeviceUnits(new Size(980, 640));
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(10, 10, 10);
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        Controls.Add(_objWeb);
        Load += async (_, _) =>
        {
            if (_strPage is "" or "overview") _objBridge.PrefetchOverview();
            _ = Task.Run(Services.AgentLink.EnsureRunning);
            await InitAsync();
        };
        Resize += (_, _) => OnResized();
        FormClosed += (_, _) => _objBridge.Dispose();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int intDark = 1; // thanh tiêu đề tối
        _ = DwmSetWindowAttribute(Handle, 20, ref intDark, sizeof(int));
    }

    private async Task InitAsync()
    {
        string strData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LaptopCare", "WebView2");
        CoreWebView2Environment objEnv = await CoreWebView2Environment.CreateAsync(null, strData);
        await _objWeb.EnsureCoreWebView2Async(objEnv);
        CoreWebView2 objCore = _objWeb.CoreWebView2;

        string? strDevUrl = Environment.GetEnvironmentVariable("LAPTOPCARE_DEV_URL");
        bool boolDev = !string.IsNullOrEmpty(strDevUrl);
        objCore.Settings.AreDevToolsEnabled = boolDev;
        objCore.Settings.AreDefaultContextMenusEnabled = boolDev;
        objCore.Settings.IsStatusBarEnabled = false;
        objCore.Settings.IsZoomControlEnabled = false;
        objCore.Settings.AreBrowserAcceleratorKeysEnabled = boolDev;

        objCore.WebMessageReceived += async (_, e) =>
        {
            string strReply = await _objBridge.HandleAsync(e.WebMessageAsJson);
            objCore.PostWebMessageAsJson(strReply);
        };

        if (boolDev) objCore.Navigate(strDevUrl!);
        else
        {
            objCore.SetVirtualHostNameToFolderMapping(HOST, Path.Combine(AppContext.BaseDirectory, "wwwroot"), CoreWebView2HostResourceAccessKind.DenyCors);
            objCore.Navigate($"https://{HOST}/index.html" + (_strPage.Length > 0 ? "#" + Uri.EscapeDataString(_strPage) : ""));
        }
    }

    // Bấm "App đang chạy" ở khay lúc cửa sổ đã mở sẵn
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == _intAppsMsg && _intAppsMsg != 0)
        {
            _strPage = "apps";
            _ = _objWeb.CoreWebView2?.ExecuteScriptAsync("location.hash = 'apps'");
            return;
        }
        base.WndProc(ref m);
    }

    private static string StartPage() => Environment.GetCommandLineArgs().SkipWhile(a => a != "--page").Skip(1).FirstOrDefault() ?? "";

    // Thu nhỏ → ẩn WebView (trang dừng cập nhật) + giảm RAM
    private void OnResized()
    {
        if (_objWeb.CoreWebView2 == null) return;
        bool boolMin = WindowState == FormWindowState.Minimized;
        _objWeb.Visible = !boolMin;
        _objWeb.CoreWebView2.MemoryUsageTargetLevel = boolMin ? CoreWebView2MemoryUsageTargetLevel.Low : CoreWebView2MemoryUsageTargetLevel.Normal;
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr ptrHwnd, int intAttr, ref int intValue, int intSize);
}
