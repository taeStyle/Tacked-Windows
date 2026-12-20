// 2단계 캡처의 계산. 좌표는 모두 가상 화면 기준 물리 픽셀(Per-Monitor V2 앱이 Win32 에서 받는 그대로)이다.
// 주 모니터의 왼쪽 위가 (0,0)이고, 왼쪽·위에 있는 모니터는 음수 좌표를 가진다.
using System.Globalization;
using System.Text.Json.Serialization;

namespace Tacked.Core;

/// 물리 픽셀 사각형.
public readonly record struct PxRect(int X, int Y, int W, int H)
{
    // 계산한 값은 설정 파일에 쓰지 않는다(X, Y, W, H 만 저장).
    [JsonIgnore] public int Right => X + W;
    [JsonIgnore] public int Bottom => Y + H;
    [JsonIgnore] public bool IsEmpty => W <= 0 || H <= 0;
    [JsonIgnore] public long Area => IsEmpty ? 0 : (long)W * H;

    /// 두 점(누른 곳, 지금 마우스)으로 만든 사각형. 어느 방향으로 끌어도 같다.
    public static PxRect FromPoints(int x1, int y1, int x2, int y2) =>
        new(Math.Min(x1, x2), Math.Min(y1, y2), Math.Abs(x1 - x2), Math.Abs(y1 - y2));

    public bool Contains(int x, int y) => x >= X && x < Right && y >= Y && y < Bottom;

    /// 겹치는 부분. 겹치지 않으면 빈 사각형(default).
    public PxRect Intersect(PxRect o)
    {
        int l = Math.Max(X, o.X), t = Math.Max(Y, o.Y), r = Math.Min(Right, o.Right), b = Math.Min(Bottom, o.Bottom);
        return r > l && b > t ? new(l, t, r - l, b - t) : default;
    }

    public static PxRect Union(IEnumerable<PxRect> rects)
    {
        int l = int.MaxValue, t = int.MaxValue, r = int.MinValue, b = int.MinValue;
        foreach (var x in rects)
        {
            if (x.IsEmpty) continue;
            l = Math.Min(l, x.X); t = Math.Min(t, x.Y); r = Math.Max(r, x.Right); b = Math.Max(b, x.Bottom);
        }
        return r > l ? new(l, t, r - l, b - t) : default;
    }

    public override string ToString() => $"{X},{Y} {W}x{H}";
}

public static class CaptureMath
{
    /// 이보다 덜 끌었으면 클릭으로 본다(맥과 같은 4).
    public const int ClickSlop = 4;

    public static bool IsClick(PxRect r) => r.W < ClickSlop && r.H < ClickSlop;

    /// 그 사각형이 가장 많이 걸친 화면의 번호. 어느 화면에도 걸치지 않으면 null.
    public static int? BestScreen(IReadOnlyList<PxRect> screens, PxRect r)
    {
        int? best = null;
        long most = 0;
        for (int i = 0; i < screens.Count; i++)
        {
            long a = screens[i].Intersect(r).Area;
            if (a > most) { most = a; best = i; }
        }
        return best;
    }

    /// 그 점이 있는 화면의 번호. 화면 사이 빈 곳이면 null.
    public static int? ScreenAt(IReadOnlyList<PxRect> screens, int x, int y)
    {
        for (int i = 0; i < screens.Count; i++)
            if (screens[i].Contains(x, y)) return i;
        return null;
    }

    /// 고른 영역을 가장 많이 걸친 화면 하나 안으로 자른다(맥과 같다). 화면 밖이면 null.
    public static PxRect? ClipToScreen(IReadOnlyList<PxRect> screens, PxRect r)
    {
        if (BestScreen(screens, r) is not { } i) return null;
        var c = screens[i].Intersect(r);
        return c.IsEmpty ? null : c;
    }

    /// 마우스 아래의 창. 창 목록은 앞에 있는 창부터다.
    public static int? WindowAt(IReadOnlyList<PxRect> windows, int x, int y)
    {
        for (int i = 0; i < windows.Count; i++)
            if (windows[i].Contains(x, y)) return i;
        return null;
    }

    /// 'Tacked 2026-12-20 14.03.22.png'. 맥과 같은 모양이다.
    public static string FileName(ImageFormat f, DateTime t) =>
        "Tacked " + t.ToString("yyyy-MM-dd HH.mm.ss", CultureInfo.InvariantCulture) + Extension(f);

    public static string Extension(ImageFormat f) => f == ImageFormat.Jpg ? ".jpg" : ".png";

    /// 같은 초에 여러 장 찍어도 덮어쓰지 않게 ' 2', ' 3'을 붙인다.
    public static string UniquePath(string folder, string name, Func<string, bool> exists)
    {
        var path = Path.Combine(folder, name);
        if (!exists(path)) return path;
        var stem = Path.GetFileNameWithoutExtension(name);
        var ext = Path.GetExtension(name);
        for (int n = 2; ; n++)
        {
            path = Path.Combine(folder, $"{stem} {n}{ext}");
            if (!exists(path)) return path;
        }
    }

    /// 설정에 따라 복사할지, 저장할지. 툴바(3단계)가 생기기 전에는 툴바 설정도 복사만 한다(맥의 deliver 와 같다).
    public static (bool Copy, bool Save) Delivery(AfterCapture a) =>
        (a != AfterCapture.Save, a is AfterCapture.Save or AfterCapture.CopyAndSave);
}

/// 캡처할 때 보이는 글.
public static class CaptureText
{
    public static string Hint => L.T("드래그: 영역 · 클릭: 창 · Space: 화면 전체 · D: 마지막 영역 · Esc: 취소",
                                     "Drag: area · Click: window · Space: full screen · D: last area · Esc: cancel");

    public static string Size(int w, int h) => $"{w} × {h}";

    public static string Countdown(int n) => L.T($"{n}초 뒤에 찍어요", $"Capturing in {n}s");

    public static string Failed => L.T("화면을 찍지 못했어요", "Couldn't capture the screen");

    public static string NoLastArea => L.T("아직 고른 영역이 없어요", "No previous area yet");

    /// 찍은 뒤 한 줄: '1280 × 720 · 복사했어요 · 저장했어요'.
    public static string Delivered(int w, int h, bool copied, bool? saved, bool copyFailed = false)
    {
        var parts = new List<string> { Size(w, h) };
        if (copied) parts.Add(L.T("복사했어요", "Copied"));
        if (copyFailed) parts.Add(L.T("복사하지 못했어요", "Couldn't copy"));
        if (saved == true) parts.Add(L.T("저장했어요", "Saved"));
        if (saved == false) parts.Add(L.T("저장하지 못했어요", "Couldn't save"));
        return string.Join(" · ", parts);
    }
}
