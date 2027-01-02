// Trang Điều khiển máy: chế độ, sạc, card rời, màn, quạt, bàn phím. Author: Nguyễn Trung Hiếu
using LaptopCare.Core;
using LaptopCare.Lite.Ui;
using LaptopCare.Services;
using static LaptopCare.Lite.Ui.Kit;

namespace LaptopCare.Lite.Pages;

internal sealed class ControlPage : Page
{
    private static readonly (int, string)[] ARR_BOOST = [(-1, "Giữ như Windows đang để"), (0, "Tắt boost (mát nhất)"), (3, "Efficient Enabled (khuyên dùng)"), (1, "Enabled"), (4, "Efficient Aggressive"), (2, "Aggressive (nóng nhất)")];
    private static readonly (int, string)[] ARR_WINPOWER = [(-1, "Mặc định theo chế độ"), (0, "Tiết kiệm"), (1, "Cân bằng"), (2, "Hiệu năng cao")];
    private static readonly (int, string)[] ARR_COLOR = [(11, "Mặc định"), (17, "Eyecare (dịu mắt)"), (13, "Vivid (rực rỡ)"), (25, "Cinema (xem phim)"), (22, "Scenery (phong cảnh)"), (21, "Racing (đua xe)"), (23, "RTS (chiến thuật)"), (24, "FPS (bắn súng)")];
    private static readonly (int, string)[] ARR_SHAPE = [(LightMix.SMOOTH, "Chuyển mượt"), (LightMix.JUMP, "Nhảy màu"), (LightMix.BREATHE, "Thở nhiều màu"), (LightMix.FLASH, "Chớp đôi")];
    private static readonly string[] ARR_SHAPE_HINT = ["Màu này tan dần sang màu kia", "Đứng một màu vài giây rồi đổi thẳng sang màu kế", "Sáng lên rồi mờ dần, mỗi nhịp một màu", "Chớp 2 cái rồi sang màu kế, nhìn lâu dễ mỏi mắt"];
    private static readonly (int, string)[] ARR_MODE = [(2, "Silent"), (0, "Balanced"), (1, "Turbo")];
    private static readonly string[] ARR_AUTO_ECO =
    [
        "Card giữ nguyên khi cắm hoặc rút sạc.", "Rút sạc 30 giây là ngắt card. Cắm lại vẫn giữ Eco.",
        "Rút sạc thì về Eco, cắm sạc thì bật card. Máy nóng hơn nếu cắm điện chỉ để làm việc."
    ];
    private static readonly string[] ARR_LIMIT = ["Đúng mức ASUS cài.", "Khoảng 70 W, 80°C. Chơi game mát hơn, FPS có thể giảm nhẹ.", "Chỉ hạ được, không vượt mức của hãng."];

    private readonly Rpc<ControlInfo> _objData;
    private readonly FanSection _objFan;
    private readonly TextBox _objName;
    private readonly Dictionary<int, (TextBox Box, int Saved)> _dicWatt = [];
    private Preset? _objEdit, _objMatch; // _objMatch: đang hỏi có rời trận không
    private string? _strBusy;
    private (Level Level, string Text)? _objMsg;

    public ControlPage(Api objApi, Canvas objCanvas) : base(objApi, objCanvas)
    {
        _objData = Every(5000, () => Api.Control.Get());
        _objFan = new FanSection(this, Every(3000, () => Api.Control.GetFan()));
        _objName = Input.Create("preset", "Tên chế độ", Changed, Preset.MAX_NAME);
    }

    public override void Sync() => RestartAll();
    public override void Hide() { base.Hide(); (_objEdit, _objMatch, _objMsg) = (null, null, null); }

    // ---- Lệnh: chỉ gửi khi anh bấm ----

    private async void Run(string strKey, Func<string?> fn, Action? fnOk = null)
    {
        if (_strBusy != null) return;
        (_strBusy, _objMsg) = (strKey, null);
        Changed();
        string? strText = null, strError = await TryRun(() => { strText = fn(); });
        _strBusy = null;
        if (strError != null) { _objMsg = (Level.Critical, strError); _objData.Restart(); }
        else { if (strText != null) _objMsg = (Level.Good, strText); fnOk?.Invoke(); }
        Changed();
    }

    // Lệnh trả về trạng thái mới
    private void Send(string strKey, Func<ControlInfo> fn, string? strDone = null, Action? fnOk = null)
    {
        ControlInfo? c = null;
        Run(strKey, () => { c = fn(); return strDone; }, () => { if (c != null) _objData.Override(c); fnOk?.Invoke(); });
    }

