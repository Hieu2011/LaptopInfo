// Biểu đồ đường / cột và đường quạt kéo được. Author: Nguyễn Trung Hiếu
using static LaptopCare.Lite.Ui.Theme;

namespace LaptopCare.Lite.Ui;

/// <summary>Điểm đang rê chuột; trang giữ lại qua các lần dựng.</summary>
internal sealed class HoverState { public int Index = -1; }

internal sealed record Series(string Name, Color Color, double?[] Values, bool Area = false);

internal sealed class Chart(string strId, HoverState objState, string[] arrLabel, Series[] arrSeries, Func<double, string> fnFormat) : El
{
    public double Min;
    public double? Max;
    public double[]? Ticks;
    public Func<double, string>? FormatY;
    public (double Value, Color Color)[] Refs = [];
    public Action<int>? Pick;
    public string[]? Titles;
    public bool Bars, Dots, Connect;
    public int Height = 208, AxisWidth = 46;
    private double _dblMax;
    private double[] _arrTick = [];
    private Rectangle _objPlot;

    private int Count => arrLabel.Length;
    private bool HasLegend => arrSeries.Length > 1;

    public override int Natural(int intMax) => intMax;

    public override void Layout(int w)
    {
        (W, H) = (w, S(Height));
        if (Ticks != null) (_arrTick, _dblMax) = (Ticks, Max ?? Ticks[^1]);
        else
        {
            double dblTop = 0;
            for (int i = 0; i < Count; i++) dblTop = Math.Max(dblTop, Bars ? arrSeries.Sum(s => s.Values[i] ?? 0) : arrSeries.Max(s => s.Values[i] ?? 0));
            double dblStep = NiceStep(Math.Max(dblTop, 1) / 4);
            _dblMax = Math.Max(1, Math.Ceiling(Math.Max(dblTop, 1) / dblStep)) * dblStep;
            _arrTick = Enumerable.Range(0, (int)Math.Round(_dblMax / dblStep) + 1).Select(i => i * dblStep).ToArray();
        }
    }

    private static double NiceStep(double d)
    {
        double dblPow = Math.Pow(10, Math.Floor(Math.Log10(d))), f = d / dblPow;
        return (f <= 1 ? 1 : f <= 2 ? 2 : f <= 2.5 ? 2.5 : f <= 5 ? 5 : 10) * dblPow;
    }

    public override void Place(int x, int y, Scene s)
    {
        base.Place(x, y, s);
        _objPlot = Rectangle.FromLTRB(x + S(AxisWidth), y + S(8), Box.Right - S(14), Box.Bottom - S(HasLegend ? 48 : 24));
        if (Count == 0) return;
        s.Add(new Hit
        {
            Id = strId, Box = Box, Cursor = Pick == null ? Cursors.Default : Cursors.Hand,
            Move = p => objState.Index = IndexAt(p.X + Box.X), Leave = () => objState.Index = -1,
            Click = Pick == null ? null : p => Pick(IndexAt(p.X + Box.X))
        });
    }

    private int IndexAt(int x) => Math.Clamp(Bars ? (int)((x - _objPlot.X) * (double)Count / _objPlot.Width) : (int)Math.Round((x - _objPlot.X) * (double)(Count - 1) / _objPlot.Width), 0, Count - 1);
    private double Xi(int i) => Bars ? _objPlot.X + (i + .5) * _objPlot.Width / Count : Count < 2 ? _objPlot.X : _objPlot.X + (double)i * _objPlot.Width / (Count - 1);
    private double Yv(double v) => _objPlot.Bottom - (Math.Clamp(v, Min, _dblMax) - Min) / (_dblMax - Min) * _objPlot.Height;

