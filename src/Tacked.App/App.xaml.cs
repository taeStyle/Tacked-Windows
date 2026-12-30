// 시작: 하나만 켜지게 하고, 트레이 아이콘을 올리고, 전역 단축키를 등록한다.
// 시작 인자: --settings 설정 창을 바로 연다. --background 로그인할 때 켜진 것이라 안내를 띄우지 않는다.
// 시험할 때: TACKED_OUT=폴더 를 주면 그 폴더에 설정과 결과를 두고, 평소 Tacked 와 따로 켜진다(로그인 시 실행은 건드리지 않는다).
using System;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Tacked.Core;
using static Tacked.Core.L;

namespace Tacked.App;

public partial class App : Application
{
    Mutex? single;
    EventWaitHandle? showSignal;
    SettingsStore store = null!;
    internal AppSettings Settings { get; private set; } = null!;
    internal HotKeys HotKeys { get; private set; } = null!;
    Tray tray = null!;
    SettingsWindow? settingsWindow;

    internal static new App Current => (App)Application.Current;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        bool background = Array.Exists(e.Args, a => a == "--background");
        bool openSettings = Array.Exists(e.Args, a => a == "--settings");
        var test = Output.TestFolder;
        var suffix = test == null ? "" : ".Test";
        if (test != null) background = true;
        store = new(test == null ? SettingsStore.DefaultPath : System.IO.Path.Combine(test, "settings.json"));

        // 이미 켜져 있으면 그쪽 설정 창을 열게 하고 끝낸다
        single = new Mutex(true, @"Local\Tacked.Single" + suffix, out bool first);
        showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\Tacked.Show" + suffix);
        if (!first)
        {
            showSignal.Set();
            Shutdown();
            return;
        }
        new Thread(() => { while (showSignal.WaitOne()) Dispatcher.BeginInvoke(ShowSettings); }) { IsBackground = true }.Start();

        DispatcherUnhandledException += Crashed;
        Settings = store.Load();
        Choice = Settings.Language;
        Log.Write($"start {string.Join(' ', e.Args)} lang={Settings.Language}");
        if (test == null) LaunchAtLogin.Refresh();

        tray = new Tray { ShortcutOf = a => HotKeys.IsFailed(a) ? null : Settings.GetShortcut(a) };
        tray.Run += Run;
        tray.OpenSettings += ShowSettings;
        tray.Quit += Quit;

        HotKeys = new HotKeys();
        HotKeys.Pressed += Run;
        HotKeys.RegisterAll(Settings);