    private void Set(string strKey, int intValue, int intMode = 0) => Send(strKey, () => Api.Control.Set(strKey, intValue, intMode));
    private void Set(string strKey, bool boolOn) => Set(strKey, boolOn ? 1 : 0);

    public override El Build()
    {
        if (_objData.Data is not { } c) return _objData.Error is string s ? Error(s) : Loading("Điều khiển máy");
        bool boolOn = c.CanControl && _strBusy == null;
        return Cols(20,
            PageHead("Điều khiển máy", (c.Ac ? "Đang cắm điện" : "Đang chạy pin") + ". Chế độ và đèn phím nhớ riêng cho lúc cắm điện và lúc chạy pin"),
            c.Supported ? null : Notice(Level.Critical, "Không mở được driver ASUS nên chỉ xem được số liệu."),
            Owner(c),
            _objMsg is { } objMsg ? Notice(objMsg.Level, objMsg.Text) : null,
            PresetCard(c, boolOn),
            new Grid(2, 16, [ModeCard(c, boolOn), ChargeCard(c, boolOn), GpuCard(c, boolOn), ScreenCard(c, boolOn)]) { MinCol = 330 },
            _objFan.Build(boolOn),
            KeyboardCard(c, boolOn),
            TuneCard(c, boolOn));
    }

    private El Owner(ControlInfo c)
    {
        string strNote = c.CanControl ? "Muốn quay lại G-Helper thì bấm nút bên phải."
            : !c.AgentRunning ? "Phần chạy nền (icon khay) chưa bật nên chưa chuyển được. Đóng app rồi mở lại là tự bật."
            : "Bấm nút bên phải: LaptopCare chép cài đặt của G-Helper, thoát G-Helper và tắt tự chạy. Không gỡ cài đặt.";
        void Takeover(bool b) => Send("takeover", () => Api.Control.Takeover(b), b ? "LaptopCare đang điều khiển máy. G-Helper vẫn còn cài, chỉ tắt tự chạy." : "Đã trả quyền lại cho G-Helper.");
        return Notice(c.CanControl ? Level.Good : Level.Warning, Rows(16,
            Cols(2, new Txt(c.CanControl ? "LaptopCare đang điều khiển máy" : c.Enabled ? "G-Helper vừa mở lại nên LaptopCare tạm dừng" : "G-Helper đang điều khiển, trang này chỉ xem", 14, 600) { Wrap = true }, Note(strNote)).Flex(),
            c.CanControl ? null : new Btn("take", _strBusy == "takeover" ? "Đang chuyển…" : "Dùng LaptopCare", () => Takeover(true), Kind.Primary) { Enabled = c.Supported && c.AgentRunning && _strBusy == null },
            c.Enabled && c.GHelperFound ? new Btn("give", "Trả lại G-Helper", () => Takeover(false)) { Enabled = _strBusy == null } : null));
    }

    // ---- Chế độ nhanh ----

    private static string Describe(Preset p) => string.Join(" · ", new[]
    {
        ARR_MODE.First(m => m.Item1 == p.Mode).Item2, p.Eco switch { 1 => "Eco", 0 => "Standard", _ => "" }, p.Hz > 0 ? $"{p.Hz} Hz" : "",
        p.Eco != 1 && p.GpuLimit >= 0 ? new[] { "card theo hãng", "card mát hơn", "card tự chỉnh" }[p.GpuLimit] : ""
    }.Where(s => s.Length > 0));

    private El PresetCard(ControlInfo c, bool boolOn)
    {
        var arr = new List<El?>();
        foreach (Preset p in c.Presets)
        {
            bool boolNow = p.Slot == c.PresetNow, boolBusy = _strBusy == $"preset{p.Slot}";
            arr.Add(new Pad(Rows(4,
                new Pad(Cols(2, Rows(8, T(p.Name, 14, 600, boolOn ? null : Theme.DIM), boolBusy ? Dim("đang chuyển…") : boolNow ? Dim("đang dùng") : null), Dim(Describe(p))), 12, 9)
                    { Id = $"preset:{p.Slot}", Enabled = boolOn, HoverFill = true, Radius = 8, Click = () => Pick(p) }.Flex(),
                new Btn($"edit:{p.Slot}", "", () => Edit(p), Kind.Ghost, Glyph.EDIT) { Enabled = boolOn, Tip = $"Sửa chế độ {p.Name}" }), 3, 3)
                { Line = boolNow ? Theme.BLUE : Theme.BORDER, Fill = boolNow ? Theme.Alpha(Theme.BLUE, .12) : null, Radius = 9 });
        }
        if (c.Presets.Count < Preset.MAX)
            arr.Add(new Pad(Rows(8, new Ico(Glyph.ADD, 14, Theme.DIM), Dim("Thêm chế độ", 13.5).Flex()), 14, 20) { Id = "preset:new", Enabled = boolOn, HoverFill = true, Line = Theme.INPUT, Dash = true, Radius = 9, Click = () => Edit(new Preset(-1, "", 2, -1, 0, -1)) });
        return Card(Head("Chế độ nhanh", "Một nút đổi cùng lúc chế độ máy, card rời và màn laptop. Chế độ có Eco sẽ thoát Liên Minh, Valorant, Riot Client trước", Glyph.BOLT), new Grid(4, 12, arr) { MinCol = 215 }, _objEdit is { } objEdit ? PresetForm(objEdit, c, boolOn) : null);
    }

