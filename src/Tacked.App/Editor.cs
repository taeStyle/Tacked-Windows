// 3단계 표시(맥 Editor.swift). 찍은 그림 위에 사각형·화살표·글자·모자이크·번호·형광펜을 올린다.
// 표시 좌표는 찍은 그림의 픽셀이다. 화면에 그릴 때는 1/배율로 줄여 그리고, 결과 그림은 같은 함수로 원래 크기에 그린다.
using System;
using System.Collections.Generic;
using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Tacked.Core;
using Bitmap = System.Drawing.Bitmap;
using PixelFormat = System.Drawing.Imaging.PixelFormat;

namespace Tacked.App;

/// 표시 하나. 점들은 그림 픽셀 좌표.
sealed class Mark
{
    public Tool Tool;
    public Rgb Color;
    public List<Point> Points = [];
    public string Text = "";
    public int Number;
}

sealed class Editor : IDisposable
{
    public readonly Bitmap Image;           // 찍은 그림(24bpp)
    public readonly BitmapSource Source;    // 같은 그림의 WPF 판
    public readonly double Scale;           // 그림 픽셀 / WPF 단위(그 화면 배율)
    readonly BitmapSource mosaic;
    public readonly List<Mark> Marks = [];
    public Mark? Drawing;
    public Tool Tool = Tool.Rect;
    public int ColorIndex;
    public Rgb Color => EditMath.Colors[ColorIndex];
    public int NextNumber => Marks.FindAll(m => m.Tool == Tool.Number).Count + 1;

    public Editor(Bitmap image, double scale)
    {
        Image = image;
        Scale = scale;
        Source = ToSource(image);
        mosaic = Pixelated(image, EditMath.MosaicBlock(scale));
    }

    public static BitmapSource ToSource(Bitmap b)
    {
        var data = b.LockBits(new System.Drawing.Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var src = BitmapSource.Create(b.Width, b.Height, 96, 96, PixelFormats.Bgra32, null, data.Scan0, data.Stride * b.Height, data.Stride);
            src.Freeze();
            return src;
        }
        finally { b.UnlockBits(data); }
    }

