// 3단계 편집 화면(맥 Editor.swift). 찍은 영역 자리에 그 그림을 그대로 놓고, 둘레는 어둡게 덮고, 영역 옆에 툴바를 띄운다.
// 영역이 걸친 모니터 하나를 덮는 창 하나로 그린다. 표시 좌표는 그림 픽셀이고, 화면에는 1/배율로 그린다.
// 키: Esc 닫기(글자 입력 중이면 입력만 취소) · Enter·Ctrl+C 복사 · Ctrl+S 저장하고 복사 · Ctrl+Z 되돌리기 · P 핀 · T 글자 추출 · 1~6 도구.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Tacked.Core;
using static Tacked.App.Native;
using Bitmap = System.Drawing.Bitmap;

namespace Tacked.App;

sealed class EditWindow : ScreenWindow
{
    public static EditWindow? Current { get; private set; }

    readonly Editor editor;
    readonly PxRect area;
    readonly AppSettings settings;
    readonly Surface surface;
    readonly Canvas layer = new();
    readonly Border toolbar;
    readonly Dictionary<Tool, HudButton> toolButtons = [];
    readonly List<ColorDot> dots = [];
    TextBox? typing;
    Point typingAt;   // 그림 픽셀
    readonly Grid root = new();
    EditNotice? notice;
    Point noticeAt;   // 안내를 띄운 클릭 자리(그림 픽셀)
    bool noticed;     // 이 캡처에서 안내를 확인했는지
    bool closed;

    EditWindow(Bitmap image, PxRect area, PxRect screen, AppSettings s) : base(screen)
    {
        this.area = area;
        settings = s;
        editor = new Editor(image, ScaleAt(screen.X + screen.W / 2, screen.Y + screen.H / 2));
        Title = "Tacked editor";
        surface = new Surface(this);
        root.Children.Add(surface);
        root.Children.Add(layer);
        Content = root;
        toolbar = BuildToolbar();
        layer.Children.Add(toolbar);

        surface.MouseLeftButtonDown += (_, e) => { e.Handled = true; Down(e.GetPosition(surface)); };
        surface.MouseMove += (_, e) => Moved(e.GetPosition(surface));
        surface.MouseLeftButtonUp += (_, e) => { e.Handled = true; Up(e.GetPosition(surface)); };
        PreviewKeyDown += OnKey;
        Loaded += (_, _) => PlaceToolbar();
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(PlaceToolbar);
    }

    /// 편집 화면을 띄운다. 그림은 이 창이 맡아서 닫을 때 정리한다.
    public static void Open(Bitmap image, PxRect area, AppSettings s)
    {
        var screens = ScreenGrab.Monitors();
        var screen = screens[CaptureMath.BestScreen(screens, area) ?? 0];
        var w = new EditWindow(image, area, screen, s);
        Current = w;
        Log.Write($"edit {area} on {screen}");
        w.Show();
        w.Activate();
        SetForegroundWindow(w.Handle);
        var keys = App.Current.HotKeys;
        keys.Grab(VK_ESCAPE, w.Escape);
        keys.Grab(0x0D, w.Enter);
        // 화면이 먼저 그려진 다음, 고른 그림을 바로 붙여넣을 수 있게 복사해 둔다
        w.Dispatcher.BeginInvoke(() => { if (!w.closed) Output.CopyOriginal(w.editor.Image); }, DispatcherPriority.Background);
    }

    /// 그림의 왼쪽 위(이 창의 WPF 좌표).
    Point Origin => ToLocal(area.X, area.Y);

    Rect ImageRect => ToLocal(area);

    Point ToImage(Point local)
    {
        var o = Origin;
        double s = editor.Scale;
        return new Point(Math.Clamp((local.X - o.X) * s, 0, editor.Image.Width), Math.Clamp((local.Y - o.Y) * s, 0, editor.Image.Height));
    }

    Point FromImage(Point p)
    {
        var o = Origin;
        return new Point(o.X + p.X / editor.Scale, o.Y + p.Y / editor.Scale);
    }

    // ── 툴바 ──────────────────────────────────────────────

