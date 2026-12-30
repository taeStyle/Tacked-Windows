// 설정 창. 맥의 설정 창과 같은 차례: 일반 → 단축키 → 캡처한 뒤 → 녹화.
// 화면은 코드로 만들고, 언어를 바꾸면 Render 로 다시 그린다.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;
using Tacked.Core;
using static Tacked.Core.L;

namespace Tacked.App;

sealed class SettingsWindow : Window
{
    readonly ScrollViewer scroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    /// 새 키를 받고 있는 동작. 없으면 null.
    ActionKind? recording;
    /// 단축키 칸 아래 안내(거절한 까닭 등).
    string? shortcutNote;

    static App App => App.Current;
    static AppSettings S => App.Settings;

    public SettingsWindow()
    {
        Width = 580;
        Height = 760;
        MinWidth = 480;
        MinHeight = 400;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FontFamily = (FontFamily)Application.Current.Resources["Font"];
        FontSize = 14;
        Icon = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/Assets/AppIcon.png"));
        Content = scroll;
        PreviewKeyDown += OnKey;
        Deactivated += (_, _) => { if (recording != null) StopRecording(); };
        Closed += (_, _) => { if (recording != null) StopRecording(render: false); };
        Render();
    }

    public void Render()
    {
        Title = T("Tacked 설정", "Tacked Settings");
        double offset = scroll.VerticalOffset;
        var page = new StackPanel { Margin = new Thickness(24, 16, 24, 24) };

        // ---------- 일반 ----------
        page.Children.Add(Header(T("일반", "General")));
        var login = Switch(SafeLoginEnabled(), on =>
        {
            try { LaunchAtLogin.Enabled = on; Log.Write($"launch at login {on}"); }
            catch (Exception e) { Log.Write("launch at login failed: " + e.Message); }
            Render();
        });
        var lang = Pick([LangChoice.Auto, LangChoice.Ko, LangChoice.En], S.Language, L.Name, c =>
        {
            S.Language = c;
            Choice = c;
            App.Save();
            Log.Write($"language {c}");
            Dispatcher.BeginInvoke(App.Relabel);
        });
        page.Children.Add(Card(
            Row(T("로그인할 때 열기", "Open at login"), null, login),
            Row(T("언어", "Language"), null, lang)));

        // ---------- 단축키 ----------
        page.Children.Add(Header(T("단축키", "Shortcuts")));
        var rows = new List<UIElement>();
        foreach (var a in Actions.All) rows.Add(ShortcutRow(a));
        page.Children.Add(Card([.. rows]));
        page.Children.Add(Caption(shortcutNote ?? T("Ctrl, Alt 가운데 하나와 함께 눌러요. Esc를 누르면 그만둬요.",
                                                    "Use Ctrl or Alt with another key. Press Esc to cancel."), shortcutNote != null));

        // ---------- 캡처한 뒤 ----------
        page.Children.Add(Header(T("캡처한 뒤", "After Capture")));
        var after = Pick([AfterCapture.Toolbar, AfterCapture.Copy, AfterCapture.Save, AfterCapture.CopyAndSave], S.After, AfterName,
            v => { S.After = v; App.Save(); });
        var freeze = Switch(S.FreezeScreen, on => { S.FreezeScreen = on; App.Save(); Render(); });
        var format = Pick([ImageFormat.Png, ImageFormat.Jpg], S.Format, f => f == ImageFormat.Png ? "PNG" : "JPG",
            v => { S.Format = v; App.Save(); });
        var change = new Button { Content = T("바꾸기…", "Change…"), Margin = new Thickness(8, 0, 0, 0) };
        change.Click += (_, _) => PickFolder();
        var folder = new StackPanel { Orientation = Orientation.Horizontal };
        folder.Children.Add(new TextBlock
        {
            Text = S.SaveFolder, VerticalAlignment = VerticalAlignment.Center, MaxWidth = 230,
            TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = S.SaveFolder,
        });
        folder.Children.Add(change);
        var delay = Pick(AppSettings.Delays, S.Delay, d => T($"{d}초", $"{d} s"), v => { S.Delay = v; App.Save(); });
        page.Children.Add(Card(
            Row(T("영역을 고르면", "When you pick an area"),
                S.After == AfterCapture.Toolbar ? T("고른 영역은 바로 복사돼요. 편집한 뒤에는 Ctrl+S로 저장하고 복사하거나, Enter로 복사만 해요. 표시 도구는 숫자 키 1–6으로 골라요.",
                                                    "The area is copied right away. After editing, Ctrl+S saves and copies, Enter only copies. Number keys 1–6 pick a markup tool.") : null, after),
            Row(T("고르는 동안 화면 멈추기", "Freeze the screen while picking"),
                S.FreezeScreen ? T("단축키를 누른 순간의 화면을 찍어요. 영상은 멈춘 채로 보여요.",
                                   "Captures the screen at the moment you press the shortcut. Videos stay paused.")
                               : T("영상도 계속 움직이고, 손을 뗀 순간의 화면을 찍어요.",
                                   "Videos keep playing, and the screen is captured when you let go."), freeze),
            Row(T("형식", "Format"), null, format),
            Row(T("저장할 곳", "Save to"), null, folder),
            Row(T("지연 캡처", "Delayed capture"), null, delay)));

        // ---------- 녹화 ----------
        page.Children.Add(Header(T("녹화", "Recording")));
        var rec = S.GetShortcut(ActionKind.Record)?.Display;
        page.Children.Add(Card(
            Row(T("시스템 소리 녹음", "Record system audio"), null, Switch(S.SystemAudio, on => { S.SystemAudio = on; App.Save(); })),
            Row(T("마이크 녹음", "Record microphone"), null, Switch(S.Microphone, on => { S.Microphone = on; App.Save(); })),
            Row(T("마우스 클릭 표시", "Show mouse clicks"), null, Switch(S.ShowClicks, on => { S.ShowClicks = on; App.Save(); })),
            Row(T("초당 프레임", "Frames per second"), null, Pick(AppSettings.FrameRates, S.Fps, f => f.ToString(), v => { S.Fps = v; App.Save(); })),
            Row(T("끝나면 파일 탐색기에서 보여 주기", "Show in File Explorer when done"), null,
                Switch(S.RevealWhenDone, on => { S.RevealWhenDone = on; App.Save(); }))));
        page.Children.Add(Caption(rec != null
            ? T($"단축키({rec})로 영역을 고르고 Enter를 누르면 바로 시작해요. 알림 영역 아이콘이나 같은 단축키로 멈춰요. MP4로 저장해요.",
                $"Pick an area with {rec} and press Enter to start. Stop from the notification area icon or with {rec} again. Saves as MP4.")
            : T("영역을 고르고 Enter를 누르면 바로 시작해요. 알림 영역 아이콘으로 멈춰요. MP4로 저장해요.",
                "Pick an area and press Enter to start. Stop from the notification area icon. Saves as MP4."), false));

        scroll.Content = page;
        scroll.UpdateLayout();
        scroll.ScrollToVerticalOffset(offset);
    }