    private void Pick(Preset p)
    {
        if (!Api.Control.NeedsMatchAsk(p)) { Apply(p, false); return; }
        _objMatch = p;
        Changed();
    }

    private void Apply(Preset p, bool boolLeaveMatch)
    {
        _objMatch = null;
        Run($"preset{p.Slot}", () => Api.Control.ApplyPreset(p.Slot, boolLeaveMatch), () => _objData.Restart());
    }

    public override void CancelDialog() { _objMatch = null; Changed(); }

    public override El? Dialog => _objMatch is not { } p ? null : new Pad(Cols(10,
        new Txt(MachineControl.MATCH_TITLE, 16, 600) { Wrap = true },
        new Txt(MachineControl.MATCH_TEXT, 13.5, 400, Theme.DIM) { Wrap = true },
        new Space(4),
        new Row(8, [new Btn("dlg:no", "Chơi tiếp", CancelDialog), new Btn("dlg:yes", "Thoát trận", () => Apply(p, true), Kind.Danger)]) { AlignEnd = true }), 24, 22)
        { Fill = Theme.CARD, Line = Theme.INPUT };

    private void Edit(Preset p) { (_objEdit, _objName.Text) = (p, p.Name); Changed(); }

    private El PresetForm(Preset p, ControlInfo c, bool boolOn)
    {
        void Change(Preset o) { _objEdit = o; Changed(); }
        El Field(string strLabel, El e) => Cols(4, Dim(strLabel), e);
        void Close() { _objEdit = null; Changed(); }
        return new Pad(Cols(14,
            new Grid(5, 12, [
                Field("Tên", new Input(_objName)),
                Field("Chế độ máy", new Drop("p:mode", p.Mode, ARR_MODE, v => Change(p with { Mode = v }), boolOn)),
                Field("Card rời", new Drop("p:eco", p.Eco, [(-1, "Giữ nguyên"), (1, "Eco (tắt card)"), (0, "Standard (bật card)")], v => Change(p with { Eco = v }), boolOn)),
                Field("Giới hạn card", new Drop("p:limit", p.GpuLimit, [(-1, "Giữ nguyên"), (0, "Theo hãng"), (1, "Mát hơn"), (2, "Tự chỉnh")], v => Change(p with { GpuLimit = v }), boolOn && p.Eco != 1)),
                Field("Màn laptop", new Drop("p:hz", p.Hz, [(0, "Giữ nguyên"), .. HzOptions(c)], v => Change(p with { Hz = v }), boolOn))]) { MinCol = 150 },
            Rows(8,
                new Btn("p:save", "Lưu", () => { string s = _objName.Text.Trim(); Send("presetEdit", () => Api.Control.SavePreset(p.Slot, s, p.Mode, p.Eco, p.Hz, p.GpuLimit), null, Close); }, Kind.Primary, 0, true) { Enabled = boolOn && _objName.Text.Trim().Length > 0 },
                new Btn("p:cancel", "Huỷ", Close, Kind.Outline, 0, true), new Space().Flex(),
                p.Slot < 0 ? null : new Btn("p:delete", "Xoá chế độ này", () => Send("presetEdit", () => Api.Control.DeletePreset(p.Slot), null, Close), Kind.Ghost, 0, true) { Enabled = boolOn })), 16, 14) { Line = Theme.BORDER, Radius = 8 };
    }

    private static (int, string)[] HzOptions(ControlInfo c) => new[] { 60, 144, c.HzAc, c.HzDc }.Concat(c.ScreenHzList).Distinct().Order().Select(i => (i, $"{i} Hz")).ToArray();

    // ---- Chế độ, sạc, card, màn ----

