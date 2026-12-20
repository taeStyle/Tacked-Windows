using Tacked.Core;

namespace Tacked.Tests;

public sealed class CaptureTests
{
    // 이 PC 와 같은 꼴: 주 모니터 2560×1440, 오른쪽 위에 1920×1080, 아래에 작은 화면. 왼쪽에 음수 좌표 화면도 하나.
    static readonly PxRect[] Screens =
    [
        new(0, 0, 2560, 1440),
        new(2560, 360, 1920, 1080),
        new(1165, 1440, 1493, 933),
        new(-1920, 0, 1920, 1080),
    ];

    [Fact]
    public void FromPoints_is_the_same_in_any_drag_direction()
    {
        var a = PxRect.FromPoints(10, 20, 110, 70);
        Assert.Equal(new PxRect(10, 20, 100, 50), a);
        Assert.Equal(a, PxRect.FromPoints(110, 70, 10, 20));
        Assert.Equal(a, PxRect.FromPoints(110, 20, 10, 70));
    }

    [Fact]
    public void Small_drags_are_clicks()
    {
        Assert.True(CaptureMath.IsClick(new PxRect(5, 5, 3, 3)));
        Assert.True(CaptureMath.IsClick(new PxRect(5, 5, 0, 0)));
        Assert.False(CaptureMath.IsClick(new PxRect(5, 5, 4, 0)));
        Assert.False(CaptureMath.IsClick(new PxRect(5, 5, 0, 4)));
    }

    [Fact]
    public void Intersect_and_union()
    {
        var a = new PxRect(0, 0, 100, 100);
        Assert.Equal(new PxRect(50, 50, 50, 50), a.Intersect(new PxRect(50, 50, 100, 100)));
        Assert.True(a.Intersect(new PxRect(100, 0, 10, 10)).IsEmpty);   // 맞닿기만 하면 겹치지 않는다
        Assert.Equal(new PxRect(-1920, 0, 6400, 2373), PxRect.Union(Screens));
    }

    [Fact]
    public void Area_is_clipped_to_the_screen_it_covers_most()
    {
        // 주 모니터와 오른쪽 모니터에 걸쳤지만 오른쪽에 더 많이
        var r = new PxRect(2500, 400, 300, 200);
        Assert.Equal(1, CaptureMath.BestScreen(Screens, r));
        Assert.Equal(new PxRect(2560, 400, 240, 200), CaptureMath.ClipToScreen(Screens, r));
        // 음수 좌표 화면
        Assert.Equal(new PxRect(-100, 10, 100, 50), CaptureMath.ClipToScreen(Screens, new PxRect(-100, 10, 120, 50)));
        // 어느 화면에도 없으면 null
        Assert.Null(CaptureMath.ClipToScreen(Screens, new PxRect(3000, 0, 100, 100)));
    }

    [Fact]
    public void Point_lookup_handles_gaps_and_negative_coordinates()
    {
        Assert.Equal(0, CaptureMath.ScreenAt(Screens, 0, 0));
        Assert.Equal(1, CaptureMath.ScreenAt(Screens, 2560, 360));
        Assert.Equal(2, CaptureMath.ScreenAt(Screens, 1200, 2000));
        Assert.Equal(3, CaptureMath.ScreenAt(Screens, -1, 500));
        Assert.Null(CaptureMath.ScreenAt(Screens, 3000, 100));   // 오른쪽 모니터 위 빈 곳
        Assert.Null(CaptureMath.ScreenAt(Screens, 3000, 1440 + 100));   // 오른쪽 모니터 아래 빈 곳
        Assert.Null(CaptureMath.ScreenAt(Screens, 2658, 1500));         // 아래 화면 오른쪽 끝 바로 밖
    }

    [Fact]
    public void Window_under_mouse_is_the_front_one()
    {
        PxRect[] wins = [new(100, 100, 200, 200), new(0, 0, 1000, 1000)];
        Assert.Equal(0, CaptureMath.WindowAt(wins, 150, 150));
        Assert.Equal(1, CaptureMath.WindowAt(wins, 50, 50));
        Assert.Null(CaptureMath.WindowAt(wins, 2000, 50));
    }

    [Fact]
    public void File_name_matches_the_mac_version()
    {
        var t = new DateTime(2026, 12, 20, 14, 3, 22);
        Assert.Equal("Tacked 2026-12-20 14.03.22.png", CaptureMath.FileName(ImageFormat.Png, t));
        Assert.Equal("Tacked 2026-12-20 14.03.22.jpg", CaptureMath.FileName(ImageFormat.Jpg, t));
    }

    [Fact]
    public void File_name_ignores_the_culture()
    {
        var old = Thread.CurrentThread.CurrentCulture;
        try
        {
            Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("ar-SA");   // 다른 달력·숫자
            Assert.Equal("Tacked 2026-12-20 09.05.07.png", CaptureMath.FileName(ImageFormat.Png, new DateTime(2026, 12, 20, 9, 5, 7)));
        }
        finally { Thread.CurrentThread.CurrentCulture = old; }
    }

    [Fact]
    public void Same_second_does_not_overwrite()
    {
        var taken = new HashSet<string> { Path.Combine("F", "Tacked 1.png"), Path.Combine("F", "Tacked 1 2.png") };
        Assert.Equal(Path.Combine("F", "Tacked 1 3.png"), CaptureMath.UniquePath("F", "Tacked 1.png", taken.Contains));
        Assert.Equal(Path.Combine("F", "Other.png"), CaptureMath.UniquePath("F", "Other.png", taken.Contains));
    }

    [Theory]
    [InlineData(AfterCapture.Toolbar, true, false)]   // 툴바가 생기기 전에는 복사만
    [InlineData(AfterCapture.Copy, true, false)]
    [InlineData(AfterCapture.Save, false, true)]
    [InlineData(AfterCapture.CopyAndSave, true, true)]
    public void Delivery_follows_the_setting(AfterCapture a, bool copy, bool save)
    {
        Assert.Equal((copy, save), CaptureMath.Delivery(a));
    }

    [Fact]
    public void Delivered_message()
    {
        try
        {
            L.Forced = LangChoice.Ko;
            Assert.Equal("1280 × 720 · 복사했어요 · 저장했어요", CaptureText.Delivered(1280, 720, true, true));
            Assert.Equal("10 × 10 · 저장하지 못했어요", CaptureText.Delivered(10, 10, false, false));
            L.Forced = LangChoice.En;
            Assert.Equal("1280 × 720 · Copied", CaptureText.Delivered(1280, 720, true, null));
            Assert.Equal("Capturing in 3s", CaptureText.Countdown(3));
        }
        finally { L.Forced = null; }
    }

    [Fact]
    public void Last_area_survives_save_and_load()
    {
        var dir = Path.Combine(Path.GetTempPath(), "Tacked.Tests." + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new SettingsStore(Path.Combine(dir, "settings.json"));
            store.Save(new AppSettings { LastArea = new PxRect(-100, 20, 300, 400) });
            Assert.Equal(new PxRect(-100, 20, 300, 400), store.Load().LastArea);
            Assert.DoesNotContain("Right", File.ReadAllText(store.Path));   // 계산한 값은 쓰지 않는다
            File.WriteAllText(store.Path, """{ "LastArea": { "X": 1, "Y": 2, "W": 0, "H": 5 } }""");
            Assert.Null(store.Load().LastArea);
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }
}
