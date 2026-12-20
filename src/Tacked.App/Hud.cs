// 화면 가운데 아래에 잠깐 뜨는 검은 알림(맥의 HUD). 누르거나 포커스를 가져가지 않는다.
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using static Tacked.App.Native;

namespace Tacked.App;

sealed class Hud : Window
{
    static Hud? shared;
    readonly TextBlock text;
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(1.5) };

    /// 마지막으로 보인 글. 시험에서 읽는다.
    public static string? LastText { get; private set; }

    Hud()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Focusable = false;
        SizeToContent = SizeToContent.WidthAndHeight;
        Title = "Tacked HUD";
        text = new TextBlock
        {
            Foreground = Brushes.White, FontSize = 14, TextAlignment = TextAlignment.Center,
            FontFamily = new FontFamily("Segoe UI, Malgun Gothic"), MaxWidth = 520, TextWrapping = TextWrapping.Wrap,
        };
        Content = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0xBF, 0, 0, 0)), CornerRadius = new CornerRadius(10),
            Padding = new Thickness(18, 10, 18, 10), Child = text,
        };
        timer.Tick += (_, _) => { timer.Stop(); Hide(); };
        SourceInitialized += (_, _) =>
        {
            var h = new WindowInteropHelper(this).Handle;
            AddExStyle(h, WS_EX_TRANSPARENT | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW);
            // 캡처 제외(WDA_EXCLUDEFROMCAPTURE)는 걸지 않는다. 걸면 크롬 원격 데스크톱·화면 공유로 보는 사람에게 안 보인다.
            // 캡처에 안 찍히게 하는 일은 캡처하는 쪽이 찍기 전에 이 창을 숨겨서 한다.
        };
    }

    public static void Show(string message, double seconds = 1.5)
    {
        LastText = message;
        Log.Write("hud: " + message);
        shared ??= new Hud();
        shared.Present(message, seconds);
    }

    /// 캡처하기 직전에 바로 숨긴다(찍히지 않게).
    public static void HideNow()
    {
        if (shared == null) return;
        shared.timer.Stop();
        shared.Hide();
    }

    void Present(string message, double seconds)
    {
        timer.Interval = TimeSpan.FromSeconds(seconds);
        text.Text = message;
        Opacity = 0;
        base.Show();
        UpdateLayout();
        Place();
        Opacity = 1;
        timer.Stop();
        timer.Start();
    }

    /// 마우스가 있는 화면의 작업 영역에서 가운데, 아래에서 18% 높이에 둔다. 화면마다 배율이 달라 물리 픽셀로 놓는다.
    void Place()
    {
        var h = new WindowInteropHelper(this).Handle;
        var screen = System.Windows.Forms.Screen.FromPoint(System.Windows.Forms.Cursor.Position).WorkingArea;
        GetWindowRect(h, out var r);
        int w = r.Right - r.Left, ht = r.Bottom - r.Top;
        int x = screen.Left + (screen.Width - w) / 2;
        int y = screen.Bottom - (int)(screen.Height * 0.18) - ht / 2;
        SetWindowPos(h, HWND_TOPMOST, x, y, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE);
    }
}