    private El ModeCard(ControlInfo c, bool boolOn) => Card(
        Head("Chế độ hiệu năng", "Silent khi gõ code, Balanced khi build nhiều hoặc chơi game. Turbo nóng và ồn, ít khi cần", Glyph.GAUGE),
        new Seg("mode", c.Mode, c.Modes.Select(m => (m.Mode, m.Name)).ToArray(), v => Set("mode", v), boolOn));

    private El ChargeCard(ControlInfo c, bool boolOn) => Card(
        Head("Giới hạn sạc", "Máy TUF chỉ nhận 3 mức. Cắm điện cả ngày thì để 60%", Glyph.CHARGING),
        new Seg("charge", c.ChargeLimit, MachineControl.ARR_CHARGE.Select(i => (i, $"{i}%")).ToArray(), v => Set("charge", v), boolOn),
        Setting("Sạc đầy 1 lần", "Trước khi mang máy đi xa. Đầy hoặc rút sạc là tự về mức trên", new Toggle("chargeFull", c.ChargeFull, b => Set("chargeFull", b), boolOn)));

    private El GpuCard(ControlInfo c, bool boolOn)
    {
        string strNow = c.Eco == true ? " Card đang tắt, bật Standard là tự áp." : c.GpuNowW == null ? "" : $" Card đang được chạy tới {c.GpuNowW} W{(c.GpuNowC == null ? "" : $", ngưỡng {c.GpuNowC}°C")}.";
        string strPower = c.GpuPower switch { "off" => "Card rời đã ngắt điện", "sleep" => "Card rời đang ngủ", _ => "Card rời đang chạy" };
        void SetGpu(bool boolEco) => Run("gpu", () => Api.Control.SetGpu(boolEco), () => _objData.Restart());
        return Card(
            Head("Card rời RTX 5060", strPower + (c.GpuProblem > 0 && c.GpuPower != "off" ? $" · mã lỗi {c.GpuProblem}" : ""), Glyph.GPU),
            new Seg("gpu", c.Eco switch { null => null, true => 1, _ => 0 }, [(1, "Eco (tắt card)"), (0, "Standard (bật card)")], v => SetGpu(v == 1), boolOn && c.GpuBlock == null),
            _strBusy == "gpu" ? Busy("Đang đổi, có thể tới 40 giây. Đừng tắt máy.") : Note(c.GpuBlock ?? "Làm việc để Eco cho mát, chơi game thì bật Standard trước khi mở game."),
            Cols(7, T("Tự đổi card theo sạc", 14, 500), new Seg("autoEco", c.AutoEco, [(0, "Tắt"), (1, "Rút sạc về Eco"), (2, "Optimized")], v => Set("autoEco", v), boolOn),
                Note(ARR_AUTO_ECO[Math.Clamp(c.AutoEco, 0, 2)] + (c.AutoEco > 0 ? " Áp từ lần cắm hoặc rút sạc sau." : ""))),
            !c.GpuLimitOk ? null : Cols(7, T("Giới hạn điện và nhiệt", 14, 500), new Seg("gpuLimit", c.GpuLimit, [(0, "Theo hãng"), (1, "Mát hơn"), (2, "Tự chỉnh")], v => Set("gpuLimit", v), boolOn),
                c.GpuLimit != 2 ? null : Rows(8,
                    new Drop("gpuLimitW", c.GpuLimitW, new[] { 50, 55, 60, 65, 70, 75 }.Select(i => (i, $"{i} W")).ToArray(), v => Set("gpuLimitW", v), boolOn).Wide(110),
                    new Drop("gpuLimitC", c.GpuLimitC, new[] { 75, 78, 80, 83, 87 }.Select(i => (i, $"{i}°C")).ToArray(), v => Set("gpuLimitC", v), boolOn).Wide(110)),
                Note(ARR_LIMIT[Math.Clamp(c.GpuLimit, 0, 2)] + strNow)));
    }

