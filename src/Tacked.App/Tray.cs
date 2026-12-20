// 작업 표시줄 알림 영역의 아이콘과 메뉴(맥의 메뉴 막대 아이콘). 왼쪽·오른쪽 클릭 모두 메뉴를 연다.
using System;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;
using Tacked.Core;
using static Tacked.Core.L;
using Shortcut = Tacked.Core.Shortcut;

namespace Tacked.App;

sealed class Tray : IDisposable
{
    readonly NotifyIcon icon;
    readonly ContextMenuStrip menu;
    readonly Icon image;
    Action? balloonClick;

    /// 메뉴에서 동작을 고르면 부른다.
    public event Action<ActionKind>? Run;
    public event Action? OpenSettings;
    public event Action? Quit;

    /// 메뉴를 열 때마다 지금 단축키를 묻는다.
    public Func<ActionKind, Shortcut?> ShortcutOf { get; set; } = _ => null;

    public Tray()
    {
        int size = Math.Max(16, Native.GetSystemMetrics(49 /* SM_CXSMICON */));
        using (var stream = typeof(Tray).Assembly.GetManifestResourceStream("AppIcon.ico")!)
            image = new Icon(stream, new Size(size, size));
        menu = new ContextMenuStrip { ShowImageMargin = false, Font = new Font("Segoe UI", 9.5f) };
        menu.Opening += (_, _) => Build();
        icon = new NotifyIcon { Icon = image, Text = "Tacked", ContextMenuStrip = menu, Visible = true };
        icon.MouseUp += (_, e) => { if (e.Button == MouseButtons.Left) ShowMenu(); };
        icon.BalloonTipClicked += (_, _) => { var a = balloonClick; balloonClick = null; a?.Invoke(); };
        icon.BalloonTipClosed += (_, _) => balloonClick = null;
        Build();
    }

    /// 메뉴: 캡처, 화면 전체, 지연 캡처, 글자 추출 | 녹화(녹화 중이면 일시정지·이어서, 멈추고 저장) | 핀 모두 닫기 | 설정… | 종료.
    void Build()
    {
        menu.Items.Clear();
        var rec = Recorder.Current;
        foreach (var a in Actions.MenuOrder)
        {
            var kind = a;
            if (a == ActionKind.Record && rec != null)
            {
                double t = rec.Elapsed;
                menu.Items.Add(new ToolStripMenuItem(rec.Paused ? RecordText.TrayResume(t) : RecordText.TrayPause(t), null, (_, _) => Recorder.Current?.TogglePause()));
                var stop = new ToolStripMenuItem(RecordText.TrayStop, null, (_, _) => Recorder.Current?.Stop());
                if (ShortcutOf(a) is { } rs) stop.ShortcutKeyDisplayString = rs.Display;
                menu.Items.Add(stop);
                continue;
            }
            var item = new ToolStripMenuItem(MenuName(a), null, (_, _) => Run?.Invoke(kind));
            if (ShortcutOf(a) is { } s) item.ShortcutKeyDisplayString = s.Display;
            menu.Items.Add(item);
            if (a == ActionKind.Ocr) menu.Items.Add(new ToolStripSeparator());
        }
        if (Pins.Count > 0)
        {
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(new ToolStripMenuItem(PinText.CloseAllCount(Pins.Count), null, (_, _) => Pins.CloseAll()));
        }
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem(T("설정…", "Settings…"), null, (_, _) => OpenSettings?.Invoke()));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem(T("Tacked 종료", "Quit Tacked"), null, (_, _) => Quit?.Invoke()));
    }

    /// 트레이 메뉴는 짧은 이름을 쓴다.
    static string MenuName(ActionKind a) => a switch
    {
        ActionKind.Capture => T("캡처", "Capture"),
        ActionKind.FullScreen => T("화면 전체", "Full Screen"),
        ActionKind.Delayed => T("지연 캡처", "Delayed Capture"),
        ActionKind.Ocr => T("글자 추출", "Extract Text"),
        _ => T("녹화", "Record"),
    };

    /// 왼쪽 클릭에도 오른쪽 클릭과 같은 자리·같은 방식으로 메뉴를 연다(메뉴 밖을 누르면 닫히게).
    void ShowMenu()
    {
        var m = typeof(NotifyIcon).GetMethod("ShowContextMenu", BindingFlags.Instance | BindingFlags.NonPublic);
        if (m != null) m.Invoke(icon, null);
        else menu.Show(Cursor.Position);
    }

    /// 트레이 알림. 누르면 onClick 을 부른다.
    public void Notify(string title, string text, bool warning = false, Action? onClick = null)
    {
        Log.Write($"notify: {title} | {text.Replace('\n', ' ')}");
        balloonClick = onClick;
        icon.ShowBalloonTip(8000, title, text, warning ? ToolTipIcon.Warning : ToolTipIcon.None);
    }

    public void Dispose()
    {
        icon.Visible = false;
        icon.Dispose();
        menu.Dispose();
        image.Dispose();
    }
}
