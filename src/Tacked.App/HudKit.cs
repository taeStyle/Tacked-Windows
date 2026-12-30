// 어두운 HUD 툴바 조각(맥 Editor.swift 의 툴바 모양): 판, 단추, 색 점, 구분선, 아이콘.
using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Tacked.Core;

namespace Tacked.App;

static class HudKit
{
    public static readonly Brush Back = Frozen(Color.FromArgb(0xEB, 0x1E, 0x1E, 0x20));
    public static readonly Brush Hover = Frozen(Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF));
    public static readonly Brush Selected = Frozen(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF));   // 흰색 .22
    public static readonly Brush Fore = Brushes.White;
    public static readonly Brush Orange = Frozen(Color.FromRgb(0xFF, 0x9E, 0x40));              // (1,.62,.25)
    public static readonly Brush Blue = Frozen(Color.FromRgb(0x00, 0x7A, 0xFF));
    public static readonly Brush Red = Frozen(Color.FromRgb(0xFF, 0x3B, 0x30));
    public static readonly Brush StopRed = Frozen(Color.FromRgb(0xFF, 0x4D, 0x45));            // (1,.3,.27)
    public static readonly Brush Yellow = Frozen(Color.FromRgb(0xFF, 0xCC, 0x00));
    public static readonly FontFamily Font = new("Segoe UI, Malgun Gothic");

    public static SolidColorBrush Frozen(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    public static Brush Of(Rgb c) => Frozen(Color.FromRgb(c.R8, c.G8, c.B8));

    /// 툴바 판: 모서리 9, 여백 4/6.
    public static Border Panel(UIElement child) => new()
    {
        Background = Back,
        CornerRadius = new CornerRadius(9),
        Padding = new Thickness(6, 4, 6, 4),
        Child = child,
        BorderBrush = Frozen(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)),
        BorderThickness = new Thickness(0.5),
        SnapsToDevicePixels = true,
    };

    public static StackPanel Row() => new() { Orientation = Orientation.Horizontal };

    /// 구분선: 너비 9, 높이 18.
    public static FrameworkElement Divider() => new Border
    {
        Width = 9, Height = 18, VerticalAlignment = VerticalAlignment.Center,
        Child = new Border { Width = 1, Background = Frozen(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)), HorizontalAlignment = HorizontalAlignment.Center },
    };

    public static TextBlock Label(string s, double size = 12.5) => new()
    {
        Text = s, Foreground = Fore, FontFamily = Font, FontSize = size, VerticalAlignment = VerticalAlignment.Center,
    };
}

/// 단추: 30×28, 모서리 6. 누르면 Click.
sealed class HudButton : Border
{
    bool selected;
    public event Action? Click;

    public HudButton(UIElement content, string tip, double width = 30)
    {
        Width = width;
        Height = 28;
        CornerRadius = new CornerRadius(6);
        Margin = new Thickness(1, 0, 1, 0);
        Background = Brushes.Transparent;
        Child = content;
        ToolTip = tip;
        Cursor = Cursors.Arrow;
        ToolTipService.SetInitialShowDelay(this, 400);
        MouseEnter += (_, _) => Paint(true);
        MouseLeave += (_, _) => Paint(false);
        MouseLeftButtonDown += (_, e) => { e.Handled = true; CaptureMouse(); };
        MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            bool inside = IsMouseOver;
            ReleaseMouseCapture();
            if (inside) Click?.Invoke();
        };
        MouseRightButtonDown += (_, e) => e.Handled = true;
    }

    public bool Selected
    {
        get => selected;
        set { selected = value; Paint(IsMouseOver); }
    }

    /// 평소 바탕. 복사 단추처럼 색이 있는 단추는 눌릴 수 있다는 표시만 옅게 바꾼다.
    public Brush Normal { get; set; } = Brushes.Transparent;

    void Paint(bool over)
    {
        if (Normal != Brushes.Transparent) { Background = Normal; Opacity = over ? 0.88 : 1; return; }
        Background = selected ? HudKit.Selected : over ? HudKit.Hover : Brushes.Transparent;
    }

    public void Refresh() => Paint(IsMouseOver);
}

/// 아이콘: 14×14 상자 안에 그린다.
sealed class HudIcon(Action<DrawingContext, Brush> draw, Brush? brush = null, double size = 14) : FrameworkElement
{
    public Brush Brush { get; set; } = brush ?? HudKit.Fore;
    public double Dim { get; set; } = 1;
    /// 꺼진 토글: 취소선을 긋는다.
    public bool Struck { get; set; }

    protected override Size MeasureOverride(Size s) => new(size, size);

