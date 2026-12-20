// 영역·창을 고르는 화면(맥 Capture.swift 의 Overlay). 모니터마다 투명한 창을 하나씩 띄운다.
// 기본은 화면을 멈추지 않는다: 어둡게 덮은 막 너머로 영상이 계속 움직이고, 마우스를 뗀 순간 막을 숨기고 찍는다.
// "고르는 동안 화면 멈추기"를 켜면 시작할 때 찍어 둔 그림을 깔고 그 위에서 고르고, 그 그림을 잘라 낸다.
// 녹화 영역을 고를 때는 찍지 않고 영역만 돌려준다. 이때는 커서 옆에 돋보기를 띄운다(그림은 시작할 때 찍어 둔 화면).
// 좌표는 모두 가상 화면 물리 픽셀이다. 그릴 때만 창의 배율로 나눠 WPF 단위로 바꾼다.
// 이 창들에는 캡처 제외(WDA_EXCLUDEFROMCAPTURE)를 걸지 않는다. 원격 데스크톱·화면 공유로 보는 사람에게도 보여야 해서다.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Tacked.Core;
using static Tacked.App.Native;
using Bitmap = System.Drawing.Bitmap;

namespace Tacked.App;

enum OverlayMode { Capture, Ocr, Record }

/// 고른 결과. Image·Error 가 모두 null 이고 Area 가 비었으면 취소. 녹화 모드는 Area 만 채운다.
readonly record struct Picked(Bitmap? Image, string? Error, PxRect Area)
{
    public bool Cancelled => Image == null && Error == null && Area.IsEmpty;
}

sealed class Overlay
{
    public static Overlay? Current { get; private set; }

    readonly AppSettings settings;
    internal readonly OverlayMode Mode;
    readonly Action<Picked> onDone;
    readonly List<OverlayWindow> views = [];
    readonly List<PxRect> windows;
    internal readonly PxRect[] Screens;
    readonly PxRect virtualScreen;
    Bitmap? frozen;   // 화면을 멈췄을 때: 가상 화면 전체 그림
    internal BitmapSource? LoupeSource;   // 녹화 모드 돋보기용: 시작할 때 찍은 가상 화면
    internal PxRect VirtualScreen => virtualScreen;
    bool busy;

    internal (int X, int Y) Mouse;
    internal (int X, int Y)? Start;
    PxRect? lastLit;
    int? lastMouseScreen;

    Overlay(AppSettings s, OverlayMode mode, Action<Picked> done)
    {
        settings = s;
        Mode = mode;
        onDone = done;
        windows = ScreenGrab.Windows();   // 우리 창을 띄우기 전에 목록을 받아 둔다
        Screens = ScreenGrab.Monitors();
        virtualScreen = PxRect.Union(Screens);
        Mouse = ScreenGrab.Cursor();
    }

    public static void Begin(AppSettings s, OverlayMode mode, Action<Picked> done)
    {
        if (Current != null) return;
        Overlay o;
        try
        {
            o = new Overlay(s, mode, done);
            if (mode == OverlayMode.Record)
            {
                Hud.HideNow();
                ScreenGrab.WaitForCompose();
                using var snap = ScreenGrab.Grab(o.virtualScreen);
                o.LoupeSource = Editor.ToSource(snap);
            }
            else if (s.FreezeScreen)
            {
                Hud.HideNow();
                ScreenGrab.WaitForCompose();
                o.frozen = ScreenGrab.Grab(o.virtualScreen);
            }
        }
        catch (Exception e)
        {
            Log.Write("overlay failed: " + e.Message);
            done(new Picked(null, CaptureText.Failed, default));
            return;
        }
        Current = o;
        o.Show();
    }

    void Show()
    {
        Log.Write($"overlay {Mode} {(frozen != null ? "frozen" : "live")} screens={string.Join(" ", Screens)} windows={windows.Count}");
        foreach (var b in Screens) views.Add(new OverlayWindow(this, b, frozen == null ? null : Slice(b)));
        foreach (var v in views) v.Show();
        // 마우스가 있는 화면의 창이 키보드를 받는다. 포커스를 못 받아도 Esc·Space·D 는 잠깐 붙잡아 둔 단축키로 받는다.
        var keys = App.Current.HotKeys;
        keys.Grab(VK_ESCAPE, Cancel);
        keys.Grab(0x20, FullScreenHere);
        keys.Grab(0x44, Last);
        (MouseScreen() is { } i ? views[i] : views[0]).Activate();
    }

