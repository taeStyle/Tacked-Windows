using Tacked.Core;

namespace Tacked.Tests;

public sealed class EditTests
{
    static readonly Box Screen = new(0, 0, 1280, 720);

    [Fact]
    public void Toolbar_goes_below_then_above_then_inside()
    {
        var (x, y) = EditMath.ToolbarOrigin(300, 36, new Box(100, 100, 400, 200), Screen);
        Assert.Equal((200.0, 308.0), (x, y));

        (_, y) = EditMath.ToolbarOrigin(300, 36, new Box(100, 500, 400, 200), Screen);
        Assert.Equal(500 - 36 - 8, y);

        (_, y) = EditMath.ToolbarOrigin(300, 36, new Box(0, 0, 1280, 720), Screen);
        Assert.Equal(720 - 36 - 10, y);
    }

    [Fact]
    public void Toolbar_stays_on_screen_sideways()
    {
        var (x, _) = EditMath.ToolbarOrigin(300, 36, new Box(10, 100, 50, 50), Screen);
        Assert.Equal(4, x);
        (x, _) = EditMath.ToolbarOrigin(300, 36, new Box(1200, 100, 200, 50), Screen);
        Assert.Equal(1280 - 300 - 4, x);
    }

    [Fact]
    public void Notice_never_covers_the_toolbar()
    {
        var (x, y) = EditMath.NoticeOrigin(356, 130, new Box(200, 300, 500, 36), Screen);
        Assert.Equal((344.0, 344.0), (x, y));                       // 아래, 오른쪽 끝 맞춤

        (_, y) = EditMath.NoticeOrigin(356, 130, new Box(200, 674, 500, 36), Screen);
        Assert.Equal(674 - 130 - 8, y);                             // 자리가 없으면 위

        (x, _) = EditMath.NoticeOrigin(356, 130, new Box(4, 300, 100, 36), Screen);
        Assert.Equal(4, x);
    }

    [Fact]
    public void Panel_is_centered_under_the_area()
    {
        var (x, y) = EditMath.PanelOrigin(200, 40, new Box(100, 100, 400, 200), Screen);
        Assert.Equal((200.0, 312.0), (x, y));
    }

    [Fact]
    public void Arrow_head_size_and_wings()
    {
        var a = EditMath.Arrow(0, 0, 100, 0, 1)!.Value;
        Assert.Equal(20, a.Head, 6);                 // min(20, 40)
        Assert.Equal(100 - 16, a.EndX, 6);           // 선은 머리 0.8 앞에서 멈춘다
        Assert.True(a.LeftY * a.RightY < 0);
        var small = EditMath.Arrow(0, 0, 10, 0, 1)!.Value;
        Assert.Equal(10, small.Head, 6);             // max(10, 4)
        var scaled = EditMath.Arrow(0, 0, 200, 0, 2)!.Value;
        Assert.Equal(40, scaled.Head, 6);
        Assert.Null(EditMath.Arrow(0, 0, 0.5, 0, 1));
    }

    [Fact]
    public void Tiny_marks_are_dropped()
    {
        Assert.True(EditMath.TooSmall(Tool.Rect, 0, 0, 2, 2, 1));
        Assert.False(EditMath.TooSmall(Tool.Rect, 0, 0, 2, 40, 1));
        Assert.True(EditMath.TooSmall(Tool.Rect, 0, 0, 5, 5, 2));
        Assert.True(EditMath.TooSmall(Tool.Arrow, 0, 0, 3, 3, 1));
        Assert.False(EditMath.TooSmall(Tool.Arrow, 0, 0, 10, 0, 1));
        Assert.False(EditMath.TooSmall(Tool.Highlight, 0, 0, 0, 0, 1));
    }

    [Fact]
    public void Keys_and_colors()
    {
        Assert.Equal(Tool.Rect, EditMath.ToolForKey('1'));
        Assert.Equal(Tool.Highlight, EditMath.ToolForKey('6'));
        Assert.Null(EditMath.ToolForKey('7'));
        Assert.Equal(5, EditMath.Colors.Length);
        Assert.True(EditMath.LightShadow(EditMath.Colors[4]));    // 검정 글자 → 흰 그림자
        Assert.False(EditMath.LightShadow(EditMath.Colors[1]));
        Assert.True(EditMath.DarkNumber(EditMath.Colors[1]));     // 노랑 원 → 검은 숫자
        Assert.False(EditMath.DarkNumber(EditMath.Colors[0]));
        Assert.Equal(255, EditMath.Colors[0].R8);
    }

    [Fact]
    public void Pixelate_averages_blocks()
    {
        // 4×2, 칸 2: 왼쪽 칸은 0 과 200 → 100, 오른쪽 칸은 모두 50
        byte[] p = new byte[4 * 2 * 4];
        void Set(int x, int y, byte v) { int i = (y * 4 + x) * 4; p[i] = p[i + 1] = p[i + 2] = v; p[i + 3] = 255; }
        Set(0, 0, 0); Set(1, 0, 200); Set(0, 1, 0); Set(1, 1, 200);
        Set(2, 0, 50); Set(3, 0, 50); Set(2, 1, 50); Set(3, 1, 50);
        EditMath.Pixelate(p, 4, 2, 16, 2);
        Assert.Equal(100, p[0]);
        Assert.Equal(100, p[(1 * 4 + 1) * 4 + 2]);
        Assert.Equal(50, p[(0 * 4 + 3) * 4]);
        Assert.Equal(9, EditMath.MosaicBlock(1));
        Assert.Equal(18, EditMath.MosaicBlock(2));
    }