        if (!NotifyFailures() && !background && !Settings.Welcomed)
        {
            tray.Notify("Tacked", Notices.Welcome(Settings.GetShortcut(ActionKind.Capture), Settings.GetShortcut(ActionKind.Record)),
                onClick: ShowSettings);
            Settings.Welcomed = true;
            Save();
        }
        if (openSettings) ShowSettings();
        if (test != null) TestRecord();
    }

    /// 화면 하나에서 난 오류로 앱 전체가 꺼지지 않게 한다. 로그에 남기고 한 줄로 알린다.
    void Crashed(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Write("error: " + e.Exception);
        e.Handled = true;
        try { Hud.Show(T("문제가 생겨서 그 작업을 멈췄어요", "Something went wrong, so that action stopped"), 3); } catch { }
    }

    /// 시험 모드에서만: TACKED_TEST_RECORD="x,y,w,h,초" 이면 고르는 화면 없이 그 영역을 그만큼 녹화하고 끝낸다.
    void TestRecord()
    {
        // TACKED_TEST_OCR=그림 경로 이면 그 그림의 글자를 읽어 ocr.txt 로 쓴다
        if (Environment.GetEnvironmentVariable("TACKED_TEST_OCR") is { Length: > 0 } ocrPath)
            Dispatcher.BeginInvoke(() => Ocr.Run(new System.Drawing.Bitmap(ocrPath)), DispatcherPriority.ApplicationIdle);
        // TACKED_TEST_UI=그림 경로 이면 편집 화면·핀·녹화 준비·고르는 화면을 차례로 잠깐 띄웠다 닫는다
        if (Environment.GetEnvironmentVariable("TACKED_TEST_UI") is { Length: > 0 } uiPath)
        {
            var area = new Tacked.Core.PxRect(300, 300, 520, 120);
            var steps = new Action[]
            {
                () => EditWindow.Open(new System.Drawing.Bitmap(uiPath), area, Settings),
                () => { Log.Write("test: edit open=" + (EditWindow.Current != null)); EditWindow.Current?.TestNotice(); },
                () => EditWindow.Current?.TestMarks(),
                () => Pins.Open(new System.Drawing.Bitmap(uiPath), 400, 400),
                () => { Log.Write("test: pins=" + Pins.Count); Pins.CloseAll(); },
                () => RecordSetup.Open(area, Settings),
                () => { Log.Write("test: setup open=" + (RecordSetup.Current != null)); RecordSetup.Current?.Cancel(); },
                () => Overlay.Begin(Settings, OverlayMode.Record, p => Log.Write("test: overlay done cancelled=" + p.Cancelled)),
                () => Overlay.Current?.Cancel(),
                () => Log.Write("test: ui done"),
            };
            int k = 0;
            var ui = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.2) };
            ui.Tick += (_, _) => { if (k < steps.Length) steps[k++](); else ui.Stop(); };
            ui.Start();
        }
        var spec = Environment.GetEnvironmentVariable("TACKED_TEST_RECORD");
        if (spec?.Split(',') is not [var x, var y, var w, var h, var sec]) return;
        Dispatcher.BeginInvoke(() =>
        {
            Recorder.Start(new Tacked.Core.PxRect(int.Parse(x), int.Parse(y), int.Parse(w), int.Parse(h)), Settings);
            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(double.Parse(sec, System.Globalization.CultureInfo.InvariantCulture)) };
            t.Tick += (_, _) =>
            {
                t.Stop();
                if (Recorder.Current is { } rec && Environment.GetEnvironmentVariable("TACKED_TEST_PAUSE") == "1")
                {
                    rec.TogglePause();
                    var r2 = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
                    r2.Tick += (_, _) => { r2.Stop(); rec.TogglePause(); var r3 = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) }; r3.Tick += (_, _) => { r3.Stop(); rec.Stop(); }; r3.Start(); };
                    r2.Start();
                }
                else Recorder.Current?.Stop();
            };
            t.Start();
        }, DispatcherPriority.ApplicationIdle);
    }

    /// 등록하지 못한 단축키가 있으면 트레이 알림을 띄운다. 누르면 설정 창의 단축키로 간다.
    internal bool NotifyFailures()
    {
        if (Notices.HotkeyFailed(HotKeys.Failed) is not { } text) return false;
        tray.Notify(Notices.HotkeyFailedTitle, text, warning: true, onClick: ShowSettings);
        return true;
    }

    /// 단축키나 트레이 메뉴로 부른 동작.
    void Run(ActionKind a)
    {
        Log.Write($"run {a}");
        // 녹화 중에 녹화 단축키를 다시 누르면 멈추고 저장한다
        if (a == ActionKind.Record && Recorder.Current is { } rec) { rec.Stop(); return; }
        if (Overlay.Current != null || counting || EditWindow.Current != null || RecordSetup.Current != null) return;
        switch (a)
        {
            case ActionKind.Capture: Overlay.Begin(Settings, OverlayMode.Capture, Done); break;
            case ActionKind.FullScreen: FullScreen(); break;
            case ActionKind.Delayed: Countdown(Settings.Delay); break;
            case ActionKind.Ocr:
                Overlay.Begin(Settings, OverlayMode.Ocr, p =>
                {
                    if (p.Image != null) Ocr.Run(p.Image);
                    else if (p.Error != null) Hud.Show(p.Error);
                });
                break;
            case ActionKind.Record:
                if (Recorder.Current != null) return;
                Overlay.Begin(Settings, OverlayMode.Record, p => { if (!p.Cancelled && p.Area.W > 0) RecordSetup.Open(p.Area, Settings); });
                break;
        }
    }

    /// 캡처가 끝나면 설정이 툴바면 편집 화면을 띄우고, 아니면 설정대로 복사·저장하고 한 줄로 알려 준다.
    void Done(Picked p)
    {
        if (p.Image is { } img)
        {
            if (Settings.After == Tacked.Core.AfterCapture.Toolbar) EditWindow.Open(img, p.Area, Settings);
            else using (img) Hud.Show(Output.Deliver(img, Settings));
        }
        else if (p.Error != null) Hud.Show(p.Error);
    }

    /// 트레이 알림을 띄운다.
    internal void Notify(string title, string text) => tray.Notify(title, text);

    /// 화면 전체: 마우스가 있는 모니터를 바로 찍는다. 툴바 설정이면 편집 화면을 띄운다.
    void FullScreen()
    {
        var screens = ScreenGrab.Monitors();
        var (x, y) = ScreenGrab.Cursor();
        var r = screens[Tacked.Core.CaptureMath.ScreenAt(screens, x, y) ?? 0];
        System.Drawing.Bitmap? img = null;
        try
        {
            Hud.HideNow();
            ScreenGrab.WaitForCompose();
            img = ScreenGrab.Grab(r);
            Log.Write($"shoot full {r}");
        }
        catch (Exception e) { Log.Write("full screen failed: " + e.Message); }
        Done(new Picked(img, img == null ? Tacked.Core.CaptureText.Failed : null, r));
    }

    bool counting;

    /// 지연 캡처: 남은 초를 보여 주다가 0이 되면 고르는 화면을 띄운다. 그동안 메뉴나 툴팁을 열어 둘 수 있다.
    void Countdown(int n)
    {
        counting = true;
        if (n <= 0)
        {
            counting = false;
            Hud.HideNow();
            Overlay.Begin(Settings, OverlayMode.Capture, Done);
            return;
        }
        Hud.Show(Tacked.Core.CaptureText.Countdown(n), 1.2);
        var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        t.Tick += (_, _) => { t.Stop(); Countdown(n - 1); };
        t.Start();
    }
    internal void Save()
    {
        try { store.Save(Settings); }
        catch (Exception e) { Log.Write("save failed: " + e.Message); }
    }

    /// 단축키를 바꾼 뒤 다시 등록한다.
    internal void Reregister()
    {
        HotKeys.RegisterAll(Settings);
        NotifyFailures();
    }

    internal void ShowSettings()
    {
        if (settingsWindow == null)
        {
            settingsWindow = new SettingsWindow();
            settingsWindow.Closed += (_, _) => settingsWindow = null;
            settingsWindow.Show();
        }
        if (settingsWindow.WindowState == WindowState.Minimized) settingsWindow.WindowState = WindowState.Normal;
        settingsWindow.Activate();
    }

    /// 언어를 바꾸면 열린 창을 다시 그린다. 트레이 메뉴는 열 때마다 새로 만든다.
    internal void Relabel() => settingsWindow?.Render();

    internal void Quit()
    {
        Log.Write("quit");
        settingsWindow?.Close();
        HotKeys.Dispose();
        tray.Dispose();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try { tray?.Dispose(); } catch { }
        single?.Dispose();
        base.OnExit(e);
    }
}