    /// 멈춘 그림에서 그 모니터 부분을 WPF 그림으로.
    BitmapSource Slice(PxRect b)
    {
        using var part = frozen!.Clone(new System.Drawing.Rectangle(b.X - virtualScreen.X, b.Y - virtualScreen.Y, b.W, b.H), frozen.PixelFormat);
        var h = part.GetHbitmap();
        try
        {
            var src = Imaging.CreateBitmapSourceFromHBitmap(h, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            src.Freeze();
            return src;
        }
        finally { DeleteObject(h); }
    }

    int? MouseScreen() => CaptureMath.ScreenAt(Screens, Mouse.X, Mouse.Y);

    PxRect? Hover => CaptureMath.WindowAt(windows, Mouse.X, Mouse.Y) is { } i ? windows[i] : null;

    internal PxRect? Selection => Start is { } s ? PxRect.FromPoints(s.X, s.Y, Mouse.X, Mouse.Y) : null;

    /// 밝게 보일 곳: 끄는 중이면 고른 영역, 아니면 마우스 아래 창.
    internal PxRect? Lit => Selection is { } r && !CaptureMath.IsClick(r) ? r : Hover;

    internal bool ShowHintOn(PxRect screen) => Start == null && Hover == null && screen.Contains(Mouse.X, Mouse.Y);

    internal string Hint => Mode == OverlayMode.Record ? RecordText.Hint : CaptureText.Hint;

    internal void Moved()
    {
        var m = ScreenGrab.Cursor();
        if (m == Mouse && Start == null) return;
        Mouse = m;
        if (LoupeSource != null) { Redraw(); return; }   // 돋보기는 마우스를 따라다닌다
        var lit = Lit;
        var ms = MouseScreen();
        if (Start == null && lit == lastLit && ms == lastMouseScreen) return;
        lastLit = lit;
        lastMouseScreen = ms;
        Redraw();
    }

    void Redraw()
    {
        foreach (var v in views) v.Redraw();
    }

    internal void Down()
    {
        Mouse = ScreenGrab.Cursor();
        Start = Mouse;
        Redraw();
    }

    internal void Up()
    {
        if (Start is not { } s) return;
        Mouse = ScreenGrab.Cursor();
        var r = PxRect.FromPoints(s.X, s.Y, Mouse.X, Mouse.Y);
        Start = null;
        if (!CaptureMath.IsClick(r)) { FinishArea(r); return; }
        // 클릭: 마우스 아래 창, 창이 없으면 그 화면 전체
        if (Hover is { } w) FinishWindow(w);
        else FullScreenHere();
    }

    internal void Key(Key k)
    {
        switch (k)
        {
            case System.Windows.Input.Key.Escape: Cancel(); break;
            case System.Windows.Input.Key.Space: FullScreenHere(); break;
            case System.Windows.Input.Key.D: Last(); break;
        }
    }

    void FullScreenHere()
    {
        if (busy) return;
        var i = MouseScreen() ?? 0;
        FinishArea(Screens[i]);
    }

    void Last()
    {
        if (busy) return;
        if (settings.LastArea is { } r) FinishArea(r);
        else Hud.Show(CaptureText.NoLastArea);
    }

    /// 영역을 가장 많이 걸친 화면 안으로 잘라 찍는다.
    void FinishArea(PxRect r)
    {
        if (busy) return;
        if (CaptureMath.ClipToScreen(Screens, r) is not { } c) { Cancel(); return; }
        Remember(c);
        Shoot(c);
    }

    /// 창은 여러 화면에 걸쳐 있어도 통째로 찍는다.
    void FinishWindow(PxRect w)
    {
        if (busy) return;
        var c = w.Intersect(virtualScreen);
        if (c.IsEmpty) { Cancel(); return; }
        Remember(c);
        Shoot(c);
    }

    void Remember(PxRect r)
    {
        settings.LastArea = r;
        App.Current.Save();
    }

    void Shoot(PxRect r)
    {
        busy = true;
        if (Mode == OverlayMode.Record)
        {
            Log.Write($"picked {r}");
            Close();
            onDone(new Picked(null, null, r));
            return;
        }
        Bitmap? img = null;
        string? error = null;
        try
        {
            if (frozen != null)
            {
                img = frozen.Clone(new System.Drawing.Rectangle(r.X - virtualScreen.X, r.Y - virtualScreen.Y, r.W, r.H), frozen.PixelFormat);
            }
            else
            {
                // 막과 안내를 숨기고 화면이 다시 합성된 뒤 찍는다. 그래서 우리 창은 찍히지 않는다.
                foreach (var v in views) v.Hide();
                Hud.HideNow();
                ScreenGrab.WaitForCompose();
                img = ScreenGrab.Grab(r);
            }
            Log.Write($"shoot {r}");
        }
        catch (Exception e)
        {
            Log.Write("shoot failed: " + e.Message);
            error = CaptureText.Failed;
        }
        Close();
        onDone(new Picked(img, error, r));
    }

    internal void Cancel()
    {
        if (busy) return;
        Log.Write("overlay cancel");
        Close();
        onDone(new Picked(null, null, default));
    }

    void Close()
    {
        App.Current.HotKeys.ReleaseGrabs();
        foreach (var v in views) v.Close();
        views.Clear();
        frozen?.Dispose();
        frozen = null;
        LoupeSource = null;
        Current = null;
    }
}

/// 모니터 하나를 덮는 창. 어둡게 덮고, 고른 곳만 밝게 둔다.
sealed class OverlayWindow : ScreenWindow
{
    readonly Overlay o;
    readonly Surface surface;