    public override void Paint(Painter p)
    {
        foreach (double d in _arrTick)
        {
            double y = Yv(d);
            p.Line(_objPlot.X, y, _objPlot.Right, y, BORDER);
            p.Text(FormatY?.Invoke(d) ?? fnFormat(d), new Rectangle(Box.X, (int)y - S(8), S(AxisWidth - 8), S(16)), 12, 400, DIM, Align.Right);
        }
        PaintLabels(p);
        foreach ((double d, Color c) in Refs) if (d >= Min && d <= _dblMax) p.Line(_objPlot.X, Yv(d), _objPlot.Right, Yv(d), c, 1.3f, true);
        if (Bars) PaintBars(p);
        else foreach (Series s in arrSeries) PaintLine(p, s);
        if (HasLegend) PaintLegend(p);
        if (objState.Index >= 0 && objState.Index < Count) PaintHover(p, objState.Index);
    }

    private void PaintLabels(Painter p)
    {
        if (Count == 0) return;
        int intW = arrLabel.Max(s => Measure(s, 12, 400).Width), intLast = int.MinValue;
        for (int i = 0; i < Count; i++)
        {
            int x = (int)Xi(i) - intW / 2;
            if (x < intLast + S(26) && intLast != int.MinValue || x + intW > Box.Right) continue;
            p.Text(arrLabel[i], new Rectangle(x, _objPlot.Bottom + S(6), intW + 2, S(16)), 12, 400, DIM, Align.Center);
            intLast = x + intW;
        }
    }

    private void PaintLine(Painter p, Series s)
    {
        var lst = new List<PointF>();
        using var objPen = new Pen(s.Color, S(2)) { LineJoin = System.Drawing.Drawing2D.LineJoin.Round };
        for (int i = 0; i <= Count; i++)
        {
            if (i < Count && s.Values[i] is double v) { lst.Add(p.At(Xi(i), Yv(v))); continue; }
            if (i < Count && Connect) continue;
            if (lst.Count > 1)
            {
                if (s.Area)
                {
                    using var objBrush = new SolidBrush(Alpha(s.Color, .13));
                    float y = p.At(0, _objPlot.Bottom).Y;
                    p.G.FillPolygon(objBrush, [.. lst, new PointF(lst[^1].X, y), new PointF(lst[0].X, y)]);
                }
                p.G.DrawLines(objPen, lst.ToArray());
            }
            else if (lst.Count == 1) Dot(p, lst[0], s.Color, 2); // mốc lẻ giữa 2 khoảng trống
            lst.Clear();
        }
        if (Dots) for (int i = 0; i < Count; i++) if (s.Values[i] is double v) Dot(p, p.At(Xi(i), Yv(v)), s.Color, 4);
    }

    private static void Dot(Painter p, PointF o, Color c, double dblRadius)
    {
        float r = S(dblRadius);
        using var objBrush = new SolidBrush(c);
        p.G.FillEllipse(objBrush, o.X - r, o.Y - r, r * 2, r * 2);
    }

    private void PaintBars(Painter p)
    {
        int w = Math.Max(2, Math.Min(S(36), (int)(_objPlot.Width / (double)Count * .72)));
        for (int i = 0; i < Count; i++)
        {
            double dblSum = 0;
            for (int k = 0; k < arrSeries.Length; k++)
            {
                if (arrSeries[k].Values[i] is not > 0) continue;
                int intBottom = (int)Yv(dblSum) - (dblSum > 0 ? S(2) : 0);
                dblSum += arrSeries[k].Values[i]!.Value;
                var r = Rectangle.FromLTRB((int)Xi(i) - w / 2, (int)Yv(dblSum), (int)Xi(i) + w - w / 2, intBottom);
                if (r.Height <= 0) continue;
                bool boolTop = arrSeries.Skip(k + 1).All(s => s.Values[i] is not > 0);
                p.Fill(r, boolTop ? S(3) : 0, arrSeries[k].Color);
                if (boolTop && r.Height > S(3)) p.Fill(Rectangle.FromLTRB(r.Left, r.Bottom - S(3), r.Right, r.Bottom), 0, arrSeries[k].Color); // chân cột vuông
            }
        }
    }