    [Fact]
    public void Pin_zoom_is_clamped()
    {
        Assert.Equal(1.1, PinMath.Zoom(1, 120), 6);
        Assert.Equal(PinMath.MaxZoom, PinMath.Zoom(3.9, 1200));
        Assert.Equal(PinMath.MinZoom, PinMath.Zoom(0.25, -1200));
    }

    [Fact]
    public void Texts_follow_language()
    {
        L.Forced = LangChoice.Ko;
        try
        {
            Assert.Equal("사각형 (1)", EditText.ToolTip(Tool.Rect));
            Assert.Contains("Ctrl+S", EditText.NoticeBody);
            Assert.Equal("형광펜 (6)", EditText.ToolTip(Tool.Highlight));
            Assert.Equal("글자 12자를 복사했어요", OcrText.Copied(12));
            Assert.Equal("녹화를 저장했어요 · 1:05", RecordText.Saved(65.4));
        }
        finally { L.Forced = null; }
        L.Forced = LangChoice.En;
        try { Assert.Equal("Copied 3 characters", OcrText.Copied(3)); }
        finally { L.Forced = null; }
    }
}

public sealed class RecordTests
{
    [Fact]
    public void Clock_skips_paused_time()
    {
        var c = new RecordClock();
        c.Start(10);
        Assert.Equal(5, c.Elapsed(15));
        c.Pause(15);
        Assert.Equal(5, c.Elapsed(30));
        c.Resume(30);
        Assert.Equal(7, c.Elapsed(32));
        c.Pause(32); c.Pause(40);              // 두 번 눌러도 한 번
        c.Resume(41);
        Assert.Equal(8, c.Elapsed(42));
    }

    [Fact]
    public void Sizes_times_and_bitrate()
    {
        Assert.Equal((100, 50), RecordMath.EvenSize(101, 51));
        Assert.Equal((2, 2), RecordMath.EvenSize(1, 0));
        Assert.Equal(2_000_000, RecordMath.Bitrate(100, 100, 30));
        Assert.Equal(11_059_200, RecordMath.Bitrate(1920, 1920, 30));
        Assert.Equal(40_000_000, RecordMath.Bitrate(7680, 4320, 60));
        Assert.Equal(333_333, RecordMath.FrameTime(1, 30));
        Assert.Equal("0:00", RecordMath.Time(0));
        Assert.Equal("1:05", RecordMath.Time(65.9));
        Assert.Equal("1:00:01", RecordMath.Time(3601));
    }

    [Fact]
    public void Nv12_of_white_black_and_red()
    {
        // 2×2 한 칸: 흰색 → Y 235, U/V 128. 검정 → Y 16.
        byte[] white = [255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255];
        var o = new byte[6];
        RecordMath.ToNv12(white, 8, 2, 2, o);
        Assert.Equal([235, 235, 235, 235, 128, 128], o);
        RecordMath.ToNv12(new byte[16], 8, 2, 2, o);
        Assert.Equal([16, 16, 16, 16, 128, 128], o);
        byte[] red = [0, 0, 255, 255, 0, 0, 255, 255, 0, 0, 255, 255, 0, 0, 255, 255];
        RecordMath.ToNv12(red, 8, 2, 2, o);
        Assert.Equal(82, o[0]);
        Assert.Equal(90, o[4]);
        Assert.Equal(240, o[5]);
    }

    [Fact]
    public void Audio_is_resampled_to_48k_stereo()
    {
        // 24kHz 모노 16-bit → 48k 스테레오는 프레임이 두 배
        var s = new AudioSource(new AudioFormat(24000, 1, 16, false));
        var data = new byte[2 * 100];
        for (int i = 0; i < 100; i++) BitConverter.TryWriteBytes(data.AsSpan(i * 2), (short)16384);
        s.Push(data);
        Assert.Equal(200, s.Frames);
        var mix = new float[400];
        s.MixInto(mix, 200);
        Assert.All(mix, v => Assert.Equal(0.5f, v, 3));
        Assert.Equal(0, s.Frames);
    }

    [Fact]
    public void Audio_float_stereo_passes_and_mixes()
    {
        var a = new AudioSource(new AudioFormat(48000, 2, 32, true));
        var b = new AudioSource(new AudioFormat(48000, 2, 32, true));
        var buf = new byte[8 * 10];
        for (int i = 0; i < 20; i++) BitConverter.TryWriteBytes(buf.AsSpan(i * 4), 0.25f);
        a.Push(buf); b.Push(buf);
        Assert.Equal(10, a.Frames);
        var mix = new float[20];
        a.MixInto(mix, 10); b.MixInto(mix, 10);
        Assert.All(mix, v => Assert.Equal(0.5f, v, 4));
        var pcm = new byte[40];
        RecordMath.ToPcm16(mix, pcm);
        Assert.Equal(16384, BitConverter.ToInt16(pcm, 0));
    }

    [Fact]
    public void Audio_queue_drops_old_sound()
    {
        var s = new AudioSource(new AudioFormat(48000, 2, 16, false));
        s.Push(new byte[48000 * 4]);     // 1초
        Assert.Equal((int)(RecordMath.AudioMaxQueue * 48000), s.Frames);
        s.Clear();
        Assert.Equal(0, s.Frames);
    }
}