    public OverlayWindow(Overlay o, PxRect bounds, ImageSource? background) : base(bounds)
    {
        this.o = o;
        Title = "Tacked overlay";
        Cursor = Cursors.Cross;
        surface = new Surface(o, this, background);
        RenderOptions.SetBitmapScalingMode(surface, BitmapScalingMode.NearestNeighbor);
        Content = surface;
        MouseLeftButtonDown += (_, e) => { CaptureMouse(); o.Down(); e.Handled = true; };
        MouseMove += (_, _) => o.Moved();
        MouseLeftButtonUp += (_, e) => { ReleaseMouseCapture(); o.Up(); e.Handled = true; };
        MouseRightButtonDown += (_, e) => { e.Handled = true; o.Cancel(); };
        KeyDown += (_, e) => { e.Handled = true; o.Key(e.Key); };
    }

    public void Redraw() => surface.InvalidateVisual();

    /// 실제로 그리는 판. 물리 픽셀 좌표를 이 창의 배율로 나눠 그린다.
    sealed class Surface(Overlay o, OverlayWindow w, ImageSource? background) : FrameworkElement
    {
        internal static readonly Brush Dim = Freeze(new SolidColorBrush(Color.FromArgb(0x59, 0, 0, 0)));      // 0.35
        // 완전히 투명하면 클릭이 뒤 창으로 넘어가서, 밝게 둔 곳도 아주 옅게 칠한다
        internal static readonly Brush Faint = Freeze(new SolidColorBrush(Color.FromArgb(0x02, 0, 0, 0)));
        static readonly Brush Accent = Freeze(new SolidColorBrush(Color.FromRgb(0xC2, 0x57, 0x0D)));
        static readonly Brush LabelBack = Freeze(new SolidColorBrush(Color.FromArgb(0xB3, 0, 0, 0)));
        static readonly Brush LoupeLine = Freeze(new SolidColorBrush(Color.FromArgb(0x59, 0x33, 0x99, 0xFF)));   // (.2,.6,1,.35)
        static readonly Brush LoupeBorder = Freeze(new SolidColorBrush(Color.FromArgb(0xCC, 0xFF, 0xFF, 0xFF)));
        static readonly Typeface Face = new(new FontFamily("Segoe UI, Malgun Gothic"), FontStyles.Normal, FontWeights.Medium, FontStretches.Normal);
        static readonly Typeface Mono = new(new FontFamily("Cascadia Mono, Consolas"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

        static T Freeze<T>(T f) where T : Freezable { f.Freeze(); return f; }

        protected override void OnRender(DrawingContext dc)
        {
            var dpi = VisualTreeHelper.GetDpi(w);
            double k = dpi.DpiScaleX;
            var b = w.Bounds;
            var full = new Rect(0, 0, b.W / k, b.H / k);
            if (background != null) dc.DrawImage(background, full);

            Rect? lit = null;
            if (o.Lit is { } r && !r.Intersect(b).IsEmpty)
                lit = new Rect((r.X - b.X) / k, (r.Y - b.Y) / k, r.W / k, r.H / k);

            if (lit is { } l)
            {
                dc.DrawGeometry(Dim, null, new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(full), new RectangleGeometry(l)));
                if (background == null) dc.DrawRectangle(Faint, null, l);
                double t = 2 / k;
                dc.DrawRectangle(null, new Pen(o.Mode == OverlayMode.Record ? HudKit.Red : Accent, t), new Rect(l.X - t / 2, l.Y - t / 2, l.Width + t, l.Height + t));
                var size = o.Lit!.Value;
                Label(dc, CaptureText.Size(size.W, size.H), new Point(l.X, l.Y), full, dpi.PixelsPerDip, center: false);
            }
            else
            {
                dc.DrawRectangle(Dim, null, full);
                if (o.ShowHintOn(b)) Label(dc, o.Hint, new Point(full.Width / 2, 24), full, dpi.PixelsPerDip, center: true);
            }
            if (o.LoupeSource != null && b.Contains(o.Mouse.X, o.Mouse.Y)) Loupe(dc, k, full, dpi.PixelsPerDip);
        }

        /// 돋보기: 커서 둘레 31×31 픽셀을 126 상자에 키워 보인다. 가운데 줄·열은 파랗게, 가운데 칸은 흰 네모.
        void Loupe(DrawingContext dc, double k, Rect full, double ppd)
        {
            const int N = 31;
            const double Box = 126, Gap = 24;
            var src = o.LoupeSource!;
            var vs = o.VirtualScreen;
            var b = w.Bounds;
            double mx = (o.Mouse.X - b.X) / k, my = (o.Mouse.Y - b.Y) / k;
            double x = mx + Gap, y = my + Gap;
            if (x + Box > full.Right - 4) x = mx - Gap - Box;
            if (y + Box + 22 > full.Bottom - 4) y = my - Gap - Box - 22;
            var box = new Rect(x, y, Box, Box);
            double cell = Box / N;

            dc.PushClip(new RectangleGeometry(box, 10, 10));
            dc.DrawRectangle(Brushes.Black, null, box);
            int sx = o.Mouse.X - vs.X - N / 2, sy = o.Mouse.Y - vs.Y - N / 2;
            int cx0 = Math.Max(0, sx), cy0 = Math.Max(0, sy);
            int cx1 = Math.Min(src.PixelWidth, sx + N), cy1 = Math.Min(src.PixelHeight, sy + N);
            if (cx1 > cx0 && cy1 > cy0)
            {
                var crop = new CroppedBitmap(src, new Int32Rect(cx0, cy0, cx1 - cx0, cy1 - cy0));
                dc.DrawImage(crop, new Rect(x + (cx0 - sx) * cell, y + (cy0 - sy) * cell, (cx1 - cx0) * cell, (cy1 - cy0) * cell));
            }
            dc.DrawRectangle(LoupeLine, null, new Rect(x, y + N / 2 * cell, Box, cell));
            dc.DrawRectangle(LoupeLine, null, new Rect(x + N / 2 * cell, y, cell, N / 2 * cell));
            dc.DrawRectangle(LoupeLine, null, new Rect(x + N / 2 * cell, y + (N / 2 + 1) * cell, cell, (N / 2) * cell));
            dc.Pop();
            dc.DrawRectangle(null, new Pen(Brushes.White, 1.5), new Rect(x + N / 2 * cell, y + N / 2 * cell, cell, cell));
            dc.DrawRoundedRectangle(null, new Pen(LoupeBorder, 1.5), box, 10, 10);

            var text = new FormattedText($"{o.Mouse.X}, {o.Mouse.Y}", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 11, Brushes.White, ppd);
            double lw = text.Width + 12, lh = text.Height + 4;
            var lr = new Rect(x + (Box - lw) / 2, y + Box + 4, lw, lh);
            dc.DrawRoundedRectangle(LabelBack, null, lr, 4, 4);
            dc.DrawText(text, new Point(lr.X + 6, lr.Y + 2));
        }

        /// 검은 둥근 상자에 흰 글. 영역 위에 놓고, 자리가 없으면 영역 안쪽 위에 놓는다.
        internal static void Label(DrawingContext dc, string s, Point at, Rect bounds, double ppd, bool center)
        {
            var text = new FormattedText(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Face, 12.5, Brushes.White, ppd);
            double bw = text.Width + 16, bh = text.Height + 6;
            double x = center ? at.X - bw / 2 : at.X;
            double y = center ? at.Y : at.Y - bh - 8;
            if (y < 4) y = at.Y + 6;
            x = Math.Min(Math.Max(x, bounds.Left + 4), bounds.Right - bw - 4);
            dc.DrawRoundedRectangle(LabelBack, null, new Rect(x, y, bw, bh), 5, 5);
            dc.DrawText(text, new Point(x + 8, y + 3));
        }
    }
}