    protected override void OnRender(DrawingContext dc)
    {
        double x = (ActualWidth - size) / 2, y = (ActualHeight - size) / 2;
        dc.PushOpacity(Dim);
        dc.PushTransform(new TranslateTransform(x, y));
        dc.PushTransform(new ScaleTransform(size / 14, size / 14));
        draw(dc, Brush);
        if (Struck) Strike(dc, Brush);
        dc.Pop(); dc.Pop(); dc.Pop();
    }

    static Pen P(Brush b, double t = 1.5) => new(b, t) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };

    static void Glyph(DrawingContext dc, Brush b, string s, double size, bool bold = true)
    {
        var ft = new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(HudKit.Font, FontStyles.Normal, bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal), size, b, 1.25);
        dc.DrawText(ft, new Point(7 - ft.Width / 2, 7 - ft.Height / 2));
    }

    public static HudIcon For(Tool t) => t switch
    {
        Tool.Rect => new((dc, b) => dc.DrawRoundedRectangle(null, P(b), new Rect(1.5, 2.5, 11, 9), 1.5, 1.5)),
        Tool.Arrow => new((dc, b) =>
        {
            dc.DrawLine(P(b), new Point(2, 12), new Point(11, 3));
            dc.DrawLine(P(b), new Point(5.5, 3), new Point(11, 3));
            dc.DrawLine(P(b), new Point(11, 3), new Point(11, 8.5));
        }),
        Tool.Text => new((dc, b) => Glyph(dc, b, "T", 14)),
        Tool.Mosaic => new((dc, b) =>
        {
            for (int y = 0; y < 3; y++)
            for (int x = 0; x < 3; x++)
                if ((x + y) % 2 == 0) dc.DrawRectangle(b, null, new Rect(1.5 + x * 3.7, 1.5 + y * 3.7, 3.7, 3.7));
            dc.DrawRectangle(null, new Pen(b, 1), new Rect(1.5, 1.5, 11.1, 11.1));
        }),
        Tool.Number => new((dc, b) =>
        {
            dc.DrawEllipse(null, P(b, 1.3), new Point(7, 7), 6, 6);
            Glyph(dc, b, "1", 9);
        }),
        _ => new((dc, b) =>
        {
            var c = b is SolidColorBrush s ? s.Color : Colors.White;
            dc.DrawLine(new Pen(HudKit.Frozen(Color.FromArgb(0x90, c.R, c.G, c.B)), 4.5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round },
                new Point(3, 10), new Point(11, 4));
        }),
    };

    public static HudIcon Undo() => new((dc, b) =>
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new Point(3, 6), false, false);
            c.LineTo(new Point(9, 6), true, true);
            c.ArcTo(new Point(9, 12), new Size(3, 3), 0, false, SweepDirection.Clockwise, true, true);
            c.LineTo(new Point(5, 12), true, true);
        }
        dc.DrawGeometry(null, P(b), g);
        dc.DrawLine(P(b), new Point(3, 6), new Point(5.5, 3.5));
        dc.DrawLine(P(b), new Point(3, 6), new Point(5.5, 8.5));
    });

    public static HudIcon Pin() => new((dc, b) =>
    {
        dc.DrawRoundedRectangle(null, P(b, 1.3), new Rect(4, 1.5, 6, 6), 1, 1);
        dc.DrawLine(P(b), new Point(2.5, 8), new Point(11.5, 8));
        dc.DrawLine(P(b), new Point(7, 8), new Point(7, 13));
    });

    public static HudIcon Ocr() => new((dc, b) =>
    {
        var p = P(b, 1.3);
        dc.DrawLine(p, new Point(1, 4), new Point(1, 1)); dc.DrawLine(p, new Point(1, 1), new Point(4, 1));
        dc.DrawLine(p, new Point(10, 1), new Point(13, 1)); dc.DrawLine(p, new Point(13, 1), new Point(13, 4));
        dc.DrawLine(p, new Point(1, 10), new Point(1, 13)); dc.DrawLine(p, new Point(1, 13), new Point(4, 13));
        dc.DrawLine(p, new Point(13, 10), new Point(13, 13)); dc.DrawLine(p, new Point(13, 13), new Point(10, 13));
        Glyph(dc, b, "T", 9);
    });

    public static HudIcon Close() => new((dc, b) =>
    {
        dc.DrawLine(P(b), new Point(3, 3), new Point(11, 11));
        dc.DrawLine(P(b), new Point(11, 3), new Point(3, 11));
    });

    public static HudIcon Save() => new((dc, b) =>
    {
        dc.DrawLine(P(b), new Point(7, 1.5), new Point(7, 9));
        dc.DrawLine(P(b), new Point(4, 6), new Point(7, 9));
        dc.DrawLine(P(b), new Point(10, 6), new Point(7, 9));
        dc.DrawLine(P(b), new Point(2, 12.5), new Point(12, 12.5));
    });

    public static HudIcon Copy(Brush? b = null) => new((dc, br) =>
    {
        dc.DrawRoundedRectangle(null, P(br, 1.3), new Rect(4.5, 4.5, 8, 8.5), 1.5, 1.5);
        dc.DrawLine(P(br, 1.3), new Point(2, 9.5), new Point(2, 2.5));
        dc.DrawLine(P(br, 1.3), new Point(2, 2), new Point(8.5, 2));
    }, b);

    public static HudIcon Speaker() => new((dc, b) =>
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new Point(1.5, 5), true, true);
            c.LineTo(new Point(4, 5), true, true);
            c.LineTo(new Point(7.5, 2), true, true);
            c.LineTo(new Point(7.5, 12), true, true);
            c.LineTo(new Point(4, 9), true, true);
            c.LineTo(new Point(1.5, 9), true, true);
        }
        dc.DrawGeometry(b, null, g);
        dc.DrawGeometry(null, P(b, 1.2), Arc(9.5, 4.5, 9.5, 9.5, 2.5));
        dc.DrawGeometry(null, P(b, 1.2), Arc(11, 2.5, 11, 11.5, 4.5));
    });

    public static HudIcon Mic() => new((dc, b) =>
    {
        dc.DrawRoundedRectangle(b, null, new Rect(5, 1, 4, 7.5), 2, 2);
        dc.DrawGeometry(null, P(b, 1.2), Arc(3, 7, 11, 7, 4, SweepDirection.Counterclockwise));
        dc.DrawLine(P(b, 1.2), new Point(7, 11), new Point(7, 13));
    });

    static StreamGeometry Arc(double x1, double y1, double x2, double y2, double r, SweepDirection d = SweepDirection.Clockwise)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new Point(x1, y1), false, false);
            c.ArcTo(new Point(x2, y2), new Size(r, r), 0, false, d, true, true);
        }
        g.Freeze();
        return g;
    }

    public static HudIcon Pause() => new((dc, b) =>
    {
        dc.DrawRoundedRectangle(b, null, new Rect(3, 2, 3, 10), 1, 1);
        dc.DrawRoundedRectangle(b, null, new Rect(8, 2, 3, 10), 1, 1);
    });

    public static HudIcon Play() => new((dc, b) =>
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new Point(3.5, 2), true, true);
            c.LineTo(new Point(12, 7), true, true);
            c.LineTo(new Point(3.5, 12), true, true);
        }
        dc.DrawGeometry(b, null, g);
    });

    public static HudIcon Stop() => new((dc, b) => dc.DrawRoundedRectangle(b, null, new Rect(2.5, 2.5, 9, 9), 1.5, 1.5), HudKit.StopRed);

    public static HudIcon Dot(Brush b) => new((dc, br) => dc.DrawEllipse(br, null, new Point(7, 7), 5, 5), b);

    /// 끈 소리 단추: 대각선 취소선.
    public static void Strike(DrawingContext dc, Brush b) => dc.DrawLine(new Pen(b, 1.5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, new Point(1.5, 12.5), new Point(12.5, 1.5));
}

/// 색 점: 20×28, 지름 18. 고르면 흰 고리 1.5.
sealed class ColorDot : FrameworkElement
{
    readonly Brush fill;
    bool selected;
    public event Action? Click;

    public ColorDot(Rgb c, string tip)
    {
        fill = HudKit.Of(c);
        Width = 20;
        Height = 28;
        Margin = new Thickness(1, 0, 1, 0);
        ToolTip = tip;
        Cursor = Cursors.Arrow;
        MouseLeftButtonDown += (_, e) => { e.Handled = true; Click?.Invoke(); };
        MouseLeftButtonUp += (_, e) => e.Handled = true;
        MouseRightButtonDown += (_, e) => e.Handled = true;
    }

    public bool Selected
    {
        get => selected;
        set { selected = value; InvalidateVisual(); }
    }

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight));
        var c = new Point(ActualWidth / 2, ActualHeight / 2);
        dc.DrawEllipse(fill, new Pen(HudKit.Frozen(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)), 0.5), c, 7.5, 7.5);
        if (selected) dc.DrawEllipse(null, new Pen(Brushes.White, 1.5), c, 9, 9);
    }
}
