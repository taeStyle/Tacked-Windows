// 전역 단축키. RegisterHotKey 로 동작마다 등록하고, 보이지 않는 메시지 창으로 받는다.
using System;
using System.Collections.Generic;
using System.Windows.Interop;
using Tacked.Core;
using static Tacked.App.Native;

namespace Tacked.App;

sealed class HotKeys : IDisposable
{
    /// 시험할 때 FindWindowEx(HWND_MESSAGE, …, "Tacked hotkeys")로 찾는 이름.
    public const string WindowName = "Tacked hotkeys";
    const int BaseId = 0x5441; // 'TA' + 동작 번호

    readonly HwndSource source;
    readonly Dictionary<int, ActionKind> registered = [];
    readonly Dictionary<int, Action> grabbed = [];
    const int GrabBaseId = 0x5500; // + 가상 키 코드

    /// 등록에 실패한(다른 앱이 이미 쓰는) 동작과 그 키.
    public List<(ActionKind Action, Shortcut Key)> Failed { get; } = [];
    public bool IsFailed(ActionKind a) => Failed.Exists(f => f.Action == a);

    public event Action<ActionKind>? Pressed;

    public HotKeys()
    {
        source = new HwndSource(new HwndSourceParameters(WindowName) { ParentWindow = new IntPtr(-3) }); // HWND_MESSAGE
        source.AddHook(WndProc);
    }

    public void RegisterAll(AppSettings s)
    {
        UnregisterAll();
        Failed.Clear();
        foreach (var a in Actions.All)
        {
            if (s.GetShortcut(a) is not { } key) continue;
            int id = BaseId + (int)a;
            if (RegisterHotKey(source.Handle, id, key.Mods | MOD_NOREPEAT, key.Vk))
            {
                registered[id] = a;
                Log.Write($"hotkey {a} {key.Display} ok");
            }
            else
            {
                Failed.Add((a, key));
                Log.Write($"hotkey {a} {key.Display} failed: {System.Runtime.InteropServices.Marshal.GetLastWin32Error()}");
            }
        }
    }

    /// 설정에서 새 키를 받는 동안에는 지금 단축키가 먼저 먹지 않게 모두 푼다.
    public void UnregisterAll()
    {
        foreach (var id in registered.Keys) UnregisterHotKey(source.Handle, id);
        registered.Clear();
    }

    /// 고르는 화면이 떠 있는 동안 Esc·Space·D 같은 키를 잠깐 붙잡는다. 창에 포커스가 없어도 키가 먹게 한다.
    public void Grab(uint vk, Action act)
    {
        int id = GrabBaseId + (int)vk;
        if (grabbed.ContainsKey(id)) { grabbed[id] = act; return; }
        if (RegisterHotKey(source.Handle, id, MOD_NOREPEAT, vk)) grabbed[id] = act;
        else Log.Write($"grab {vk:X2} failed: {System.Runtime.InteropServices.Marshal.GetLastWin32Error()}");
    }

    public void ReleaseGrabs()
    {
        foreach (var id in grabbed.Keys) UnregisterHotKey(source.Handle, id);
        grabbed.Clear();
    }

    IntPtr WndProc(IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool handled)
    {
        if (msg == WM_HOTKEY && registered.TryGetValue(w.ToInt32(), out var a))
        {
            handled = true;
            Pressed?.Invoke(a);
        }
        else if (msg == WM_HOTKEY && grabbed.TryGetValue(w.ToInt32(), out var act))
        {
            handled = true;
            act();
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        UnregisterAll();
        ReleaseGrabs();
        source.Dispose();
    }
}