    // ---------- 단축키 줄 ----------

    UIElement ShortcutRow(ActionKind a)
    {
        var key = S.GetShortcut(a);
        bool isRecording = recording == a;
        var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

        if (App.HotKeys.IsFailed(a) && !isRecording)
        {
            var why = T("이 단축키를 등록하지 못했어요. 다른 앱이 쓰고 있을 수 있어요.",
                        "Couldn't register this shortcut. Another app may be using it.");
            var warn = new TextBlock
            {
                Text = "\uE7BA", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 16,
                Foreground = new SolidColorBrush(Color.FromRgb(0xE8, 0xA1, 0x00)), VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0), Background = Brushes.Transparent, ToolTip = why,
            };
            AutomationProperties.SetName(warn, why);
            right.Children.Add(warn);
        }

        // 기본값 단추는 키 단추 왼쪽에 둬서, 줄마다 키 단추와 지우기 단추가 같은 자리에 오게 한다
        if (!isRecording && Actions.Standard(a) is { } std && key != std)
        {
            var reset = new Button { Content = T("기본값", "Default"), Margin = new Thickness(0, 0, 6, 0), ToolTip = std.Display };
            reset.Click += (_, _) => Apply(a, std);
            right.Children.Add(reset);
        }

        var button = new Button
        {
            MinWidth = 130,
            Content = isRecording ? T("키를 누르세요…", "Press keys…") : key?.Display ?? T("없음", "None"),
            ToolTip = T("눌러서 새 키 고르기", "Click to choose new keys"),
        };
        if (isRecording) button.SetResourceReference(Control.ForegroundProperty, "AccentTextFillColorPrimaryBrush");
        button.Click += (_, _) => { if (recording == a) StopRecording(); else StartRecording(a); };
        right.Children.Add(button);

