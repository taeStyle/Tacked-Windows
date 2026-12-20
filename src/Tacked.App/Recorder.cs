// 5단계 영역 녹화(맥 Recorder.swift). 고른 영역을 MP4(H.264, 소리는 AAC)로 저장한다.
// 화면: GDI 로 영역을 찍고(커서와 클릭 표시를 얹어) NV12 로 바꿔 Media Foundation 인코더에 넣는다.
// 소리: 시스템 소리(WASAPI 루프백)와 마이크를 48kHz 스테레오로 섞는다. 둘 다 끄면 소리 트랙을 만들지 않는다.
// 녹화 테두리와 조작판은 영역 밖에 두어 영상에 찍히지 않게 한다.
#pragma warning disable CS0618 // NAudio 3 의 WasapiLoopbackCapture·WasapiOut 은 Obsolete 표시가 있지만 그대로 동작한다
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using Tacked.Core;

namespace Tacked.App;

sealed class Recorder
{
    public static Recorder? Current { get; private set; }

    readonly PxRect area;      // 녹화할 영역(물리 픽셀, 짝수 크기)
    readonly AppSettings settings;
    readonly int fps;
    readonly string path;
    readonly RecordClock clock = new();
    readonly Stopwatch watch = Stopwatch.StartNew();
    readonly object gate = new();
    Thread? thread;
    volatile bool stopping;
    string? failure;
    double length;

    // 소리
    WasapiCapture? micCapture, loopCapture;
    WasapiOut? silence;
    AudioSource? mic, loop;

    // 화면에 띄운 것
    RecordFrame? frame;
    RecordPanel? panel;

    public bool Paused => clock.Paused;
    public double Elapsed => clock.Elapsed(watch.Elapsed.TotalSeconds);

    Recorder(PxRect r, AppSettings s)
    {
        var (w, h) = RecordMath.EvenSize(r.W, r.H);
        area = new PxRect(r.X, r.Y, w, h);
        settings = s;
        fps = AppSettings.FrameRates.Contains(s.Fps) ? s.Fps : 30;
        var folder = Output.TestFolder ?? s.SaveFolder;
        Directory.CreateDirectory(folder);
        var name = Path.ChangeExtension(CaptureMath.FileName(Tacked.Core.ImageFormat.Png, DateTime.Now), ".mp4");
        path = CaptureMath.UniquePath(folder, name, File.Exists);
    }

    /// 녹화를 시작한다. 실패하면 HUD 로 알린다.
    public static void Start(PxRect r, AppSettings s)
    {
        if (Current != null) return;
        var rec = new Recorder(r, s);
        try { rec.Begin(); }
        catch (Exception e)
        {
            Log.Write("record start failed: " + e.Message);
            rec.StopAudio();
            Hud.Show(RecordText.CouldNotStart(e.Message), 4);
            return;
        }
        Current = rec;
    }

    void Begin()
    {
        StartAudio();
        bool audio = mic != null || loop != null;
        Log.Write($"recording {area.W}x{area.H} @{fps} audio={loop != null} mic={mic != null} → {Path.GetFileName(path)}");
        // 쓰는 스레드가 라이터를 만들고, 만들었는지 여기서 기다린다
        using var ready = new ManualResetEventSlim();
        Exception? error = null;
        thread = new Thread(() => Loop(audio, ready, e => error = e)) { IsBackground = true, Name = "Tacked recorder", Priority = ThreadPriority.AboveNormal };
        thread.SetApartmentState(ApartmentState.MTA);
        thread.Start();
        ready.Wait();
        if (error != null) throw error;
        clock.Start(watch.Elapsed.TotalSeconds);
        frame = new RecordFrame(area);
        frame.Show();
        panel = new RecordPanel(this, area);
        panel.Show();
    }

    // ── 소리 ──────────────────────────────────────────

    static AudioFormat FormatOf(WaveFormat f)
    {
        bool isFloat = f.Encoding == WaveFormatEncoding.IeeeFloat
            || (f is WaveFormatExtensible x && x.SubFormat == new Guid("00000003-0000-0010-8000-00aa00389b71"));
        return new AudioFormat(f.SampleRate, f.Channels, f.BitsPerSample, isFloat);
    }