    static BitmapSource Pixelated(Bitmap b, int block)
    {
        var data = b.LockBits(new System.Drawing.Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        byte[] px;
        int stride = data.Stride;
        try
        {
            px = new byte[stride * b.Height];
            Marshal.Copy(data.Scan0, px, 0, px.Length);
        }
        finally { b.UnlockBits(data); }
        EditMath.Pixelate(px, b.Width, b.Height, stride, block);
        var src = BitmapSource.Create(b.Width, b.Height, 96, 96, PixelFormats.Bgra32, null, px, stride);
        src.Freeze();
        return src;
    }

    public void Undo()
    {
        if (Marks.Count > 0) Marks.RemoveAt(Marks.Count - 1);
    }

    /// 표시를 모두 올린 결과 그림(원래 크기).
    public Bitmap Render()
    {
        if (Marks.Count == 0) return (Bitmap)Image.Clone();
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawImage(Source, new Rect(0, 0, Image.Width, Image.Height));
            foreach (var m in Marks) DrawMark(dc, m, Scale, mosaic, Image.Width, Image.Height);
        }
        var rtb = new RenderTargetBitmap(Image.Width, Image.Height, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(visual);
        var outBmp = new Bitmap(Image.Width, Image.Height, PixelFormat.Format32bppArgb);
        var data = outBmp.LockBits(new System.Drawing.Rectangle(0, 0, outBmp.Width, outBmp.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try { rtb.CopyPixels(Int32Rect.Empty, data.Scan0, data.Stride * data.Height, data.Stride); }
        finally { outBmp.UnlockBits(data); }
        // 불투명 그림이라 24bpp 로 바꿔 JPEG·클립보드에서 알파가 끼지 않게 한다
        var rgb = outBmp.Clone(new System.Drawing.Rectangle(0, 0, outBmp.Width, outBmp.Height), PixelFormat.Format24bppRgb);
        outBmp.Dispose();
        return rgb;
    }

    /// 화면에 그린다: origin 은 그림의 왼쪽 위(WPF 단위), 그림 픽셀을 1/Scale 로 줄인다.
    public void DrawOnScreen(DrawingContext dc, Point origin)
    {
        dc.PushTransform(new MatrixTransform(1 / Scale, 0, 0, 1 / Scale, origin.X, origin.Y));
        dc.DrawImage(Source, new Rect(0, 0, Image.Width, Image.Height));
        foreach (var m in Marks) DrawMark(dc, m, Scale, mosaic, Image.Width, Image.Height);
        if (Drawing != null) DrawMark(dc, Drawing, Scale, mosaic, Image.Width, Image.Height);
        dc.Pop();
    }

    static Brush Solid(Rgb c, double a = 1)
    {
        var b = new SolidColorBrush(System.Windows.Media.Color.FromArgb((byte)Math.Round(a * 255), c.R8, c.G8, c.B8));
        b.Freeze();
        return b;
    }

    static readonly Typeface Bold = new(new FontFamily("Segoe UI, Malgun Gothic"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);

    /// 표시 하나를 그림 픽셀 좌표로 그린다. s 는 점→픽셀 배율.
    public static void DrawMark(DrawingContext dc, Mark m, double s, BitmapSource? mosaic, int w, int h)
    {
        if (m.Points.Count == 0) return;
        var a = m.Points[0];
        var b = m.Points[^1];
        var box = new Rect(a, b);
        switch (m.Tool)
        {
            case Tool.Rect:
            {
                var pen = new Pen(Solid(m.Color), EditMath.RectLine * s) { LineJoin = PenLineJoin.Round };
                dc.DrawRoundedRectangle(null, pen, box, EditMath.RectRadius * s, EditMath.RectRadius * s);
                break;
            }
            case Tool.Arrow:
            {
                if (EditMath.Arrow(a.X, a.Y, b.X, b.Y, s) is not { } ar) break;
                var brush = Solid(m.Color);
                var pen = new Pen(brush, EditMath.ArrowLine * s) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                dc.DrawLine(pen, a, new Point(ar.EndX, ar.EndY));
                var head = new StreamGeometry();
                using (var g = head.Open())
                {
                    g.BeginFigure(b, true, true);
                    g.LineTo(new Point(ar.LeftX, ar.LeftY), true, false);
                    g.LineTo(new Point(ar.RightX, ar.RightY), true, false);
                }
                head.Freeze();
                dc.DrawGeometry(brush, new Pen(brush, 1 * s) { LineJoin = PenLineJoin.Round }, head);
                break;
            }
            case Tool.Text:
            {
                if (m.Text.Length == 0) break;
                var light = EditMath.LightShadow(m.Color);
                var ft = Text(m.Text, EditMath.TextSize * s, Solid(m.Color));
                // 그림자(맥: 흐림 2, 알파 .45): 반대색 글자를 둘레 여러 자리에 옅게 깔아 흐린 그림자처럼 보이게 한다
                var shade = light ? new Rgb(1, 1, 1) : new Rgb(0, 0, 0);
                var shadow = Text(m.Text, EditMath.TextSize * s, Solid(shade, EditMath.TextShadowAlpha / 3));
                double d = EditMath.TextShadowBlur * s * 0.6;
                for (int i = 0; i < 8; i++)
                {
                    double ang = i * Math.PI / 4;
                    dc.DrawText(shadow, new Point(a.X + Math.Cos(ang) * d, a.Y + 1 * s + Math.Sin(ang) * d));
                }
                dc.DrawText(ft, a);
                break;
            }
            case Tool.Mosaic:
            {
                if (mosaic == null) break;
                var clip = Rect.Intersect(box, new Rect(0, 0, w, h));
                if (clip.IsEmpty) break;
                dc.PushClip(new RectangleGeometry(clip));
                dc.DrawImage(mosaic, new Rect(0, 0, w, h));
                dc.Pop();
                break;
            }
            case Tool.Number:
            {
                double r = EditMath.NumberSize / 2 * s;
                dc.DrawEllipse(Solid(m.Color), new Pen(Brushes.White, EditMath.NumberRing * s), a, r, r);
                var ft = Text(m.Number.ToString(CultureInfo.InvariantCulture), EditMath.NumberText * s,
                    EditMath.DarkNumber(m.Color) ? Brushes.Black : Brushes.White);
                dc.DrawText(ft, new Point(a.X - ft.Width / 2, a.Y - ft.Height / 2));
                break;
            }
            case Tool.Highlight:
            {
                var pen = new Pen(Solid(m.Color, EditMath.HighlightAlpha), EditMath.HighlightLine * s)
                { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
                var geo = new StreamGeometry();
                using (var g = geo.Open())
                {
                    g.BeginFigure(a, false, false);
                    if (m.Points.Count == 1) g.LineTo(a, true, true);
                    for (int i = 1; i < m.Points.Count; i++) g.LineTo(m.Points[i], true, true);
                }
                geo.Freeze();
                dc.DrawGeometry(null, pen, geo);
                break;
            }
        }
    }

    public static FormattedText Text(string s, double size, Brush brush) =>
        new(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Bold, size, brush, 1.0);

    public void Dispose() => Image.Dispose();
}