    private El ScreenCard(ControlInfo c, bool boolOn)
    {
        (int, string)[] arrHz = HzOptions(c);
        return Card(
            Head("Màn hình laptop", "60 Hz khi làm việc cho mát, 144 Hz khi chơi game", Glyph.SCREEN),
            c.ScreenHz == null ? Dim("Màn laptop đang tắt hoặc gập nắp.", 13.5) : new Seg("screenHz", c.ScreenHz, c.ScreenHzList.Select(i => (i, $"{i} Hz")).ToArray(), v => Set("screenHz", v), boolOn),
            Cols(0,
                Setting("Tự đổi Hz theo nguồn điện", "Áp khi cắm, rút sạc hoặc mở nắp", new Toggle("hzAuto", c.HzAuto, b => Set("hzAuto", b), boolOn)),
                !c.HzAuto ? null : new Pad(Rows(12, Cols(4, Dim("Cắm sạc"), new Drop("hzAc", c.HzAc, arrHz, v => Set("hzAc", v), boolOn)).Wide(140), Cols(4, Dim("Dùng pin"), new Drop("hzDc", c.HzDc, arrHz, v => Set("hzDc", v), boolOn)).Wide(140)), 0, 5),
                !c.ColorOk ? null : Setting("Kiểu màu", "Chỉ màn laptop, không đổi màn rời", new Drop("color", c.Color, ARR_COLOR, v => Set("color", v), boolOn).Wide(200)),
                c.Overdrive is not bool boolOver ? null : Setting("Overdrive", "Giảm bóng mờ khi hình chuyển động nhanh", new Toggle("overdrive", boolOver, b => Set("overdrive", b), boolOn && c.ScreenHz != null))));
    }

    // ---- Bàn phím ----

    private El KeyboardCard(ControlInfo c, bool boolOn)
    {
        var lstTime = new List<(int, string)> { (0, "Luôn sáng"), (15, "15 giây"), (30, "30 giây"), (60, "1 phút"), (300, "5 phút") };
        if (lstTime.All(t => t.Item1 != c.KeyboardTimeout)) lstTime.Add((c.KeyboardTimeout, $"{c.KeyboardTimeout} giây"));
        int intColor = Convert.ToInt32(c.KeyboardColor.TrimStart('#'), 16);
        bool boolColor = c.KeyboardEffect is 0 or 1 or 10 or MachineControl.EFFECT_MUSIC; // kiểu dùng màu anh chọn
        Check Light(string strKey, string strLabel, bool b) => new(strKey, b, strLabel, v => Set(strKey, v), boolOn);
        return Card(Head("Bàn phím", null, Glyph.KEYBOARD), new Grid(2, 24, [
            Cols(2,
                Setting("Độ sáng", null, new Seg("keyboard", c.Keyboard, [(0, "Tắt"), (1, "Thấp"), (2, "Vừa"), (3, "Sáng")], v => Set("keyboard", v), boolOn)),
                Setting("Màu", boolColor ? null : c.KeyboardEffect == MachineControl.EFFECT_MIX ? "Chọn ở Dãy màu bên dưới" : "Hiệu ứng đang chọn tự quyết định màu", new Swatch("keyboardColor", Theme.Hex(intColor), _ => { if (PickColor(intColor) is int i && i != intColor) Set("keyboardColor", i); }, boolOn && boolColor)),
                Setting("Fn Lock", c.FnLockOk ? "Bật: F1–F12 chạy trực tiếp, giữ Fn mới ra phím chức năng" : "Máy này không nhận lệnh đổi Fn Lock nên app không bật/tắt được", new Toggle("fnLock", c.FnLock, b => Set("fnLock", b), boolOn && c.FnLockOk))),
            Cols(2,
                Setting("Hiệu ứng", EffectHint(c.KeyboardEffect), new Drop("keyboardEffect", c.KeyboardEffect, MachineControl.ARR_EFFECT.Zip(MachineControl.ARR_EFFECT_NAME).ToArray(), v => Set("keyboardEffect", v), boolOn).Wide(160)),
                Setting("Tự tắt khi không gõ", null, new Drop("keyboardTimeout", c.KeyboardTimeout, lstTime.ToArray(), v => Set("keyboardTimeout", v), boolOn).Wide(130)),
                Setting("Đèn khi không dùng máy", "Lúc khởi động, ngủ và tắt máy", Rows(14, Light("kbdBoot", "Khởi động", c.KbdBoot), Light("kbdSleep", "Ngủ", c.KbdSleep), Light("kbdShutdown", "Tắt máy", c.KbdShutdown))))]) { MinCol = 400 },
            c.KeyboardEffect == MachineControl.EFFECT_MIX ? MixBlock(c.Mix, boolOn) : null);
    }

