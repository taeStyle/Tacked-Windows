// 녹화 화면들(맥 RecordSetup·RecordFrame·RecordControls).
// RecordSetup: 영역을 고른 뒤 둘레를 어둡게 덮고 [시스템 소리][마이크] | [취소][녹화 시작] 막대를 띄운다. Enter 시작, Esc 취소.
// RecordFrame: 녹화 중 영역 바깥에 빨간 점선 테두리(일시정지면 노랑). 마우스는 통과한다.
// RecordPanel: 영역 아래에 [⏸/▶][■] 시간 조작판. 끌어서 옮길 수 있다.
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Tacked.Core;
using static Tacked.App.Native;

namespace Tacked.App;

sealed class RecordSetup : ScreenWindow
{
    public static RecordSetup? Current { get; private set; }

    readonly PxRect area;
    readonly AppSettings settings;
    readonly Canvas layer = new();
    readonly Border bar;
    bool closed;

    RecordSetup(PxRect area, PxRect screen, AppSettings s) : base(screen)
    {
        this.area = area;
        settings = s;
        Title = "Tacked record";
        var grid = new Grid();
        grid.Children.Add(new Shade(this));
        grid.Children.Add(layer);
        Content = grid;
        bar = BuildBar();
        layer.Children.Add(bar);
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { e.Handled = true; Cancel(); }
            else if (e.Key == Key.Enter) { e.Handled = true; Go(); }
        };
        MouseRightButtonDown += (_, e) => { e.Handled = true; Cancel(); };
        Loaded += (_, _) => PlaceBar();
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(PlaceBar);
    }

    public static void Open(PxRect area, AppSettings s)
    {
        var screens = ScreenGrab.Monitors();
        var screen = screens[CaptureMath.BestScreen(screens, area) ?? 0];
        var w = new RecordSetup(area, screen, s);
        Current = w;
        Log.Write($"record setup {area}");
        w.Show();
        w.Activate();
        SetForegroundWindow(w.Handle);
        var keys = App.Current.HotKeys;
        keys.Grab(VK_ESCAPE, w.Cancel);
        keys.Grab(0x0D, w.Go);
    }

    Border BuildBar()
    {
        var row = HudKit.Row();
        row.Children.Add(Toggle(HudIcon.Speaker(), RecordText.SystemAudio, () => settings.SystemAudio, v => settings.SystemAudio = v));
        row.Children.Add(Toggle(HudIcon.Mic(), RecordText.Microphone, () => settings.Microphone, v => settings.Microphone = v));
        row.Children.Add(HudKit.Divider());
        var cancel = new HudButton(HudIcon.Close(), RecordText.Cancel);
        cancel.Click += Cancel;
        row.Children.Add(cancel);
        var start = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 10, 0) };
        start.Children.Add(HudIcon.Dot(Brushes.White));
        var label = HudKit.Label(RecordText.Start);
        label.FontWeight = FontWeights.SemiBold;
        label.Margin = new Thickness(5, 0, 0, 0);
        start.Children.Add(label);
        var go = new HudButton(start, RecordText.Start + " (Enter)", double.NaN) { Normal = HudKit.Red, Margin = new Thickness(3, 0, 0, 0) };
        go.Refresh();
        go.Click += Go;
        row.Children.Add(go);
        return HudKit.Panel(row);
    }

    HudButton Toggle(HudIcon icon, string name, Func<bool> get, Action<bool> set)
    {
        var b = new HudButton(icon, "");
        void Paint()
        {
            bool on = get();
            icon.Dim = on ? 1 : 0.45;
            icon.Struck = !on;
            icon.InvalidateVisual();
            b.ToolTip = $"{name} — {(on ? RecordText.On : RecordText.Off)}";
        }
        b.Click += () =>
        {
            set(!get());
            App.Current.Save();
            Paint();
        };
        Paint();
        return b;
    }

    void PlaceBar()
    {
        bar.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var size = bar.DesiredSize;
        var full = new Rect(0, 0, ActualWidth, ActualHeight);
        var visible = Rect.Intersect(ToLocal(area), full);
        if (visible.IsEmpty) visible = full;
        var (x, y) = EditMath.ToolbarOrigin(size.Width, size.Height,
            new Box(visible.X, visible.Y, visible.Width, visible.Height), new Box(0, 0, full.Width, full.Height));
        Canvas.SetLeft(bar, Math.Round(x));
        Canvas.SetTop(bar, Math.Round(y));
    }

    void Close_()
    {
        if (closed) return;
        closed = true;
        Current = null;
        App.Current.HotKeys.ReleaseGrabs();
        Close();
    }

    internal void Cancel()
    {
        if (closed) return;
        Close_();
        Hud.Show(RecordText.Cancelled);
    }

    void Go()
    {
        if (closed) return;
        Close_();
        // 막대와 덮개가 사라진 뒤에 찍기 시작한다
        Dispatcher.BeginInvoke(() =>
        {
            ScreenGrab.WaitForCompose();
            Recorder.Start(area, settings);
        }, DispatcherPriority.Background);
    }

    /// 영역 밖을 어둡게 덮고 빨간 테두리를 그린다.
    sealed class Shade(RecordSetup w) : FrameworkElement
    {
        static readonly Brush Dim = HudKit.Frozen(Color.FromArgb(0x66, 0, 0, 0));
        static readonly Pen Edge = new(HudKit.Red, 2);

        protected override void OnRender(DrawingContext dc)
        {
            var full = new Rect(0, 0, ActualWidth, ActualHeight);
            var r = w.ToLocal(w.area);
            var geo = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(full), new RectangleGeometry(r));
            dc.DrawGeometry(Dim, null, geo);
            r.Inflate(1, 1);
            dc.DrawRectangle(null, Edge, r);
        }
    }
}

