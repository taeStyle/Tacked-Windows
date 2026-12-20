// 5단계 녹화의 계산: 시계(일시정지 포함), 크기·비트레이트, 화면 색 바꾸기(BGRA → NV12), 소리 바꾸기와 섞기, 문구.
namespace Tacked.Core;

/// 녹화 시간. 일시정지한 동안은 세지 않는다. now 는 초(Stopwatch 등).
public sealed class RecordClock
{
    double start, pausedAt, pausedTotal;
    public bool Paused { get; private set; }

    public void Start(double now) { start = now; pausedTotal = 0; Paused = false; }

    public void Pause(double now)
    {
        if (Paused) return;
        Paused = true;
        pausedAt = now;
    }

    public void Resume(double now)
    {
        if (!Paused) return;
        Paused = false;
        pausedTotal += now - pausedAt;
    }

    public double Elapsed(double now) => Math.Max(0, (Paused ? pausedAt : now) - start - pausedTotal);
}

public static class RecordMath
{
    public const int SampleRate = 48000, Channels = 2;
    /// 소리는 이만큼 늦게 써서 두 소스가 다 도착할 틈을 준다.
    public const double AudioLag = 0.15;
    /// 한 소스에 이보다 많이 쌓이면 오래된 것을 버린다(시계보다 앞서 나가지 않게).
    public const double AudioMaxQueue = 0.25;

    /// H.264 는 가로·세로가 짝수여야 한다. 홀수면 한 픽셀 줄인다. 최소 2.
    public static (int W, int H) EvenSize(int w, int h) => (Math.Max(2, w & ~1), Math.Max(2, h & ~1));

    /// 대략 픽셀 × fps × 0.1 비트, 2~40 Mbps.
    public static int Bitrate(int w, int h, int fps) => (int)Math.Clamp((long)w * h * fps / 10, 2_000_000, 40_000_000);

    /// 프레임 n 의 시각(100ns 단위).
    public static long FrameTime(long n, int fps) => n * 10_000_000L / fps;

    /// m:ss, 한 시간 넘으면 h:mm:ss.
    public static string Time(double seconds)
    {
        var s = (long)Math.Max(0, Math.Floor(seconds));
        return s >= 3600 ? $"{s / 3600}:{s / 60 % 60:00}:{s % 60:00}" : $"{s / 60}:{s % 60:00}";
    }

    /// 32bpp BGRA(위에서 아래) → NV12(BT.601 제한 범위). w, h 는 짝수.
    public static void ToNv12(ReadOnlySpan<byte> bgra, int stride, int w, int h, Span<byte> nv12) =>
        ToNv12(bgra, stride, w, h, nv12, 0, h);

    /// 줄 [y0, y1) 만 바꾼다(y0 짝수). 여러 스레드가 띠를 나눠 맡을 때 쓴다.
    public static void ToNv12(ReadOnlySpan<byte> bgra, int stride, int w, int h, Span<byte> nv12, int y0, int y1)
    {
        int ySize = w * h;
        for (int y = y0; y < y1; y += 2)
        {
            int row0 = y * stride, row1 = row0 + stride;
            int yo0 = y * w, yo1 = yo0 + w;
            int uv = ySize + y / 2 * w;
            for (int x = 0; x < w; x += 2)
            {
                int i00 = row0 + x * 4, i01 = i00 + 4, i10 = row1 + x * 4, i11 = i10 + 4;
                nv12[yo0 + x] = Luma(bgra, i00);
                nv12[yo0 + x + 1] = Luma(bgra, i01);
                nv12[yo1 + x] = Luma(bgra, i10);
                nv12[yo1 + x + 1] = Luma(bgra, i11);
                int b = bgra[i00] + bgra[i01] + bgra[i10] + bgra[i11];
                int g = bgra[i00 + 1] + bgra[i01 + 1] + bgra[i10 + 1] + bgra[i11 + 1];
                int r = bgra[i00 + 2] + bgra[i01 + 2] + bgra[i10 + 2] + bgra[i11 + 2];
                // 4 픽셀 합이라 >> 10 (= /4 와 >> 8)
                nv12[uv + x] = (byte)Math.Clamp(((-38 * r - 74 * g + 112 * b + 512) >> 10) + 128, 0, 255);
                nv12[uv + x + 1] = (byte)Math.Clamp(((112 * r - 94 * g - 18 * b + 512) >> 10) + 128, 0, 255);
            }
        }
    }

    static byte Luma(ReadOnlySpan<byte> p, int i) =>
        (byte)Math.Clamp(((66 * p[i + 2] + 129 * p[i + 1] + 25 * p[i] + 128) >> 8) + 16, 0, 255);

    /// 섞은 float 스테레오를 16-bit PCM 으로.
    public static void ToPcm16(ReadOnlySpan<float> src, Span<byte> dst)
    {
        for (int i = 0; i < src.Length; i++)
        {
            short v = (short)Math.Round(Math.Clamp(src[i], -1f, 1f) * 32767f);
            dst[i * 2] = (byte)v;
            dst[i * 2 + 1] = (byte)(v >> 8);
        }
    }
}

/// 한 소리 소스의 형식.
public readonly record struct AudioFormat(int Rate, int Channels, int Bits, bool Float);