    Border BuildToolbar()
    {
        var row = HudKit.Row();
        foreach (var t in EditMath.Tools)
        {
            var tool = t;
            var b = new HudButton(HudIcon.For(t), EditText.ToolTip(t));
            b.Click += () => SetTool(tool);
            toolButtons[t] = b;
            row.Children.Add(b);
        }
        row.Children.Add(HudKit.Divider());
        for (int i = 0; i < EditMath.Colors.Length; i++)
        {
            int index = i;
            var d = new ColorDot(EditMath.Colors[i], EditText.ColorName(i));
            d.Click += () => SetColor(index);
            dots.Add(d);
            row.Children.Add(d);
        }
        row.Children.Add(HudKit.Divider());
        row.Children.Add(Button(HudIcon.Undo(), EditText.Undo, Undo));
        row.Children.Add(HudKit.Divider());
        row.Children.Add(Button(HudIcon.Pin(), EditText.Pin, () => Finish(Result.Pin)));
        row.Children.Add(Button(HudIcon.Ocr(), EditText.Ocr, () => Finish(Result.Ocr)));
        row.Children.Add(HudKit.Divider());
        row.Children.Add(Button(HudIcon.Close(), EditText.Close, Cancel));
        row.Children.Add(Button(HudIcon.Save(), EditText.Save, () => Finish(Result.Save)));
        var copy = Button(HudIcon.Copy(), EditText.Copy, () => Finish(Result.Copy));
        copy.Normal = HudKit.Orange;
        copy.Margin = new Thickness(3, 0, 0, 0);
        copy.Refresh();
        row.Children.Add(copy);
        SetTool(editor.Tool);
        SetColor(editor.ColorIndex);
        return HudKit.Panel(row);
    }

    static HudButton Button(UIElement icon, string tip, Action click)
    {
        var b = new HudButton(icon, tip);
        b.Click += click;
        return b;
    }

    void PlaceToolbar()
    {
        toolbar.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var size = toolbar.DesiredSize;
        var r = ImageRect;
        var full = new Rect(0, 0, ActualWidth, ActualHeight);
        var visible = Rect.Intersect(r, full);
        if (visible.IsEmpty) visible = full;
        var (x, y) = EditMath.ToolbarOrigin(size.Width, size.Height,
            new Box(visible.X, visible.Y, visible.Width, visible.Height), new Box(0, 0, full.Width, full.Height));
        Canvas.SetLeft(toolbar, Math.Round(x));
        Canvas.SetTop(toolbar, Math.Round(y));
        PlaceNotice();
        surface.InvalidateVisual();
    }

    // ── 저장 안내 ──────────────────────────────────────────

    /// 첫 편집 전에: 편집한 뒤에는 저장해야 한다고 알린다. 확인하면 번호와 글자는 누른 자리(p)에 바로 넣는다.
    void ShowNotice(Point p)
    {
        noticeAt = p;
        notice = new EditNotice(ConfirmNotice);
        root.Children.Add(notice);
        PlaceNotice();
    }

    void PlaceNotice()
    {
        if (notice == null) return;
        var size = notice.CardSize();
        var (x, y) = EditMath.NoticeOrigin(size.Width, size.Height,
            new Box(Canvas.GetLeft(toolbar), Canvas.GetTop(toolbar), toolbar.DesiredSize.Width, toolbar.DesiredSize.Height),
            new Box(0, 0, ActualWidth, ActualHeight));
        notice.MoveTo(Math.Round(x), Math.Round(y));
    }

    void ConfirmNotice()
    {
        if (notice is not { } n) return;
        noticed = true;
        if (n.Hide)
        {
            settings.HideEditNotice = true;
            App.Current.Save();
        }
        CloseNotice();
        PlaceMark(noticeAt);
    }

    void CloseNotice()
    {
        root.Children.Remove(notice);
        notice = null;
        Focus();
    }

    void SetTool(Tool t)
    {
        CommitText();
        editor.Tool = t;
        foreach (var (k, b) in toolButtons) b.Selected = k == t;
    }

    void SetColor(int i)
    {
        editor.ColorIndex = i;
        for (int j = 0; j < dots.Count; j++) dots[j].Selected = j == i;
        if (typing != null) typing.Foreground = HudKit.Of(editor.Color);
    }

    void Undo()
    {
        if (typing != null) { CancelText(); return; }
        editor.Undo();
        surface.InvalidateVisual();
    }

    // ── 마우스 ──────────────────────────────────────────

    void Down(Point local)
    {
        if (typing != null) { CommitText(); return; }   // 다른 곳을 누르면 글자를 확정한다
        if (!ImageRect.Contains(local)) return;
        var p = ToImage(local);
        if (!noticed && !settings.HideEditNotice) { ShowNotice(p); return; }
        if (PlaceMark(p)) return;
        switch (editor.Tool)
        {
            case Tool.Highlight:
                editor.Drawing = new Mark { Tool = Tool.Highlight, Color = editor.Color, Points = [p] };
                break;
            default:
                editor.Drawing = new Mark { Tool = editor.Tool, Color = editor.Color, Points = [p, p] };
                break;
        }
        surface.CaptureMouse();
        surface.InvalidateVisual();
    }

    /// 한 번 눌러서 넣는 표시(번호, 글자)면 넣고 true. 끌어서 그리는 도구면 false.
    bool PlaceMark(Point p)
    {
        switch (editor.Tool)
        {
            case Tool.Text:
                BeginText(p);
                return true;
            case Tool.Number:
                editor.Marks.Add(new Mark { Tool = Tool.Number, Color = editor.Color, Points = [p], Number = editor.NextNumber });
                surface.InvalidateVisual();
                return true;
            default:
                return false;
        }
    }