    // Hiệu ứng Tự chế: bấm vào từng màu để đổi, dời, bỏ
    private El MixBlock(LightMix m, bool boolOn)
    {
        int[] arr = m.Colors;
        int intTheme = Array.FindIndex(LightMix.ARR_THEME, t => t.Colors.SequenceEqual(arr));
        void Save(IEnumerable<int> lst) { int[] arrNew = lst.ToArray(); Send("mixColors", () => Api.Control.SetMixColors(arrNew)); }
        void Swap(int a, int b) { int[] arrNew = [.. arr]; (arrNew[a], arrNew[b]) = (arrNew[b], arrNew[a]); Save(arrNew); }
        void Open(int i, Point p)
        {
            var lst = new List<(string Label, Action Run)> { ("Đổi màu…", () => { if (PickColor(arr[i]) is int v && v != arr[i]) Save(arr.Select((n, j) => j == i ? v : n)); }) };
            if (i > 0) lst.Add(("Dời sang trái", () => Swap(i, i - 1)));
            if (i < arr.Length - 1) lst.Add(("Dời sang phải", () => Swap(i, i + 1)));
            if (arr.Length > LightMix.MIN) lst.Add(("Bỏ màu này", () => Save(arr.Where((_, j) => j != i))));
            int intPick = NativeMenu.Show(p, 0, lst.Select(x => (x.Label, false)).ToArray());
            if (intPick >= 0) lst[intPick].Run();
        }
        var lstColor = arr.Select((v, i) => (El?)new Swatch($"mix:{i}", Theme.Hex(v), p => Open(i, p), boolOn) { Tip = "Bấm để đổi, dời hoặc bỏ màu này" }).ToList();
        if (arr.Length < LightMix.MAX) lstColor.Add(new Btn("mix:add", "", () => { if (PickColor(arr[^1]) is int v) Save(arr.Append(v)); }, Kind.Outline, Glyph.ADD) { Enabled = boolOn, Tip = "Thêm màu" });
        return Cols(10, new Divider(), T("Hiệu ứng Tự chế", 14, 600), new Grid(2, 24, [
            Cols(2,
                Setting("Dạng", ARR_SHAPE_HINT[m.Shape], new Drop("mixShape", m.Shape, ARR_SHAPE, v => Set("mixShape", v), boolOn).Wide(160)),
                Setting("Tốc độ", null, new Seg("mixSpeed", m.Speed, [(0, "Chậm"), (1, "Vừa"), (2, "Nhanh")], v => Set("mixSpeed", v), boolOn))),
            Cols(2,
                Setting("Bộ màu có sẵn", null, new Drop("mixTheme", intTheme, LightMix.ARR_THEME.Select((t, i) => (i, t.Name)).ToArray(), v => Save(LightMix.ARR_THEME[v].Colors), boolOn) { Text = intTheme < 0 ? "Tự chọn" : null }.Wide(160)),
                Setting("Dãy màu", $"{arr.Length}/{LightMix.MAX} màu", new Row(6, lstColor)))]) { MinCol = 400 });
    }

    private static string? EffectHint(int intEffect) => intEffect switch
    {
        MachineControl.EFFECT_HEAT => "CPU mát xanh dương, ấm dần sang xanh lá, vàng, nóng thì đỏ",
        MachineControl.EFFECT_GPU => "Xanh lá: card đang tắt. Đỏ: card đang bật",
        MachineControl.EFFECT_BATTERY => "Xanh lá: đầy tới giới hạn sạc. Vàng: còn nửa. Đỏ: dưới 20%",
        MachineControl.EFFECT_SCREEN => "Theo màu chính trên màn hình chính",
        MachineControl.EFFECT_MUSIC => "Sáng theo tiếng phát ra loa, dùng màu anh chọn",
        MachineControl.EFFECT_MIX => "Chạy theo dãy màu của anh",
        _ => null
    };

    private int? PickColor(int intColor)
    {
        using var objDlg = new ColorDialog { Color = Theme.Hex(intColor), FullOpen = true };
        return objDlg.ShowDialog(Control.FromHandle(Handle)) == DialogResult.OK ? objDlg.Color.ToArgb() & 0xFFFFFF : null;
    }

    // ---- Tinh chỉnh từng chế độ ----

    private El TuneCard(ControlInfo c, bool boolOn) => Card(
        Head("Tinh chỉnh từng chế độ", $"Không cần đụng nếu máy đang ổn. Giới hạn W để 0 là theo mặc định của hãng, app chỉ cho đặt {c.MinWatt}–{c.MaxWatt} W"),
        Table([1.1, 1.7, 1.4, 1.3], ["Chế độ", "CPU boost", "Power mode Windows", "Giới hạn CPU"], c.Modes.Select(m => new El[]
        {
            Rows(8, T(m.Name, 14, 600), m.Mode == c.Mode ? Dim("đang dùng") : null),
            new Drop($"boost:{m.Mode}", m.Boost, ARR_BOOST, v => Set("boost", v, m.Mode), boolOn),
            new Drop($"winpower:{m.Mode}", m.WinPower, ARR_WINPOWER, v => Set("winpower", v, m.Mode), boolOn),
            WattCell(m, c, boolOn)
        }), 8));