    void StartAudio()
    {
        var devices = new MMDeviceEnumerator();
        if (settings.SystemAudio)
        {
            try
            {
                var dev = devices.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
                // 아무 소리도 나지 않으면 루프백이 데이터를 주지 않아서 무음을 함께 틀어 둔다
                silence = new WasapiOut(dev, AudioClientShareMode.Shared, true, 100);
                silence.Init(new SilenceProvider(new WaveFormat(48000, 16, 2)));
                silence.Play();
                loopCapture = new WasapiLoopbackCapture(dev);
                var src = new AudioSource(FormatOf(loopCapture.WaveFormat));
                loopCapture.DataAvailable += (_, e) => src.Push(e.Buffer.AsSpan(0, e.BytesRecorded));
                loopCapture.StartRecording();
                loop = src;
            }
            catch (Exception e)
            {
                Log.Write("system audio failed: " + e.Message);
                DisposeLoop();
                Hud.Show(RecordText.NoSystemAudio, 3);
            }
        }
        if (settings.Microphone)
        {
            try
            {
                var dev = devices.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Communications);
                micCapture = new WasapiCapture(dev);
                var src = new AudioSource(FormatOf(micCapture.WaveFormat));
                micCapture.DataAvailable += (_, e) => src.Push(e.Buffer.AsSpan(0, e.BytesRecorded));
                micCapture.StartRecording();
                mic = src;
            }
            catch (Exception e)
            {
                Log.Write("microphone failed: " + e.Message);
                try { micCapture?.Dispose(); } catch { }
                micCapture = null;
                Hud.Show(RecordText.NoMic, 3);
            }
        }
    }

    void DisposeLoop()
    {
        try { loopCapture?.StopRecording(); } catch { }
        try { loopCapture?.Dispose(); } catch { }
        try { silence?.Stop(); } catch { }
        try { silence?.Dispose(); } catch { }
        loopCapture = null;
        silence = null;
        loop = null;
    }

    void StopAudio()
    {
        DisposeLoop();
        try { micCapture?.StopRecording(); } catch { }
        try { micCapture?.Dispose(); } catch { }
        micCapture = null;
        mic = null;
    }

    // ── 쓰는 스레드 ──────────────────────────────────────

    void Loop(bool audio, ManualResetEventSlim ready, Action<Exception> fail)
    {
        Mf.Writer? writer = null;
        Grabber? grab = null;
        bool started = false;
        try
        {
            Mf.Startup();
            started = true;
            int bitrate = RecordMath.Bitrate(area.W, area.H, fps);
            try { writer = new Mf.Writer(path, area.W, area.H, fps, bitrate, audio, hardware: true); }
            catch (Exception e)
            {
                Log.Write("hardware encoder failed, using software: " + e.Message);
                TryDelete(path);
                writer = new Mf.Writer(path, area.W, area.H, fps, bitrate, audio, hardware: false);
            }
            grab = new Grabber(area, settings.ShowClicks);
        }
        catch (Exception e)
        {
            grab?.Dispose();
            writer?.Dispose();
            if (started) Mf.Shutdown();
            TryDelete(path);
            fail(e);
            ready.Set();
            return;
        }
        ready.Set();

        timeBeginPeriod(1);
        long lastN = -1;
        long audioWritten = 0;   // 쓴 소리 프레임 수(48kHz)
        float[] mix = [];
        long frameLen = 10_000_000L / fps;
        try
        {
            while (true)
            {
                bool stop = stopping;
                double t = Elapsed;
                if (!clock.Paused || stop)
                {
                    long n = (long)Math.Round(t * fps);
                    if (n > lastN || lastN < 0)
                    {
                        grab.Capture();
                        writer.Write(writer.Video, writer.FrameBytes, RecordMath.FrameTime(Math.Max(n, 0), fps), frameLen, grab.ToNv12);
                        lastN = Math.Max(n, 0);
                    }
                    if (writer.HasAudio)
                    {
                        long target = (long)Math.Floor((stop ? t : t - RecordMath.AudioLag) * RecordMath.SampleRate);
                        while (target > audioWritten)
                        {
                            int count = (int)Math.Min(target - audioWritten, RecordMath.SampleRate / 2);
                            if (mix.Length < count * 2) mix = new float[count * 2];
                            var span = mix.AsSpan(0, count * 2);
                            span.Clear();
                            loop?.MixInto(span, count);
                            mic?.MixInto(span, count);
                            var src = mix;
                            writer.Write(writer.Audio, count * 4,
                                audioWritten * 10_000_000L / RecordMath.SampleRate, (long)count * 10_000_000L / RecordMath.SampleRate,
                                dst => RecordMath.ToPcm16(src.AsSpan(0, count * 2), dst));
                            audioWritten += count;
                        }
                    }
                }
                if (stop) { length = t; break; }
                // 다음 프레임 시각까지 쉰다
                double next = (lastN + 1) / (double)fps;
                int ms = clock.Paused ? 15 : (int)Math.Clamp((next - Elapsed) * 1000, 0, 15);
                if (ms > 0) Thread.Sleep(ms);
            }
            writer.Finish();
        }
        catch (Exception e)
        {
            Log.Write("record failed: " + e.Message);
            failure = e.Message;
        }
        finally
        {
            timeEndPeriod(1);
            grab.Dispose();
            writer.Dispose();
            Mf.Shutdown();
        }
    }

    static void TryDelete(string p)
    {
        try { if (File.Exists(p)) File.Delete(p); } catch { }
    }

    // ── 조작 ──────────────────────────────────────────

    public void TogglePause()
    {
        if (stopping) return;
        double now = watch.Elapsed.TotalSeconds;
        if (clock.Paused)
        {
            loop?.Clear();
            mic?.Clear();
            clock.Resume(now);
            Hud.Show(RecordText.Resumed);
            Log.Write("record resume");
        }
        else
        {
            clock.Pause(now);
            Hud.Show(RecordText.PausedHint, 2.5);
            Log.Write("record pause");
        }
        frame?.SetPaused(clock.Paused);
        panel?.Refresh();
    }

    /// 멈추고 저장한다. 저장은 뒤에서 하고 끝나면 알린다.
    public void Stop()
    {
        if (stopping) return;
        stopping = true;
        Current = null;
        frame?.Close();
        panel?.Close();
        frame = null;
        panel = null;
        Hud.Show(RecordText.Saving, 30);
        var t = thread;
        Task.Run(() =>
        {
            t?.Join();
            StopAudio();
            bool ok = failure == null && File.Exists(path) && new FileInfo(path).Length > 0;
            Log.Write($"recorded {length:0.0}s ok={ok}");
            if (!ok) TryDelete(path);
            System.Windows.Application.Current.Dispatcher.BeginInvoke(() =>
            {
                if (!ok) { Hud.Show(RecordText.SaveFailed, 3); return; }
                Hud.Show(RecordText.Saved(length), 2.5);
                if (settings.RevealWhenDone && Output.TestFolder == null)
                {
                    try { Process.Start("explorer.exe", $"/select,\"{path}\""); }
                    catch (Exception e) { Log.Write("reveal failed: " + e.Message); }
                }
            });
        });
    }

    [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint ms);
    [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint ms);
}

