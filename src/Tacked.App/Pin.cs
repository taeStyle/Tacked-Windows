// 4단계 핀(맥 Pin.swift). 찍은 그림을 다른 창 위에 띄워 둔다.
// 끌어서 옮기고, 휠로 크기를 바꾸고(왼쪽 위 고정), 두 번 누르거나 Esc 로 닫는다. 오른쪽 클릭은 메뉴.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Tacked.Core;
using static Tacked.App.Native;
using Bitmap = System.Drawing.Bitmap;

namespace Tacked.App;

static class Pins
{
    internal static readonly List<PinWindow> Open_ = [];

    public static int Count => Open_.Count;

    /// 그림을 물리 좌표 (x, y) 에 띄운다. 그림은 핀이 맡는다.
    public static void Open(Bitmap img, int x, int y)
    {
        var w = new PinWindow(img, x, y);
        Open_.Add(w);
        w.Closed += (_, _) => Open_.Remove(w);
        Log.Write($"pinned {img.Width}x{img.Height}");
        w.Show();
        w.Activate();
    }

    public static void CloseAll()
    {
        foreach (var w in Open_.ToArray()) w.Close();
    }
}

sealed class PinWindow : Window
{
    readonly Bitmap image;
    readonly int px, py;
    readonly double scale0;   // 띄운 화면의 배율(그림 픽셀 / WPF 단위)
    double zoom = 1;
    readonly Image view;

    public PinWindow(Bitmap img, int x, int y)
    {
        image = img;
        px = x;
        py = y;
        scale0 = ScaleAt(x + img.Width / 2, y + img.Height / 2);
        Title = "Tacked pin";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        Topmost = true;
        ShowInTaskbar = false;
        SizeToContent = SizeToContent.Manual;
        ToolTip = PinText.Tip;
        ToolTipService.SetInitialShowDelay(this, 1200);
        view = new Image { Source = Editor.ToSource(img), Stretch = Stretch.Fill };
        RenderOptions.SetBitmapScalingMode(view, BitmapScalingMode.HighQuality);
        Content = new Border
        {
            BorderBrush = HudKit.Frozen(Color.FromArgb(0x59, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            Child = view,
        };
        Resize();
        SourceInitialized += (_, _) =>
        {
            var h = new WindowInteropHelper(this).Handle;
            AddExStyle(h, WS_EX_TOOLWINDOW);
            SetWindowPos(h, HWND_TOPMOST, px, py, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE);
        };
        MouseLeftButtonDown += (_, e) =>
        {
            if (e.ClickCount == 2) { Close(); return; }
            try { DragMove(); } catch (InvalidOperationException) { }
        };
        MouseWheel += (_, e) => { zoom = PinMath.Zoom(zoom, e.Delta); Resize(); };
        KeyDown += OnKey;
        MouseRightButtonUp += (_, e) => { e.Handled = true; ShowMenu(); };
        Closed += (_, _) => image.Dispose();
    }

    /// 크기는 WPF 단위로: 그림 픽셀 / 처음 배율 × 확대. 왼쪽 위는 그대로 둔다.
    void Resize()
    {
        Width = image.Width / scale0 * zoom + 2;
        Height = image.Height / scale0 * zoom + 2;
    }

    void OnKey(object sender, KeyEventArgs e)
    {
        bool ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        e.Handled = true;
        switch (e.Key)
        {
            case Key.Escape: Close(); break;
            case Key.W when ctrl: Close(); break;
            case Key.C when ctrl: Copy(); break;
            case Key.S when ctrl: Save(); break;
            case Key.T when !ctrl: ReadText(); break;
            case Key.D0 or Key.NumPad0: zoom = 1; Resize(); break;
            default: e.Handled = false; break;
        }
    }

    void Copy()
    {
        var msg = Output.Deliver(image, App.Current.Settings, copy: true, save: false);
        Hud.Show(msg);
    }

    void Save() => Hud.Show(Output.Deliver(image, App.Current.Settings, copy: false, save: true));

    void ReadText() => Ocr.Run((Bitmap)image.Clone());

    void ShowMenu()
    {
        var m = new ContextMenu();
        m.Items.Add(Item(PinText.Copy, Copy, "Ctrl+C"));
        m.Items.Add(Item(PinText.Save, Save, "Ctrl+S"));
        m.Items.Add(Item(PinText.Ocr, ReadText, "T"));
        m.Items.Add(new Separator());
        var opacity = new MenuItem { Header = PinText.Opacity };
        foreach (var p in PinMath.Opacities)
        {
            double v = p / 100.0;
            var it = Item($"{p}%", () => Opacity = v);
            it.IsChecked = Math.Abs(Opacity - v) < 0.01;
            opacity.Items.Add(it);
        }
        m.Items.Add(opacity);
        m.Items.Add(Item(PinText.ActualSize, () => { zoom = 1; Resize(); }, "0"));
        m.Items.Add(new Separator());
        m.Items.Add(Item(PinText.Close, Close, "Esc"));
        if (Pins.Count >= 2) m.Items.Add(Item(PinText.CloseAllCount(Pins.Count), Pins.CloseAll));
        m.PlacementTarget = this;
        m.IsOpen = true;
    }

    static MenuItem Item(string header, Action click, string? gesture = null)
    {
        var it = new MenuItem { Header = header, InputGestureText = gesture ?? "" };
        it.Click += (_, _) => click();
        return it;
    }
}