    private void PaintLegend(Painter p)
    {
        int intW = arrSeries.Sum(s => S(30) + Measure(s.Name, 12, 400).Width) - S(16), x = Box.X + (W - intW) / 2, y = Box.Bottom - S(18);
        foreach (Series s in arrSeries)
        {
            int t = Measure(s.Name, 12, 400).Width;
            p.Fill(new Rectangle(x, y + S(4), S(8), S(8)), S(2), s.Color);
            p.Text(s.Name, new Rectangle(x + S(14), y, t + 2, S(16)), 12, 400, DIM);
            x += S(30) + t;
        }
    }

    private void PaintHover(Painter p, int i)
    {
        (string Name, string Text, Color Color)[] arr = arrSeries.Where(s => s.Values[i] != null).Select(s => (s.Name, fnFormat(s.Values[i]!.Value), s.Color)).ToArray();
        if (!Bars)
        {
            p.Line(Xi(i), _objPlot.Top, Xi(i), _objPlot.Bottom, Color.FromArgb(70, 255, 255, 255));
            foreach (Series s in arrSeries) if (s.Values[i] is double v) { Dot(p, p.At(Xi(i), Yv(v)), CARD, 6); Dot(p, p.At(Xi(i), Yv(v)), s.Color, 4); }
        }
        else p.Fill(new Rectangle(_objPlot.X + (int)((double)i * _objPlot.Width / Count), _objPlot.Y, _objPlot.Width / Count, _objPlot.Height), 0, Color.FromArgb(16, 255, 255, 255));
        string strTitle = Titles?[i] ?? arrLabel[i];
        p.Top(() =>
        {
            int intName = arr.Length == 0 ? 0 : arr.Max(a => Measure(a.Name, 12, 400).Width + S(38) + Measure(a.Text, 12, 600).Width);
            int w = Math.Max(intName, Measure(arr.Length == 0 ? "Không có số liệu" : strTitle, 12, 600).Width) + S(22), h = S(30) + Math.Max(1, arr.Length) * S(18);
            int x = (int)Xi(i) + S(12);
            if (x + w > Box.Right) x = (int)Xi(i) - S(12) - w;
            var r = new Rectangle(Math.Max(Box.X, x), _objPlot.Top + S(4), w, h);
            p.Fill(r, S(8), Hex(0x1F1F1F));
            p.Stroke(r, S(8), INPUT);
            p.Text(strTitle, new Rectangle(r.X + S(10), r.Y + S(6), w - S(14), S(16)), 12, 600, TEXT);
            int y = r.Y + S(25);
            if (arr.Length == 0) p.Text("Không có số liệu", new Rectangle(r.X + S(10), y, w - S(14), S(16)), 12, 400, DIM);
            foreach ((string strName, string strText, Color c) in arr)
            {
                p.Fill(new Rectangle(r.X + S(10), y + S(4), S(8), S(8)), S(2), c);
                p.Text(strName, new Rectangle(r.X + S(24), y, w - S(30), S(16)), 12, 400, DIM);
                p.Text(strText, new Rectangle(r.X + S(10), y, w - S(20), S(16)), 12, 600, TEXT, Align.Right);
                y += S(18);
            }
        });
    }
}

/// <summary>Đường quạt theo nhiệt độ; có Changed thì kéo được từng điểm (chuột hoặc phím mũi tên).</summary>
internal sealed class FanChart(int[] arrTemp, int[] arrDuty, int[]? arrFactory, int[]? arrMin, int? intNow, string strNow, Action<int, double>? fnMove) : El
{
    private const int T_MIN = 35, T_MAX = 100;
    private Rectangle _objPlot;

    public override int Natural(int intMax) => intMax;
    public override void Layout(int w) { W = Math.Min(w, S(900)); H = S(280); }
    private double Xc(double c) => _objPlot.X + (c - T_MIN) / (T_MAX - T_MIN) * _objPlot.Width;
    private double Yd(double d) => _objPlot.Bottom - d / 100 * _objPlot.Height;