    private El WattCell(ModeSetting m, ControlInfo c, bool boolOn)
    {
        if (!_dicWatt.TryGetValue(m.Mode, out var o)) o = (Input.Create($"watt{m.Mode}", "0", Changed, 3), -1);
        if (o.Saved != m.Watt) { _dicWatt[m.Mode] = o = (o.Box, m.Watt); o.Box.Text = m.Watt.ToString(); } // số trên máy đổi → lấy theo máy
        o.Box.ReadOnly = !boolOn;
        bool boolOk = int.TryParse(o.Box.Text, out int i) && (i == 0 || i >= c.MinWatt && i <= c.MaxWatt);
        return Rows(8, new Input(o.Box, 0, !boolOk).Wide(70), Dim("W", 13.5), boolOk && i != m.Watt ? new Btn($"watt:{m.Mode}", "Lưu", () => Set("watt", i, m.Mode), Kind.Primary, 0, true) { Enabled = boolOn } : null);
    }

    // ---- Quạt ----

    private sealed class FanSection(ControlPage objPage, Rpc<FanInfo> objData)
    {
        private const int FACTORY = 0, CUSTOM = 2;
        private static readonly (int, string)[] ARR_KIND = [(FACTORY, "Theo hãng"), (1, "Mát hơn"), (CUSTOM, "Tự chỉnh")];
        private static readonly string[] ARR_HINT =
        [
            "Quạt chạy đúng như ASUS cài sẵn. Êm nhất và ít mòn quạt nhất.", "Quạt quay sớm và luôn mạnh hơn hãng. Mát hơn nhưng ồn, hút bụi nhiều hơn.",
            "Kéo từng điểm lên hoặc xuống, xong bấm Lưu và áp dụng. Vùng xám là mức thấp nhất được phép."
        ];
        private int? _intPicked;
        private bool _boolGpu, _boolBusy;
        private (int Mode, int[] Cpu, int[] Gpu)? _objDraft;
        private string? _strError, _strOk;

        private static string Rpm(int? i) => i switch { null => "—", 0 => "đứng yên", _ => $"{Fmt.Num(i)} vòng/phút" };

        private async void Run(Func<FanInfo> fn, string strDone)
        {
            (_boolBusy, _strError, _strOk) = (true, null, null);
            objPage.Changed();
            FanInfo? f = null;
            _strError = await TryRun(() => { f = fn(); });
            _boolBusy = false;
            if (f == null) { objPage.Changed(); return; }
            (_objDraft, _strOk) = (null, strDone);
            objData.Override(f);
        }

