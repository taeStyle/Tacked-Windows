// 설정. %APPDATA%\Tacked\settings.json 에 둔다. 기본값은 맥 버전과 같다.
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Tacked.Core;

/// 영역을 고른 뒤 할 일.
public enum AfterCapture { Toolbar, Copy, Save, CopyAndSave }

public enum ImageFormat { Png, Jpg }

public sealed class AppSettings
{
    public LangChoice Language { get; set; } = LangChoice.Auto;

    /// 동작마다 단축키 글("Ctrl+Alt+A"). 없으면 기본값을 쓰고, 빈 글이면 사용자가 지운 것이다.
    public Dictionary<ActionKind, string> Shortcuts { get; set; } = [];

    // 캡처
    public AfterCapture After { get; set; } = AfterCapture.Toolbar;
    public bool FreezeScreen { get; set; }
    public ImageFormat Format { get; set; } = ImageFormat.Png;
    /// 저장할 폴더. 비어 있으면 사진\Tacked.
    public string? Folder { get; set; }
    /// 지연 캡처 초(3, 5, 10)
    public int Delay { get; set; } = 3;
    /// 마지막으로 고른 영역(물리 픽셀). 캡처 중 D 로 다시 찍는다.
    public PxRect? LastArea { get; set; }

    /// 편집을 시작할 때 뜨는 저장 안내를 "앞으로 보지 않기"로 껐는지.
    public bool HideEditNotice { get; set; }

    // 녹화
    public bool SystemAudio { get; set; } = true;
    public bool Microphone { get; set; }
    public bool ShowClicks { get; set; } = true;
    public int Fps { get; set; } = 30;
    public bool RevealWhenDone { get; set; } = true;

    /// 처음 켰을 때 알림 영역 안내를 한 번 보였는지.
    public bool Welcomed { get; set; }

    public static readonly int[] Delays = [3, 5, 10];
    public static readonly int[] FrameRates = [30, 60];

    public Shortcut? GetShortcut(ActionKind a) =>
        Shortcuts.TryGetValue(a, out var s) ? Shortcut.Parse(s) : Actions.Standard(a);

    /// null 이면 지운다. 지운 것은 빈 글로 남겨 기본값이 되살아나지 않게 한다.
    public void SetShortcut(ActionKind a, Shortcut? s)
    {
        if (s == Actions.Standard(a)) Shortcuts.Remove(a);
        else Shortcuts[a] = s?.Display ?? "";
    }

    /// 그 단축키를 이미 쓰는 다른 동작. 없으면 null.
    public ActionKind? UsedBy(Shortcut s, ActionKind except)
    {
        foreach (var a in Actions.All)
            if (a != except && GetShortcut(a) == s) return a;
        return null;
    }

    [JsonIgnore] public string SaveFolder => string.IsNullOrWhiteSpace(Folder) ? DefaultFolder : Folder;

    public static string DefaultFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Tacked");

    /// 손으로 고친 설정 파일에 엉뚱한 값이 있으면 기본값으로 되돌린다.
    public void Normalize()
    {
        if (!Delays.Contains(Delay)) Delay = 3;
        if (!FrameRates.Contains(Fps)) Fps = 30;
        if (!Enum.IsDefined(After)) After = AfterCapture.Toolbar;
        if (!Enum.IsDefined(Format)) Format = ImageFormat.Png;
        if (!Enum.IsDefined(Language)) Language = LangChoice.Auto;
        if (LastArea is { IsEmpty: true }) LastArea = null;
        foreach (var (a, s) in Shortcuts.ToList())
            if (!Enum.IsDefined(a) || (s.Length > 0 && Shortcut.Parse(s) == null)) Shortcuts.Remove(a);
    }
}

public sealed class SettingsStore(string path)
{
    public string Path { get; } = path;

    public static string DefaultPath =>
        System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Tacked", "settings.json");

    static readonly JsonSerializerOptions Opt = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    public AppSettings Load()
    {
        AppSettings s;
        try { s = File.Exists(Path) ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(Path), Opt) ?? new() : new(); }
        catch { s = new(); }
        s.Shortcuts ??= [];
        s.Normalize();
        return s;
    }

    /// 쓰다가 꺼져도 망가지지 않게 옆에 쓰고 바꿔 끼운다.
    public void Save(AppSettings s)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
        var tmp = Path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(s, Opt));
        File.Move(tmp, Path, true);
    }
}
