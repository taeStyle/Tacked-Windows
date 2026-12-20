// 화면 정보와 화면 찍기. 앱이 Per-Monitor V2 라서 여기 좌표는 모두 물리 픽셀이다.
// 찍기는 GDI BitBlt(Graphics.CopyFromScreen)로 한다. DWM 이 합성한 화면이 그대로 찍힌다.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Text;
using Tacked.Core;
using static Tacked.App.Native;

namespace Tacked.App;

static class ScreenGrab
{
    /// 모니터마다의 영역. 주 모니터가 먼저다.
    public static PxRect[] Monitors()
    {
        var all = System.Windows.Forms.Screen.AllScreens;
        var list = new List<PxRect>();
        foreach (var s in all) if (s.Primary) list.Add(ToPx(s.Bounds));
        foreach (var s in all) if (!s.Primary) list.Add(ToPx(s.Bounds));
        return [.. list];
    }

    public static (int X, int Y) Cursor()
    {
        GetCursorPos(out var p);
        return (p.X, p.Y);
    }

    static PxRect ToPx(Rectangle r) => new(r.X, r.Y, r.Width, r.Height);

    /// 사각형 안의 화면을 찍는다. 화면 밖이나 모니터 사이 빈 곳은 검게 나온다.
    public static Bitmap Grab(PxRect r)
    {
        var b = new Bitmap(r.W, r.H, PixelFormat.Format24bppRgb);
        using var g = Graphics.FromImage(b);
        g.CopyFromScreen(r.X, r.Y, 0, 0, new Size(r.W, r.H), CopyPixelOperation.SourceCopy);
        return b;
    }

    /// 우리 창을 숨긴 뒤 화면이 다시 합성될 때까지 기다린다. 숨긴 창이 찍히지 않게 한다.
    public static void WaitForCompose()
    {
        DwmFlush();
        DwmFlush();
    }

    static readonly HashSet<string> Skip = ["Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd"];

    /// 지금 보이는 보통 창들(물리 픽셀, 그림자 뺀 테두리). 앞에 있는 창부터. 우리 창, 숨긴 창, 바탕 화면, 작업 표시줄은 뺀다.
    public static List<PxRect> Windows()
    {
        uint me = (uint)Environment.ProcessId;
        var list = new List<PxRect>();
        var cls = new StringBuilder(64);
        EnumWindows((h, _) =>
        {
            if (!IsWindowVisible(h) || IsIconic(h)) return true;
            GetWindowThreadProcessId(h, out var pid);
            if (pid == me) return true;
            long ex = GetWindowLongPtr(h, GWL_EXSTYLE).ToInt64();
            if ((ex & WS_EX_TOOLWINDOW) != 0) return true;
            if (DwmGetWindowAttribute(h, DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0) return true;
            cls.Clear();
            GetClassName(h, cls, cls.Capacity);
            if (Skip.Contains(cls.ToString())) return true;
            if (DwmGetWindowAttribute(h, DWMWA_EXTENDED_FRAME_BOUNDS, out RECT r, System.Runtime.InteropServices.Marshal.SizeOf<RECT>()) != 0
                && !GetWindowRect(h, out r)) return true;
            var px = new PxRect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
            if (px.W > 40 && px.H > 40) list.Add(px);
            return true;
        }, IntPtr.Zero);
        return list;
    }
}