    void Moved(Point local)
    {
        surface.Cursor = !ImageRect.Contains(local) ? Cursors.Arrow : editor.Tool == Tool.Text ? Cursors.IBeam : Cursors.Cross;
        if (editor.Drawing is not { } m) return;
        var p = ToImage(local);
        if (m.Tool == Tool.Highlight)
        {
            // Shift: 수평 직선
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) m.Points = [m.Points[0], new Point(p.X, m.Points[0].Y)];
            else if ((p - m.Points[^1]).Length >= 1) m.Points.Add(p);
        }
        else m.Points[1] = p;
        surface.InvalidateVisual();
    }

    void Up(Point local)
    {
        surface.ReleaseMouseCapture();
        if (editor.Drawing is not { } m) return;
        Moved(local);
        editor.Drawing = null;
        var a = m.Points[0];
        var b = m.Points[^1];
        if (!EditMath.TooSmall(m.Tool, a.X, a.Y, b.X, b.Y, editor.Scale)) editor.Marks.Add(m);
        surface.InvalidateVisual();
    }

    // ── 글자 ──────────────────────────────────────────

    void BeginText(Point p)
    {
        typingAt = p;
        var at = FromImage(p);
        typing = new TextBox
        {
            FontFamily = HudKit.Font,
            FontWeight = FontWeights.Bold,
            FontSize = EditMath.TextSize,
            Foreground = HudKit.Of(editor.Color),
            CaretBrush = HudKit.Of(editor.Color),
            Background = HudKit.Frozen(Color.FromArgb(0x30, 0, 0, 0)),
            BorderBrush = HudKit.Frozen(Color.FromArgb(0x99, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(0),
            MinWidth = 60,
            AcceptsReturn = false,
        };
        // 글상자 안쪽 여백만큼 당겨서, 확정한 글자가 입력하던 자리에 그대로 남게 한다
        Canvas.SetLeft(typing, at.X - 3);
        Canvas.SetTop(typing, at.Y - 1);
        layer.Children.Add(typing);
        typing.Focus();
        Keyboard.Focus(typing);
    }

    void CommitText()
    {
        if (typing is not { } box) return;
        var text = box.Text.TrimEnd();
        RemoveTextBox();
        if (text.Length > 0)
            editor.Marks.Add(new Mark { Tool = Tool.Text, Color = editor.Color, Points = [typingAt], Text = text });
        surface.InvalidateVisual();
    }

    void CancelText()
    {
        RemoveTextBox();
        surface.InvalidateVisual();
    }

    void RemoveTextBox()
    {
        if (typing == null) return;
        layer.Children.Remove(typing);
        typing = null;
        Focus();
    }

    // ── 키 ──────────────────────────────────────────

    void Escape()
    {
        if (notice != null) CloseNotice();
        else if (typing != null) CancelText();
        else Cancel();
    }

    void Enter()
    {
        if (notice != null) ConfirmNotice();
        else if (typing != null) CommitText();
        else Finish(Result.Copy);
    }

    void OnKey(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        bool ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        if (notice != null)   // 안내가 떠 있으면 Enter 는 확인, Esc 는 닫기, 나머지는 막는다
        {
            e.Handled = true;
            if (key == Key.Enter) ConfirmNotice();
            else if (key == Key.Escape) CloseNotice();
            return;
        }
        if (typing != null)
        {
            if (key == Key.Enter) { e.Handled = true; CommitText(); }
            else if (key == Key.Escape) { e.Handled = true; CancelText(); }
            return;   // 그 밖의 키는 글상자로
        }
        e.Handled = true;
        switch (key)
        {
            case Key.Escape: Cancel(); return;
            case Key.Enter: Finish(Result.Copy); return;
            case Key.C when ctrl: Finish(Result.Copy); return;
            case Key.S when ctrl: Finish(Result.Save); return;
            case Key.Z when ctrl: Undo(); return;
            case Key.P when !ctrl: Finish(Result.Pin); return;
            case Key.T when !ctrl: Finish(Result.Ocr); return;
        }
        int n = key is >= Key.D1 and <= Key.D6 ? key - Key.D1 : key is >= Key.NumPad1 and <= Key.NumPad6 ? key - Key.NumPad1 : -1;
        if (n >= 0 && !ctrl) { SetTool(EditMath.Tools[n]); return; }
        e.Handled = false;
    }

    // ── 끝내기 ──────────────────────────────────────────

    enum Result { Copy, Save, Pin, Ocr }

    /// 시험 모드에서만 쓴다: 번호 도구로 영역을 눌러 안내를 띄우고 동작을 차례로 확인한다. 안내 그림은 notice.png 로 남긴다.
    internal void TestNotice()
    {
        static void Check(string what, bool ok) => Log.Write($"test: {(ok ? "ok" : "FAIL")} {what}");
        settings.HideEditNotice = false;
        var at = FromImage(new Point(60, 60));
        SetTool(Tool.Number);
        Check("picking a tool shows nothing", notice == null);
        Down(at);
        Check("first click shows the notice, no mark", notice != null && editor.Marks.Count == 0);
        UpdateLayout();
        if (notice != null && Output.TestFolder is { } folder)
        {
            var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(ActualWidth * K), (int)Math.Ceiling(ActualHeight * K), 96 * K, 96 * K, PixelFormats.Pbgra32);
            bmp.Render(root);
            var png = new System.Windows.Media.Imaging.PngBitmapEncoder();
            png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
            using var f = System.IO.File.Create(System.IO.Path.Combine(folder, "notice.png"));
            png.Save(f);
        }
        Escape();
        Check("Esc closes only the notice", notice == null && !closed && editor.Marks.Count == 0);
        Down(at);
        Enter();
        Check("Enter confirms and places the number", notice == null && !closed && editor.Marks.Count == 1 && (editor.Marks[0].Points[0] - new Point(60, 60)).Length < 1);
        Down(at);
        Check("second click goes straight through", notice == null && editor.Marks.Count == 2);
        noticed = false;
        SetTool(Tool.Text);
        Down(at);
        if (notice != null) notice.Hide = true;
        Enter();
        Check("text box opens, choice remembered", typing != null && settings.HideEditNotice);
        CancelText();
        editor.Marks.Clear();
    }

    /// 시험 모드에서만 쓴다: 도구마다 표시를 하나씩 넣고 복사한다.
    internal void TestMarks()
    {
        var c = EditMath.Colors;
        editor.Marks.Add(new Mark { Tool = Tool.Rect, Color = c[0], Points = [new(8, 8), new(200, 50)] });
        editor.Marks.Add(new Mark { Tool = Tool.Arrow, Color = c[1], Points = [new(250, 100), new(400, 20)] });
        editor.Marks.Add(new Mark { Tool = Tool.Text, Color = c[2], Points = [new(420, 10)], Text = "Hi" });
        editor.Marks.Add(new Mark { Tool = Tool.Mosaic, Color = c[0], Points = [new(10, 60), new(120, 110)] });
        editor.Marks.Add(new Mark { Tool = Tool.Number, Color = c[3], Points = [new(470, 80)], Number = 1 });
        editor.Marks.Add(new Mark { Tool = Tool.Highlight, Color = c[4], Points = [new(150, 85), new(350, 85)] });
        surfaceRedraw();
        Finish(Result.Copy);
    }

    void surfaceRedraw() => surface.InvalidateVisual();

    void Finish(Result r)
    {
        if (closed) return;
        CommitText();
        Bitmap img;
        try { img = editor.Render(); }
        catch (Exception e)
        {
            Log.Write("render failed: " + e.Message);
            img = (Bitmap)editor.Image.Clone();
        }
        Log.Write($"edit {r} marks={editor.Marks.Count}");
        var at = area;
        CloseEditor();
        switch (r)
        {
            case Result.Copy: using (img) Hud.Show(Output.Deliver(img, settings, copy: true, save: false)); break;
            case Result.Save: using (img) Hud.Show(Output.Deliver(img, settings, copy: true, save: true)); break;
            case Result.Pin: Pins.Open(img, at.X, at.Y); break;
            case Result.Ocr: Ocr.Run(img); break;
        }
    }

    internal void Cancel()
    {
        if (closed) return;
        Log.Write("edit cancel");
        CloseEditor();
    }

    void CloseEditor()
    {
        closed = true;
        App.Current.HotKeys.ReleaseGrabs();
        Current = null;
        Close();
        editor.Dispose();
    }

    /// 어두운 막, 그 위의 그림과 표시.
    sealed class Surface(EditWindow w) : FrameworkElement
    {
        protected override void OnRender(DrawingContext dc)
        {
            var full = new Rect(0, 0, ActualWidth, ActualHeight);
            var r = w.ImageRect;
            dc.DrawGeometry(DimBrush, null, new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(full), new RectangleGeometry(r)));
            dc.PushClip(new RectangleGeometry(full));
            w.editor.DrawOnScreen(dc, w.Origin);
            dc.Pop();
            double t = 1;
            dc.DrawRectangle(null, new Pen(HudKit.Frozen(Color.FromArgb(0x80, 0xFF, 0xFF, 0xFF)), t), new Rect(r.X - t / 2, r.Y - t / 2, r.Width + t, r.Height + t));
        }

        static readonly Brush DimBrush = HudKit.Frozen(Color.FromArgb(0x59, 0, 0, 0));
    }
}