        var clear = SmallButton("\uE711", T($"{Actions.Name(a)} 단축키 지우기", $"Clear shortcut for {Actions.Name(a)}"));
        clear.Click += (_, _) => Apply(a, null);
        clear.Visibility = !isRecording && key != null ? Visibility.Visible : Visibility.Hidden; // 자리는 남긴다
        right.Children.Add(clear);
        return Row(Actions.Name(a), null, right);
    }

    void StartRecording(ActionKind a)
    {
        recording = a;
        shortcutNote = null;
        App.HotKeys.UnregisterAll(); // 지금 단축키가 먼저 먹지 않게
        Render(); // 누른 단추가 이미 이 창에 있으니 포커스를 따로 가져오지 않는다
    }

    void StopRecording(bool render = true)
    {
        recording = null;
        App.HotKeys.RegisterAll(S);
        if (render) Render();
    }

    void OnKey(object sender, KeyEventArgs e)
    {
        if (recording is not { } a) return;
        e.Handled = true;
        var key = e.Key switch { Key.System => e.SystemKey, Key.ImeProcessed => e.ImeProcessedKey, _ => e.Key };
        var m = Keyboard.Modifiers;
        if (key == Key.Escape && m == ModifierKeys.None) { shortcutNote = null; StopRecording(); return; }
        uint vk = (uint)KeyInterop.VirtualKeyFromKey(key);
        if (Shortcut.IsModifierKey(vk)) return;
        uint mods = 0;
        if (m.HasFlag(ModifierKeys.Control)) mods |= Shortcut.Control;
        if (m.HasFlag(ModifierKeys.Alt)) mods |= Shortcut.Alt;
        if (m.HasFlag(ModifierKeys.Shift)) mods |= Shortcut.Shift;
        if (m.HasFlag(ModifierKeys.Windows)) mods |= Shortcut.Win;
        var s = new Shortcut(vk, mods);
        if (!s.IsUsable) { Reject(T("Ctrl이나 Alt와 함께 눌러 주세요.", "Press it together with Ctrl or Alt.")); return; }
        if (s.SystemUse is { } use) { Reject(T($"{s.Display}: Windows나 다른 앱이 '{use}'에 써요. 다른 키를 골라 주세요.",
                                                $"{s.Display} is used for “{use}”. Pick a different key.")); return; }
        if (S.UsedBy(s, a) is { } other) { Reject(T($"{s.Display}: 이미 '{Actions.Name(other)}'에 쓰고 있어요.",
                                                     $"{s.Display} is already used for “{Actions.Name(other)}”.")); return; }
        recording = null;
        Apply(a, s);
    }

    void Reject(string why)
    {
        shortcutNote = why;
        Log.Write("shortcut rejected: " + why);
        Render();
    }

    void Apply(ActionKind a, Shortcut? s)
    {
        shortcutNote = null;
        S.SetShortcut(a, s);
        App.Save();
        Log.Write($"shortcut {a} = {s?.Display ?? "(none)"}");
        recording = null;
        App.Reregister();
        Render();
    }

    // ---------- 그 밖 ----------

    void PickFolder()
    {
        var d = new Microsoft.Win32.OpenFolderDialog { Title = T("저장할 곳", "Save to"), InitialDirectory = S.SaveFolder };
        if (d.ShowDialog(this) == true)
        {
            S.Folder = d.FolderName;
            App.Save();
            Render();
        }
    }

    static bool SafeLoginEnabled()
    {
        try { return LaunchAtLogin.Enabled; } catch { return false; }
    }

    static string AfterName(AfterCapture a) => a switch
    {
        AfterCapture.Toolbar => T("툴바 보여 주기", "Show the toolbar"),
        AfterCapture.Copy => T("바로 복사", "Copy right away"),
        AfterCapture.Save => T("바로 저장", "Save right away"),
        _ => T("바로 복사하고 저장", "Copy and save right away"),
    };

    // ---------- 모양 ----------

    static TextBlock Header(string text) => new()
    {
        Text = text, FontSize = 14, FontWeight = FontWeights.SemiBold, Margin = new Thickness(4, 16, 0, 8),
    };

    static TextBlock Caption(string text, bool warn)
    {
        var t = new TextBlock { Text = text, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4, 6, 4, 0) };
        t.SetResourceReference(TextBlock.ForegroundProperty, warn ? "SystemFillColorCautionBrush" : "TextFillColorSecondaryBrush");
        return t;
    }

    static Border Card(params UIElement[] rows)
    {
        var stack = new StackPanel();
        for (int i = 0; i < rows.Length; i++)
        {
            if (i > 0)
            {
                var line = new Border { Height = 1, Margin = new Thickness(16, 0, 16, 0) };
                line.SetResourceReference(Border.BackgroundProperty, "DividerStrokeColorDefaultBrush");
                stack.Children.Add(line);
            }
            stack.Children.Add(rows[i]);
        }
        var card = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Child = stack };
        card.SetResourceReference(Border.BackgroundProperty, "CardBackgroundFillColorDefaultBrush");
        card.SetResourceReference(Border.BorderBrushProperty, "CardStrokeColorDefaultBrush");
        return card;
    }

    static Grid Row(string label, string? caption, UIElement control)
    {
        var g = new Grid { Margin = new Thickness(16, 10, 16, 10), MinHeight = 32 };
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) };
        left.Children.Add(new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap });
        if (caption != null)
        {
            var c = new TextBlock { Text = caption, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) };
            c.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
            left.Children.Add(c);
        }
        g.Children.Add(left);
        if (control is FrameworkElement fe) fe.VerticalAlignment = VerticalAlignment.Center;
        // 스위치·고르는 칸은 글이 없어 화면 읽기 프로그램이 무엇인지 모른다. 줄 이름을 붙인다.
        if (control is CheckBox or ComboBox) AutomationProperties.SetName(control, label);
        Grid.SetColumn(control, 1);
        g.Children.Add(control);
        return g;
    }

    static CheckBox Switch(bool on, Action<bool> changed)
    {
        var c = new CheckBox { IsChecked = on, Style = (Style)Application.Current.Resources["Switch"] };
        c.Checked += (_, _) => changed(true);
        c.Unchecked += (_, _) => changed(false);
        return c;
    }

    static ComboBox Pick<T>(IEnumerable<T> values, T current, Func<T, string> name, Action<T> changed)
    {
        var box = new ComboBox { MinWidth = 160 };
        foreach (var v in values)
        {
            var item = new ComboBoxItem { Content = name(v), Tag = v };
            box.Items.Add(item);
            if (EqualityComparer<T>.Default.Equals(v, current)) box.SelectedItem = item;
        }
        box.SelectionChanged += (_, _) => { if (box.SelectedItem is ComboBoxItem { Tag: T v }) changed(v); };
        return box;
    }

    static Button SmallButton(string glyph, string tip)
    {
        var b = new Button
        {
            Content = glyph, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 12,
            Width = 32, Margin = new Thickness(6, 0, 0, 0), ToolTip = tip,
        };
        AutomationProperties.SetName(b, tip);
        return b;
    }
}