        public El Build(bool boolCan)
        {
            if (objData.Data is not { } f) return objData.Error is string s ? Notice(Level.Critical, s) : Card(Head("Quạt", "Đang tải…", Glyph.FAN), new Space(260));
            int intMode = _objDraft?.Mode ?? _intPicked ?? f.Mode;
            FanMode? m = f.Modes.Find(x => x.Mode == intMode);
            bool boolOn = boolCan && f.CanControl && !_boolBusy;
            var arr = new List<El?>
            {
                Head("Quạt", $"CPU {f.CpuC?.ToString() ?? "—"}°C · quạt CPU {Rpm(f.CpuRpm)} · quạt GPU {Rpm(f.GpuRpm)}", Glyph.FAN),
                f.CanControl && !f.Guarded ? Notice(Level.Warning, "Phần chạy nền (icon khay) đang tắt nên quạt tạm chạy theo hãng. Mở lại phần chạy nền thì app tự áp dụng kiểu quạt anh đã chọn.") : null,
                !f.Locked ? null : Notice(Level.Critical, Between(new Txt("Có lúc máy nóng mà quạt không quay, app đã tự về quạt của hãng. Khi còn khoá thì giới hạn W cũng tạm không áp dụng.", 13.5) { Wrap = true },
                    new Btn("fan:unlock", "Cho chỉnh lại", () => Run(() => objPage.Api.Control.UnlockFan(), "Đã mở khoá. Quạt vẫn đang theo hãng."), Kind.Outline, 0, true) { Enabled = boolOn }))
            };
            if (!f.Supported || m == null) { arr.Add(Dim("Không đọc được đường quạt trong BIOS nên app không cho chỉnh.", 13.5)); return Card(arr.ToArray()); }

            string strWhen = intMode == f.Mode ? "Đã áp dụng." : $"Đã lưu, sẽ dùng khi chuyển sang {m.Name}.";
            int intKind = _objDraft != null ? CUSTOM : m.Kind;
            FanLine objLine = _boolGpu ? m.Gpu : m.Cpu;
            int[] arrDuty = _objDraft is { } d ? _boolGpu ? d.Gpu : d.Cpu : intKind == CUSTOM ? objLine.Custom : intKind == FACTORY ? objLine.Factory : objLine.Cooler;

            void PickKind(int v)
            {
                (_strOk, _strError) = (null, null);
                if (v == CUSTOM) { _objDraft = (intMode, m.Cpu.Custom, m.Gpu.Custom); objPage.Changed(); }
                else if (_objDraft != null && v == m.Kind) { _objDraft = null; objPage.Changed(); }
                else Run(() => objPage.Api.Control.SetFanKind(intMode, v), strWhen);
            }
            // Kéo 1 điểm thì các điểm kế bên đi theo: nóng hơn không bao giờ chậm hơn
            void Move(int i, double dblValue)
            {
                int v = Math.Min(100, Math.Max(objLine.Min[i], (int)Math.Round(dblValue)));
                int[] arrNew = arrDuty.Select((n, j) => j == i ? v : j < i ? Math.Min(n, v) : Math.Max(n, v)).ToArray();
                (int Mode, int[] Cpu, int[] Gpu) o = _objDraft ?? (intMode, m.Cpu.Custom, m.Gpu.Custom);
                _objDraft = _boolGpu ? (o.Mode, o.Cpu, arrNew) : (o.Mode, arrNew, o.Gpu);
                _strOk = null;
                objPage.Changed();
            }

            arr.Add(Wrap(12,
                new Seg("fanMode", intMode, f.Modes.Select(x => (x.Mode, x.Mode == f.Mode ? x.Name + " (đang dùng)" : x.Name)).ToArray(), v => { (_intPicked, _strOk, _strError) = (v, null, null); objPage.Changed(); }, !_boolBusy && _objDraft == null),
                new Seg("fanKind", intKind, ARR_KIND, PickKind, boolOn && !f.Locked)));
            arr.Add(Note(ARR_HINT[intKind]));
            arr.Add(Wrap(20, new Seg("fanView", _boolGpu ? 1 : 0, [(0, "Quạt CPU"), (1, "Quạt GPU")], v => { _boolGpu = v == 1; objPage.Changed(); }),
                new Legend(Theme.BLUE, false), Dim(ARR_KIND[intKind].Item2), intKind == FACTORY ? null : new Legend(Theme.DIM, true), intKind == FACTORY ? null : Dim("Theo hãng")));
            arr.Add(new FanChart(f.Temps, arrDuty, intKind == FACTORY ? null : objLine.Factory, intKind == CUSTOM ? objLine.Min : null, _boolGpu ? f.GpuC : f.CpuC, _boolGpu ? "GPU" : "CPU", intKind == CUSTOM && boolOn && !f.Locked ? Move : null));
            if (_objDraft is { } objDraft)
                arr.Add(Wrap(8,
                    new Btn("fan:save", _boolBusy ? "Đang gửi…" : "Lưu và áp dụng", () => Run(() => objPage.Api.Control.SaveFan(objDraft.Mode, objDraft.Cpu, objDraft.Gpu), strWhen), Kind.Primary) { Enabled = boolOn },
                    new Btn("fan:reset", "Lấy lại số của hãng", () => { _objDraft = (intMode, m.Cpu.Factory, m.Gpu.Factory); objPage.Changed(); }) { Enabled = !_boolBusy },
                    new Btn("fan:drop", "Bỏ thay đổi", () => { (_objDraft, _strError) = (null, null); objPage.Changed(); }, Kind.Ghost) { Enabled = !_boolBusy },
                    Dim("Chưa gửi xuống máy, lưu chung cho cả 2 quạt.")));
            else if (_boolBusy) arr.Add(Busy("Đang gửi…"));
            if (_strError != null) arr.Add(Notice(Level.Critical, _strError));
            if (_strOk != null) arr.Add(Notice(Level.Good, _strOk));
            return Card(arr.ToArray());
        }

        private sealed class Legend(Color c, bool boolDash) : El
        {
            public override int Natural(int intMax) => Theme.S(18);
            public override void Layout(int w) { W = w; H = Theme.S(16); }
            public override void Paint(Painter p) => p.Line(Box.X, Box.Y + H / 2, Box.Right, Box.Y + H / 2, c, Theme.S(2), boolDash);
        }
    }
}