/// 영역을 GDI 로 찍고 커서·클릭 표시를 얹는다. 결과는 위에서 아래로 놓인 BGRA.
sealed unsafe class Grabber : IDisposable
{
    readonly PxRect area;
    readonly bool clicks;
    readonly IntPtr screenDc, memDc, dib, old;
    readonly byte* bits;
    readonly int stride;
    readonly double scale;
    IntPtr lastCursor;
    int hotX, hotY;

    public Grabber(PxRect area, bool clicks)
    {
        this.area = area;
        this.clicks = clicks;
        scale = Native.ScaleAt(area.X + area.W / 2, area.Y + area.H / 2);
        stride = area.W * 4;
        screenDc = GetDC(IntPtr.Zero);
        memDc = CreateCompatibleDC(screenDc);
        var bi = new BITMAPINFOHEADER
        {
            biSize = (uint)sizeof(BITMAPINFOHEADER),
            biWidth = area.W,
            biHeight = -area.H,   // 위에서 아래로
            biPlanes = 1,
            biBitCount = 32,
        };
        dib = CreateDIBSection(screenDc, ref bi, 0, out var p, IntPtr.Zero, 0);
        if (dib == IntPtr.Zero)
        {
            DeleteDC(memDc);
            ReleaseDC(IntPtr.Zero, screenDc);
            throw new InvalidOperationException("CreateDIBSection failed");
        }
        bits = (byte*)p;
        old = SelectObject(memDc, dib);
    }

