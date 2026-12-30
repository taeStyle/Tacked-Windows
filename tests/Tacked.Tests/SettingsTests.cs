using Tacked.Core;

namespace Tacked.Tests;

public sealed class SettingsTests : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), "Tacked.Tests." + Guid.NewGuid().ToString("N"));
    string FilePath => Path.Combine(dir, "settings.json");

    public void Dispose()
    {
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
    }

    [Fact]
    public void Defaults_match_the_mac_version()
    {
        var s = new AppSettings();
        Assert.Equal(LangChoice.Auto, s.Language);
        Assert.Equal(AfterCapture.Toolbar, s.After);
        Assert.False(s.FreezeScreen);
        Assert.False(s.HideEditNotice);
        Assert.Equal(ImageFormat.Png, s.Format);
        Assert.Equal(3, s.Delay);
        Assert.True(s.SystemAudio);
        Assert.False(s.Microphone);
        Assert.True(s.ShowClicks);
        Assert.Equal(30, s.Fps);
        Assert.True(s.RevealWhenDone);
        Assert.Equal(Shortcut.Parse("Ctrl+Alt+A"), s.GetShortcut(ActionKind.Capture));
        Assert.Equal(Shortcut.Parse("Ctrl+Alt+W"), s.GetShortcut(ActionKind.Record));
        Assert.Null(s.GetShortcut(ActionKind.FullScreen));
        Assert.Null(s.GetShortcut(ActionKind.Delayed));
        Assert.Null(s.GetShortcut(ActionKind.Ocr));
        Assert.EndsWith(Path.Combine("Tacked"), s.SaveFolder);
    }

    [Fact]
    public void SetShortcut_keeps_cleared_keys_and_forgets_defaults()
    {
        var s = new AppSettings();
        s.SetShortcut(ActionKind.Capture, null);
        Assert.Equal("", s.Shortcuts[ActionKind.Capture]);
        Assert.Null(s.GetShortcut(ActionKind.Capture)); // 지운 것은 기본값으로 돌아오지 않는다

        s.SetShortcut(ActionKind.Capture, Actions.Standard(ActionKind.Capture));
        Assert.False(s.Shortcuts.ContainsKey(ActionKind.Capture));
        Assert.Equal(Shortcut.Parse("Ctrl+Alt+A"), s.GetShortcut(ActionKind.Capture));

        var f9 = Shortcut.Parse("Ctrl+Alt+F9");
        s.SetShortcut(ActionKind.Ocr, f9);
        Assert.Equal("Ctrl+Alt+F9", s.Shortcuts[ActionKind.Ocr]);
        Assert.Equal(f9, s.GetShortcut(ActionKind.Ocr));
    }

    [Fact]
    public void UsedBy_finds_other_actions_only()
    {
        var s = new AppSettings();
        var a = Shortcut.Parse("Ctrl+Alt+A")!;
        Assert.Equal(ActionKind.Capture, s.UsedBy(a, ActionKind.Record));
        Assert.Null(s.UsedBy(a, ActionKind.Capture));
        Assert.Null(s.UsedBy(Shortcut.Parse("Ctrl+Alt+Q")!, ActionKind.Record));
    }

    [Fact]
    public void Save_and_load_round_trip()
    {
        var store = new SettingsStore(FilePath);
        var s = new AppSettings { Language = LangChoice.En, After = AfterCapture.CopyAndSave, Format = ImageFormat.Jpg, Delay = 10, Fps = 60, Microphone = true, Welcomed = true, HideEditNotice = true };
        s.SetShortcut(ActionKind.Record, null);
        s.SetShortcut(ActionKind.FullScreen, Shortcut.Parse("Ctrl+Shift+F1"));
        store.Save(s);
        Assert.False(File.Exists(FilePath + ".tmp"));
        Assert.Contains("\"CopyAndSave\"", File.ReadAllText(FilePath)); // enum 은 글로 적는다

        var back = store.Load();
        Assert.Equal(LangChoice.En, back.Language);
        Assert.Equal(AfterCapture.CopyAndSave, back.After);
        Assert.Equal(ImageFormat.Jpg, back.Format);
        Assert.Equal(10, back.Delay);
        Assert.Equal(60, back.Fps);
        Assert.True(back.Microphone);
        Assert.True(back.Welcomed);
        Assert.True(back.HideEditNotice);
        Assert.Null(back.GetShortcut(ActionKind.Record));
        Assert.Equal(Shortcut.Parse("Ctrl+Shift+F1"), back.GetShortcut(ActionKind.FullScreen));
        Assert.Equal(Shortcut.Parse("Ctrl+Alt+A"), back.GetShortcut(ActionKind.Capture));
    }

    [Fact]
    public void Load_survives_missing_or_broken_files()
    {
        var store = new SettingsStore(FilePath);
        Assert.Equal(3, store.Load().Delay); // 없음

        Directory.CreateDirectory(dir);
        File.WriteAllText(FilePath, "{ not json");
        Assert.Equal(AfterCapture.Toolbar, store.Load().After);
    }

    [Fact]
    public void Load_normalizes_odd_values()
    {
        Directory.CreateDirectory(dir);
        File.WriteAllText(FilePath, """
            { "Delay": 7, "Fps": 24, "Shortcuts": { "Capture": "Shift+A", "Record": "", "Ocr": "Ctrl+Alt+O" } }
            """);
        var s = new SettingsStore(FilePath).Load();
        Assert.Equal(3, s.Delay);
        Assert.Equal(30, s.Fps);
        Assert.Equal(Shortcut.Parse("Ctrl+Alt+A"), s.GetShortcut(ActionKind.Capture)); // 쓸 수 없는 키는 버리고 기본값
        Assert.Null(s.GetShortcut(ActionKind.Record));                                  // 지운 것은 그대로
        Assert.Equal(Shortcut.Parse("Ctrl+Alt+O"), s.GetShortcut(ActionKind.Ocr));
    }
}
