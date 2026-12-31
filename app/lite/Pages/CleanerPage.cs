// Trang Dọn rác: anh tick mục nào mới xoá mục đó. Author: Nguyễn Trung Hiếu
using LaptopCare.Lite.Ui;
using LaptopCare.Services;
using static LaptopCare.Lite.Ui.Fmt;
using static LaptopCare.Lite.Ui.Kit;

namespace LaptopCare.Lite.Pages;

internal sealed class CleanerPage : Page
{
    private readonly Rpc<List<CleanItem>> _objData;
    private readonly HashSet<string> _setPicked = [];
    private bool _boolConfirm, _boolBusy;
    private string? _strError;
    private List<CleanResult>? _lstResult;

    public CleanerPage(Api objApi, Canvas objCanvas) : base(objApi, objCanvas) => _objData = Every(0, () => Api.Cleaner.Scan());

    private static bool CanClean(CleanItem i) => i.Blocked == null && i.Files > 0;

    public override El Build()
    {
        if (_objData.Data is not { } lst) return _objData.Error is string s ? Error(s) : Loading("Dọn rác");
        CleanItem[] arrChosen = lst.Where(i => _setPicked.Contains(i.Id) && CanClean(i)).ToArray();
        double dblBytes = arrChosen.Sum(i => (double)i.Bytes);

        return Cols(20,
            PageHead("Dọn rác", "Anh tick mục nào app mới xoá mục đó. Không đụng tới code, tài liệu, mật khẩu hay package đã cài", Rows(8,
                new Btn("suggest", "Chọn mục nên dọn", () => { _setPicked.Clear(); _setPicked.UnionWith(lst.Where(i => i.Suggested && CanClean(i)).Select(i => i.Id)); _boolConfirm = false; Changed(); }) { Enabled = !_boolBusy },
                new Btn("scan", _objData.Loading ? "Đang quét…" : "Quét lại", () => _objData.Refresh(), Kind.Outline, Glyph.REFRESH) { Enabled = !_objData.Loading && !_boolBusy })),
            _strError != null ? Notice(Level.Critical, _strError) : null,
            _lstResult is { } lstDone ? Notice(Level.Good, new Col(2, [T($"Đã dọn {Bytes(lstDone.Sum(r => (double)r.FreedBytes))}", 14, 600),
                .. lstDone.Select(r => Note($"{r.Name}: {Bytes(r.FreedBytes)}, {Num(r.DeletedFiles)} file{(r.SkippedFiles > 0 ? $", bỏ qua {Num(r.SkippedFiles)} file đang mở" : "")}"))])) : null,
            Card(Head("Cache và file tạm", $"Tổng {Bytes(lst.Sum(i => (double)i.Bytes))} · 1–2 tháng dọn 1 lần là đủ, dọn mỗi ngày chỉ làm máy phải tải lại", Glyph.BROOM),
                new Col(0, lst.SelectMany((i, n) => new El?[] { n > 0 ? new Divider() : null, ItemRow(i) }))),
            new Row(12, [
                new Space().Flex(),
                Dim(arrChosen.Length == 0 ? "Chưa chọn mục nào" : $"Đã chọn {arrChosen.Length} mục, {Bytes(dblBytes)}", 13.5),
                .. _boolConfirm
                    ? new El[] { T("Xoá hẳn, không khôi phục được. Anh chắc chưa?", 13.5), new Btn("no", "Thôi", () => { _boolConfirm = false; Changed(); }) { Enabled = !_boolBusy },
                        new Btn("yes", _boolBusy ? "Đang xoá…" : $"Xoá {Bytes(dblBytes)}", () => Clean(arrChosen), Kind.Danger) { Enabled = !_boolBusy && arrChosen.Length > 0 } }
                    : [new Btn("clean", "Dọn mục đã chọn", () => { _boolConfirm = true; Changed(); }, Kind.Primary) { Enabled = arrChosen.Length > 0 && !_boolBusy }]]));
    }

    private El ItemRow(CleanItem i)
    {
        bool boolOn = CanClean(i) && !_boolBusy;
        Color? c = boolOn ? null : Theme.DIM;
        return new Pad(Rows(12, new Check(null, boolOn && _setPicked.Contains(i.Id), "", null, boolOn),
            Cols(2, Rows(8, T(i.Name, 14, 600, c), i.Suggested ? new Badge("nên dọn", Theme.DIM) : null), Note(i.Blocked ?? i.Note)).Flex(),
            Cols(1, Right(i.Files == 0 ? "Trống" : Bytes(i.Bytes), c, 14, 600), i.Files > 0 ? Right(Num(i.Files) + " file", Theme.DIM, 12) : null).Wide(110)), 8, 9)
        {
            Id = "item:" + i.Id, HoverFill = true, Radius = 8, Enabled = boolOn,
            Click = () => { _boolConfirm = false; if (!_setPicked.Remove(i.Id)) _setPicked.Add(i.Id); Changed(); }
        };
    }

    private async void Clean(CleanItem[] arr)
    {
        (_boolBusy, _strError, _lstResult) = (true, null, null);
        Changed();
        List<CleanResult>? lst = null;
        _strError = await TryRun(() => { lst = Api.Cleaner.Clean(arr.Select(i => i.Id).ToList()); });
        if (lst != null) { _lstResult = lst; _setPicked.Clear(); }
        _boolBusy = _boolConfirm = false;
        _objData.Refresh();
        Changed();
    }

    public override void Hide() { base.Hide(); if (!_boolBusy) (_boolConfirm, _lstResult) = (false, null); }
}