    public override void Place(int x, int y, Scene s)
    {
        base.Place(x, y, s);
        _objPlot = Rectangle.FromLTRB(x + S(46), y + S(36), Box.Right - S(20), Box.Bottom - S(28));
        if (fnMove == null) return;
        for (int n = 0; n < arrTemp.Length; n++)
        {
            int i = n, r = S(18);
            var objBox = new Rectangle((int)Xc(arrTemp[i]) - r, (int)Yd(arrDuty[i]) - r, 2 * r, 2 * r);
            s.Add(new Hit
            {
                Id = $"fan:{i}", Box = objBox, Cursor = Cursors.SizeNS,
                Drag = p => fnMove(i, (_objPlot.Bottom - (objBox.Y + p.Y)) * 100.0 / _objPlot.Height),
                Key = k =>
                {
                    int intStep = k switch { Keys.Up or Keys.Right => 1, Keys.Down or Keys.Left => -1, Keys.PageUp => 10, Keys.PageDown => -10, _ => 0 };
                    if (intStep != 0) fnMove(i, arrDuty[i] + intStep);
                    return intStep != 0;
                }
            });
        }
    }

    public override void Paint(Painter p)
    {
        PointF[] Points(int[] a) => a.Select((d, i) => p.At(Xc(arrTemp[i]), Yd(d))).ToArray();
        for (int d = 0; d <= 100; d += 25)
        {
            p.Line(_objPlot.X, Yd(d), _objPlot.Right, Yd(d), BORDER);
            p.Text($"{d}%", new Rectangle(Box.X, (int)Yd(d) - S(8), S(38), S(16)), 12, 400, DIM, Align.Right);
        }
        foreach (int c in arrTemp) p.Text($"{c}°", new Rectangle((int)Xc(c) - S(20), _objPlot.Bottom + S(8), S(40), S(16)), 12, 400, DIM, Align.Center);
        if (arrMin != null)
        {
            using var objBrush = new SolidBrush(Alpha(DIM, .15));
            p.G.FillPolygon(objBrush, [p.At(Xc(arrTemp[0]), Yd(0)), .. Points(arrMin), p.At(Xc(arrTemp[^1]), Yd(0))]);
        }
        if (intNow is >= T_MIN and <= T_MAX)
        {
            p.Line(Xc(intNow.Value), Box.Y + S(18), Xc(intNow.Value), _objPlot.Bottom, ORANGE, 1.6f);
            p.Text($"{strNow} {intNow}°C", new Rectangle((int)Xc(intNow.Value) - S(50), Box.Y, S(100), S(16)), 12, 500, TEXT, Align.Center);
        }
        if (arrFactory != null)
        {
            using var objDash = new Pen(DIM, S(2)) { DashStyle = System.Drawing.Drawing2D.DashStyle.Custom, DashPattern = [2.5f, 2.5f] };
            p.G.DrawLines(objDash, Points(arrFactory));
        }
        using var objPen = new Pen(BLUE, S(2)) { LineJoin = System.Drawing.Drawing2D.LineJoin.Round };
        p.G.DrawLines(objPen, Points(arrDuty));
        for (int i = 0; i < arrDuty.Length; i++)
        {
            string strId = $"fan:{i}";
            int r = S(fnMove == null ? 4 : p.IsHot(strId) ? 8 : 7);
            var o = new Rectangle((int)Xc(arrTemp[i]) - r, (int)Yd(arrDuty[i]) - r, 2 * r, 2 * r);
            p.Fill(o, r, BLUE);
            p.Stroke(o, r, p.IsFocus(strId) ? TEXT : CARD, S(2));
            p.Text($"{arrDuty[i]}%", new Rectangle(o.X + r - S(24), o.Y - S(20), S(48), S(16)), 12, 600, TEXT, Align.Center);
        }
    }
}