/// 소스 하나(시스템 소리나 마이크)를 48kHz float 스테레오로 바꿔 쌓아 둔다. 선형 보간으로 표본률을 바꾼다.
/// Push 는 녹음 스레드에서, Take 는 쓰는 스레드에서 부르므로 잠근다.
public sealed class AudioSource(AudioFormat format)
{
    readonly object gate = new();
    readonly Queue<float> queue = new();   // L, R, L, R …
    readonly double step = (double)format.Rate / RecordMath.SampleRate;
    double frac;
    float prevL, prevR;
    bool primed;

    public AudioFormat Format => format;

    /// 쌓인 프레임(L,R 한 쌍) 수.
    public int Frames { get { lock (gate) return queue.Count / 2; } }

    public void Push(ReadOnlySpan<byte> data)
    {
        int bytesPer = format.Bits / 8, frameBytes = bytesPer * format.Channels;
        if (frameBytes == 0) return;
        int n = data.Length / frameBytes;
        lock (gate)
        {
            for (int f = 0; f < n; f++)
            {
                int o = f * frameBytes;
                float l = Sample(data, o), r = format.Channels > 1 ? Sample(data, o + bytesPer) : l;
                if (!primed) { prevL = l; prevR = r; primed = true; frac = 0; }
                while (frac < 1)
                {
                    queue.Enqueue(prevL + (l - prevL) * (float)frac);
                    queue.Enqueue(prevR + (r - prevR) * (float)frac);
                    frac += step;
                }
                frac -= 1;
                prevL = l; prevR = r;
            }
            int max = (int)(RecordMath.AudioMaxQueue * RecordMath.SampleRate) * 2;
            while (queue.Count > max) { queue.Dequeue(); queue.Dequeue(); }
        }
    }

    float Sample(ReadOnlySpan<byte> d, int o) => (format.Bits, format.Float) switch
    {
        (32, true) => BitConverter.ToSingle(d.Slice(o, 4)),
        (64, true) => (float)BitConverter.ToDouble(d.Slice(o, 8)),
        (16, _) => BitConverter.ToInt16(d.Slice(o, 2)) / 32768f,
        (24, _) => ((d[o] << 8 | d[o + 1] << 16 | d[o + 2] << 24) >> 8) / 8388608f,
        (32, false) => BitConverter.ToInt32(d.Slice(o, 4)) / 2147483648f,
        (8, _) => (d[o] - 128) / 128f,
        _ => 0f,
    };

    /// 프레임 frames 개를 dst(L,R …)에 더한다. 모자라면 있는 만큼만 더한다(나머지는 무음).
    public void MixInto(Span<float> dst, int frames)
    {
        lock (gate)
        {
            int n = Math.Min(frames * 2, queue.Count);
            for (int i = 0; i < n; i++) dst[i] += queue.Dequeue();
        }
    }

    /// 일시정지 뒤 이어서 녹화할 때 쌓인 소리를 버린다.
    public void Clear()
    {
        lock (gate) { queue.Clear(); primed = false; }
    }
}

public static class RecordText
{
    public static string SystemAudio => L.T("시스템 소리", "System Audio");
    public static string Microphone => L.T("마이크", "Microphone");
    public static string On => L.T("켜짐 · 누르면 꺼요", "On · click to turn off");
    public static string Off => L.T("꺼짐 · 누르면 켜요", "Off · click to turn on");
    public static string Start => L.T("녹화 시작", "Start Recording");
    public static string Cancel => L.T("취소 (Esc)", "Cancel (Esc)");
    public static string Pause => L.T("일시정지", "Pause");
    public static string Resume => L.T("이어서 녹화", "Resume");
    public static string Stop => L.T("멈추고 저장", "Stop and Save");
    public static string PausedSuffix => L.T(" 일시정지", " Paused");
    public static string Hint => L.T("녹화할 영역을 끌어서 고르세요 · 클릭하면 창 · Space 화면 전체 · Esc 취소",
                                     "Drag to choose an area to record · Click for a window · Space for full screen · Esc to cancel");
    public static string CouldNotStart(string why) => L.T("녹화를 시작하지 못했어요: ", "Couldn't start recording: ") + why;
    public static string NoMic => L.T("마이크 허용이 없어서 마이크 없이 녹화해요", "No microphone access, recording without the microphone");
    public static string NoSystemAudio => L.T("시스템 소리를 잡지 못해서 소리 없이 녹화해요", "Couldn't capture system audio, recording without it");
    public static string Resumed => L.T("이어서 녹화해요", "Recording resumed");
    public static string PausedHint => L.T("일시정지했어요 · ▶ 를 누르면 이어서 녹화해요", "Paused · click ▶ to resume");
    public static string Saving => L.T("녹화를 저장하는 중…", "Saving recording…");
    public static string Saved(double seconds) => L.T("녹화를 저장했어요 · ", "Recording saved · ") + RecordMath.Time(seconds);
    public static string SaveFailed => L.T("녹화를 저장하지 못했어요", "Couldn't save the recording");
    public static string Cancelled => L.T("녹화를 취소했어요", "Recording cancelled");
    public static string TrayPause(double s) => L.T($"녹화 일시정지 ({RecordMath.Time(s)})", $"Pause Recording ({RecordMath.Time(s)})");
    public static string TrayResume(double s) => L.T($"녹화 이어서 ({RecordMath.Time(s)})", $"Resume Recording ({RecordMath.Time(s)})");
    public static string TrayStop => L.T("녹화 멈추고 저장", "Stop and Save Recording");
}