    public void Capture()
    {
        BitBlt(memDc, 0, 0, area.W, area.H, screenDc, area.X, area.Y, 0x00CC0020 /* SRCCOPY */);
        var ci = new CURSORINFO { cbSize = sizeof(CURSORINFO) };
        if (!GetCursorInfo(ref ci) || (ci.flags & 1) == 0 || ci.hCursor == IntPtr.Zero) return;
        int cx = ci.x - area.X, cy = ci.y - area.Y;
        if (clicks && (GetAsyncKeyState(0x01) & 0x8000) != 0) Ring(cx, cy);
        if (ci.hCursor != lastCursor)
        {
            lastCursor = ci.hCursor;
            hotX = hotY = 0;
            if (GetIconInfo(ci.hCursor, out var ii))
            {
                hotX = ii.xHotspot;
                hotY = ii.yHotspot;
                if (ii.hbmMask != IntPtr.Zero) Native.DeleteObject(ii.hbmMask);
                if (ii.hbmColor != IntPtr.Zero) Native.DeleteObject(ii.hbmColor);
            }
        }
        DrawIconEx(memDc, cx - hotX, cy - hotY, ci.hCursor, 0, 0, 0, IntPtr.Zero, 3 /* DI_NORMAL */);
    }

    /// 누르는 동안 커서 둘레에 반투명한 노란 원을 섞는다.
    void Ring(int cx, int cy)
    {
        int r = (int)Math.Round(16 * scale);
        int x0 = Math.Max(0, cx - r), x1 = Math.Min(area.W - 1, cx + r);
        int y0 = Math.Max(0, cy - r), y1 = Math.Min(area.H - 1, cy + r);
        const int a = 100;   // /255
        for (int y = y0; y <= y1; y++)
        {
            byte* row = bits + y * stride;
            for (int x = x0; x <= x1; x++)
            {
                int dx = x - cx, dy = y - cy;
                if (dx * dx + dy * dy > r * r) continue;
                byte* px = row + x * 4;
                px[0] = (byte)((px[0] * (255 - a) + 0x0A * a) / 255);
                px[1] = (byte)((px[1] * (255 - a) + 0xCC * a) / 255);
                px[2] = (byte)((px[2] * (255 - a) + 0xFF * a) / 255);
            }
        }
    }

    /// 찍은 그림을 NV12 로 바꿔 dst 에 쓴다. 줄 띠로 나눠 여러 코어로 바꾼다.
    public void ToNv12(Span<byte> dst)
    {
        int w = area.W, h = area.H;
        var src = new ReadOnlySpan<byte>(bits, stride * h);
        fixed (byte* d = dst)
        {
            byte* s = bits;
            byte* dd = d;
            int len = dst.Length, st = stride;
            int bands = Math.Clamp(Environment.ProcessorCount, 1, 8);
            int band = ((h / bands) + 1) & ~1;
            if (band < 16) { RecordMath.ToNv12(src, stride, w, h, dst); return; }
            Parallel.For(0, (h + band - 1) / band, i =>
            {
                int y0 = i * band, y1 = Math.Min(h, y0 + band);
                RecordMath.ToNv12(new ReadOnlySpan<byte>(s, st * h), st, w, h, new Span<byte>(dd, len), y0, y1);
            });
        }
    }

    public void Dispose()
    {
        SelectObject(memDc, old);
        Native.DeleteObject(dib);
        DeleteDC(memDc);
        ReleaseDC(IntPtr.Zero, screenDc);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct BITMAPINFOHEADER
    {
        public uint biSize;
        public int biWidth, biHeight;
        public ushort biPlanes, biBitCount;
        public uint biCompression, biSizeImage;
        public int biXPelsPerMeter, biYPelsPerMeter;
        public uint biClrUsed, biClrImportant;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct CURSORINFO
    {
        public int cbSize, flags;
        public IntPtr hCursor;
        public int x, y;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct ICONINFO
    {
        public int fIcon, xHotspot, yHotspot;
        public IntPtr hbmMask, hbmColor;
    }

    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFOHEADER bi, uint usage, out IntPtr bits, IntPtr section, uint offset);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, uint rop);
    [DllImport("user32.dll")] static extern bool GetCursorInfo(ref CURSORINFO ci);
    [DllImport("user32.dll")] static extern bool GetIconInfo(IntPtr icon, out ICONINFO ii);
    [DllImport("user32.dll")] static extern bool DrawIconEx(IntPtr dc, int x, int y, IntPtr icon, int w, int h, uint step, IntPtr brush, uint flags);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
}
