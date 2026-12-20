// 로그인할 때 열기. HKCU 의 Run 키만 쓴다(관리자 권한 없음). 쓱싹과 같은 방식.
using System;
using Microsoft.Win32;

namespace Tacked.App;

static class LaunchAtLogin
{
    const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run", Name = "Tacked";
    static string Command => $"\"{Environment.ProcessPath}\" --background";

    public static bool Enabled
    {
        get
        {
            using var k = Registry.CurrentUser.OpenSubKey(Key);
            return k?.GetValue(Name) is string s && s.Length > 0;
        }
        set
        {
            using var k = Registry.CurrentUser.CreateSubKey(Key);
            if (value) k.SetValue(Name, Command); else k.DeleteValue(Name, false);
        }
    }

    /// exe 를 옮겼으면 등록된 경로를 지금 위치로 고친다.
    public static void Refresh()
    {
        try { if (Enabled) Enabled = true; } catch (Exception e) { Log.Write("launch at login refresh: " + e.Message); }
    }
}
