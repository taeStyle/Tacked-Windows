// 물리 픽셀 사각형 하나를 정확히 덮는 투명한 창. 고르는 화면, 편집 화면, 녹화 준비·테두리 창이 쓴다.
// 배율이 다른 모니터에 걸쳐도 WPF 가 크기를 바꾸지 못하게 WM_WINDOWPOSCHANGING 에서 늘 이 자리로 되돌린다.
using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Tacked.Core;
using static Tacked.App.Native;

namespace Tacked.App;

class ScreenWindow : Window
{
    internal PxRect Bounds { get; private set; }
    readonly bool clickThrough;

    public ScreenWindow(PxRect bounds, bool clickThrough = false)
    {
        Bounds = bounds;
        this.clickThrough = clickThrough;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = -32000; Top = -32000; Width = 200; Height = 200;   // 자리는 물리 픽셀로 다시 놓는다
        Title = "Tacked";
        SourceInitialized += (_, _) =>
        {
            AddExStyle(Handle, WS_EX_TOOLWINDOW | (clickThrough ? WS_EX_TRANSPARENT | WS_EX_NOACTIVATE : 0));
            HwndSource.FromHwnd(Handle).AddHook(Hold);
            Place();
        };
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(Place, DispatcherPriority.Send);
    }

    internal IntPtr Handle => new WindowInteropHelper(this).Handle;

    /// 이 창의 배율(물리 픽셀 / WPF 단위).
    internal double K => VisualTreeHelper.GetDpi(this).DpiScaleX;

    internal void MoveTo(PxRect b)
    {
        Bounds = b;
        Place();
    }

    void Place()
    {
        if (Handle != IntPtr.Zero) SetWindowPos(Handle, HWND_TOPMOST, Bounds.X, Bounds.Y, Bounds.W, Bounds.H, SWP_NOACTIVATE);
    }

    /// 물리 픽셀 → 이 창 안의 WPF 좌표.
    internal Point ToLocal(double x, double y) => new((x - Bounds.X) / K, (y - Bounds.Y) / K);

    internal Rect ToLocal(PxRect r) => new((r.X - Bounds.X) / K, (r.Y - Bounds.Y) / K, r.W / K, r.H / K);

    const int WM_WINDOWPOSCHANGING = 0x0046;
    const uint SWP_NOSIZE_ = 0x0001, SWP_NOMOVE = 0x0002;

    IntPtr Hold(IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool handled)
    {
        if (msg == WM_WINDOWPOSCHANGING)
        {
            var p = Marshal.PtrToStructure<WINDOWPOS>(l);
            p.x = Bounds.X; p.y = Bounds.Y; p.cx = Bounds.W; p.cy = Bounds.H;
            p.flags &= ~(SWP_NOSIZE_ | SWP_NOMOVE);
            Marshal.StructureToPtr(p, l, false);
        }
        return IntPtr.Zero;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct WINDOWPOS
    {
        public IntPtr hwnd, hwndInsertAfter;
        public int x, y, cx, cy;
        public uint flags;
    }
}