/// 녹화 중 영역 바깥 테두리. 창은 영역보다 사방 6px 크고 마우스는 통과한다.
sealed class RecordFrame : ScreenWindow
{
    const int Pad = 6;
    readonly Line line;

    public RecordFrame(PxRect area) : base(new PxRect(area.X - Pad, area.Y - Pad, area.W + Pad * 2, area.H + Pad * 2), clickThrough: true)
    {
        Title = "Tacked recording frame";
        line = new Line(this);
        Content = line;
    }

    public void SetPaused(bool paused)
    {
        line.Paused = paused;
        line.InvalidateVisual();
    }

    sealed class Line(RecordFrame w) : FrameworkElement
    {
        public bool Paused;

        protected override void OnRender(DrawingContext dc)
        {
            double k = w.K;
            var pen = new Pen(Paused ? HudKit.Yellow : HudKit.Red, 2) { DashStyle = new DashStyle([4, 2.5], 0) };   // 선 2 기준 8,5
            double inset = (Pad - 3) / k;
            var r = new Rect(inset, inset, Math.Max(0, ActualWidth - inset * 2), Math.Max(0, ActualHeight - inset * 2));
            dc.DrawRectangle(null, pen, r);
        }
    }
}

/// 녹화 조작판: 일시정지·이어서, 멈춤, 지난 시간.
sealed class RecordPanel : Window
{
    readonly Recorder rec;
    readonly PxRect area;
    readonly HudButton pause;
    readonly HudIcon pauseIcon, playIcon;
    readonly TextBlock time;
    readonly DispatcherTimer timer;

    public RecordPanel(Recorder rec, PxRect area)
    {
        this.rec = rec;
        this.area = area;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = -32000; Top = -32000;
        Title = "Tacked recording";

        pauseIcon = HudIcon.Pause();
        playIcon = HudIcon.Play();
        pause = new HudButton(pauseIcon, RecordText.Pause);
        pause.Click += rec.TogglePause;
        var stop = new HudButton(HudIcon.Stop(), RecordText.Stop);
        stop.Click += rec.Stop;
        time = HudKit.Label(RecordMath.Time(0), 13);
        time.FontFamily = new FontFamily("Consolas, Segoe UI");
        time.Margin = new Thickness(6, 0, 8, 0);
        time.VerticalAlignment = VerticalAlignment.Center;
        var row = HudKit.Row();
        row.Children.Add(pause);
        row.Children.Add(stop);
        row.Children.Add(time);
        var panel = HudKit.Panel(row);
        panel.MinWidth = 130;
        panel.CornerRadius = new CornerRadius(10);
        Content = panel;
        MouseLeftButtonDown += (_, e) => { try { DragMove(); } catch { } };

        timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(0.5) };
        timer.Tick += (_, _) => Refresh();
        timer.Start();
        Closed += (_, _) => timer.Stop();
        SourceInitialized += (_, _) => AddExStyle(new System.Windows.Interop.WindowInteropHelper(this).Handle, WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);
        Loaded += (_, _) => Place();
    }

    void Place()
    {
        var screens = ScreenGrab.Monitors();
        var screen = screens[CaptureMath.BestScreen(screens, area) ?? 0];
        double k = VisualTreeHelper.GetDpi(this).DpiScaleX;
        double w = ActualWidth * k, h = ActualHeight * k;
        // 테두리 바깥에 두어 영상에 찍히지 않게 한다
        var r = new Box(area.X - 8, area.Y - 8, area.W + 16, area.H + 16);
        var (x, y) = EditMath.PanelOrigin(w, h, r, new Box(screen.X, screen.Y, screen.W, screen.H));
        var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
        SetWindowPos(hwnd, HWND_TOPMOST, (int)Math.Round(x), (int)Math.Round(y), 0, 0, SWP_NOACTIVATE | 0x0001 /* NOSIZE */);
    }

    public void Refresh()
    {
        bool paused = rec.Paused;
        pause.Child = paused ? playIcon : pauseIcon;
        pause.ToolTip = paused ? RecordText.Resume : RecordText.Pause;
        time.Text = RecordMath.Time(rec.Elapsed) + (paused ? RecordText.PausedSuffix : "");
        time.Foreground = paused ? HudKit.Yellow : HudKit.Fore;
    }
}
