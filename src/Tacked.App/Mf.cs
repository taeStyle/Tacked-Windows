// Media Foundation 의 싱크 라이터로 MP4(H.264 + AAC)를 쓴다. Windows 에 들어 있는 인코더만 쓰고 추가 설치는 없다.
// COM 인터페이스는 가상 함수 표 번호로 바로 부른다(IUnknown 0~2 다음 번호는 각 인터페이스의 선언 순서).
using System;
using System.Runtime.InteropServices;

namespace Tacked.App;

static unsafe class Mf
{
    [DllImport("mfplat.dll")] static extern int MFStartup(uint version, uint flags);
    [DllImport("mfplat.dll")] static extern int MFShutdown();
    [DllImport("mfplat.dll")] static extern int MFCreateMediaType(out IntPtr type);
    [DllImport("mfplat.dll")] static extern int MFCreateSample(out IntPtr sample);
    [DllImport("mfplat.dll")] static extern int MFCreateMemoryBuffer(uint max, out IntPtr buffer);
    [DllImport("mfplat.dll")] static extern int MFCreateAttributes(out IntPtr attrs, uint size);
    [DllImport("mfreadwrite.dll", CharSet = CharSet.Unicode)]
    static extern int MFCreateSinkWriterFromURL(string url, IntPtr stream, IntPtr attrs, out IntPtr writer);

    // 키
    static readonly Guid MT_MAJOR_TYPE = new("48eba18e-f8c9-4687-bf11-0a74c9f96a8f");
    static readonly Guid MT_SUBTYPE = new("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");
    static readonly Guid MT_AVG_BITRATE = new("20332624-fb0d-4d9e-bd0d-cbf6786c102e");
    static readonly Guid MT_INTERLACE_MODE = new("e2724bb8-e676-4806-b4b2-a8d6efb44ccd");
    static readonly Guid MT_FRAME_SIZE = new("1652c33d-d6b2-4012-b834-72030849a37d");
    static readonly Guid MT_FRAME_RATE = new("c459a2e8-3d2c-4e44-b132-fee5156c7bb0");
    static readonly Guid MT_PIXEL_ASPECT_RATIO = new("c6376a1e-8d0a-4027-be45-6d9a0ad39bb6");
    static readonly Guid MT_MPEG2_PROFILE = new("ad76a80b-2d5c-4e0b-b375-64e520137036");
    static readonly Guid MT_DEFAULT_STRIDE = new("644b4e48-1e02-4516-b0eb-c01ca9d49ac6");
    static readonly Guid MT_AUDIO_BITS_PER_SAMPLE = new("f2deb57f-40fa-4764-aa33-ed4f2d1ff669");
    static readonly Guid MT_AUDIO_SAMPLES_PER_SECOND = new("5faeeae7-0290-4c31-9e8a-c534f68d9dba");
    static readonly Guid MT_AUDIO_NUM_CHANNELS = new("37e48bf5-645e-4c5b-89de-ada9e29b696a");
    static readonly Guid MT_AUDIO_AVG_BYTES_PER_SECOND = new("1aab75c8-cfef-451c-ab95-ac034b8e1731");
    static readonly Guid MT_AUDIO_BLOCK_ALIGNMENT = new("322de230-9eeb-43bd-ab7a-ff412251541d");
    static readonly Guid MT_AAC_PAYLOAD_TYPE = new("bfbabe79-7434-4d1c-94f0-72a3b9e17188");
    static readonly Guid MT_AAC_PROFILE_LEVEL = new("7632f0e6-9538-4d61-acda-ea29c8c14456");
    static readonly Guid READWRITE_ENABLE_HARDWARE_TRANSFORMS = new("a634a91c-822b-41b9-a494-4de4643612b0");
    // 값
    static readonly Guid MediaType_Audio = new("73647561-0000-0010-8000-00aa00389b71");
    static readonly Guid MediaType_Video = new("73646976-0000-0010-8000-00aa00389b71");
    static readonly Guid AudioFormat_AAC = new("00001610-0000-0010-8000-00aa00389b71");
    static readonly Guid AudioFormat_PCM = new("00000001-0000-0010-8000-00aa00389b71");
    static readonly Guid VideoFormat_H264 = new("34363248-0000-0010-8000-00aa00389b71");
    static readonly Guid VideoFormat_NV12 = new("3231564e-0000-0010-8000-00aa00389b71");

    public static void Startup() => Check(MFStartup(0x00020070, 0), "MFStartup");
    public static void Shutdown() => MFShutdown();

    static void* Fn(IntPtr p, int slot) => (*(void***)p)[slot];

    static void Check(int hr, string what)
    {
        if (hr < 0) throw new COMException(what + $" 0x{hr:X8}", hr);
    }

    public static void Release(IntPtr p)
    {
        if (p != IntPtr.Zero) ((delegate* unmanaged[Stdcall]<IntPtr, uint>)Fn(p, 2))(p);
    }

    static void SetUInt32(IntPtr a, Guid key, uint v) =>
        Check(((delegate* unmanaged[Stdcall]<IntPtr, Guid*, uint, int>)Fn(a, 21))(a, &key, v), "SetUINT32");

    static void SetUInt64(IntPtr a, Guid key, ulong v) =>
        Check(((delegate* unmanaged[Stdcall]<IntPtr, Guid*, ulong, int>)Fn(a, 22))(a, &key, v), "SetUINT64");

    static void SetGuid(IntPtr a, Guid key, Guid v) =>
        Check(((delegate* unmanaged[Stdcall]<IntPtr, Guid*, Guid*, int>)Fn(a, 24))(a, &key, &v), "SetGUID");

    static ulong Pair(uint hi, uint lo) => (ulong)hi << 32 | lo;

    /// MP4 파일 하나를 쓰는 라이터. 한 스레드에서만 쓴다.
    public sealed class Writer : IDisposable
    {
        IntPtr writer;
        public readonly uint Video;
        public readonly uint Audio = uint.MaxValue;
        readonly int w, h;
        bool finished;

        public bool HasAudio => Audio != uint.MaxValue;

        public Writer(string path, int width, int height, int fps, int bitrate, bool audio, bool hardware)
        {
            w = width;
            h = height;
            Check(MFCreateAttributes(out var attrs, 2), "MFCreateAttributes");
            try
            {
                SetUInt32(attrs, READWRITE_ENABLE_HARDWARE_TRANSFORMS, hardware ? 1u : 0u);
                Check(MFCreateSinkWriterFromURL(path, IntPtr.Zero, attrs, out writer), "MFCreateSinkWriterFromURL");
            }
            finally { Release(attrs); }
            try
            {
                Video = AddVideo(width, height, fps, bitrate);
                if (audio) Audio = AddAudio();
                Check(((delegate* unmanaged[Stdcall]<IntPtr, int>)Fn(writer, 5))(writer), "BeginWriting");
            }
            catch
            {
                Release(writer);
                writer = IntPtr.Zero;
                throw;
            }
        }

        uint AddStream(IntPtr outType, IntPtr inType)
        {
            uint index;
            Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint*, int>)Fn(writer, 3))(writer, outType, &index), "AddStream");
            Check(((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr, IntPtr, int>)Fn(writer, 4))(writer, index, inType, IntPtr.Zero), "SetInputMediaType");
            return index;
        }

        uint AddVideo(int width, int height, int fps, int bitrate)
        {
            IntPtr o = IntPtr.Zero, i = IntPtr.Zero;
            try
            {
                Check(MFCreateMediaType(out o), "MFCreateMediaType");
                SetGuid(o, MT_MAJOR_TYPE, MediaType_Video);
                SetGuid(o, MT_SUBTYPE, VideoFormat_H264);
                SetUInt32(o, MT_AVG_BITRATE, (uint)bitrate);
                SetUInt32(o, MT_INTERLACE_MODE, 2);   // progressive
                SetUInt64(o, MT_FRAME_SIZE, Pair((uint)width, (uint)height));
                SetUInt64(o, MT_FRAME_RATE, Pair((uint)fps, 1));
                SetUInt64(o, MT_PIXEL_ASPECT_RATIO, Pair(1, 1));
                SetUInt32(o, MT_MPEG2_PROFILE, 77);   // Main

                Check(MFCreateMediaType(out i), "MFCreateMediaType");
                SetGuid(i, MT_MAJOR_TYPE, MediaType_Video);
                SetGuid(i, MT_SUBTYPE, VideoFormat_NV12);
                SetUInt32(i, MT_INTERLACE_MODE, 2);
                SetUInt64(i, MT_FRAME_SIZE, Pair((uint)width, (uint)height));
                SetUInt64(i, MT_FRAME_RATE, Pair((uint)fps, 1));
                SetUInt64(i, MT_PIXEL_ASPECT_RATIO, Pair(1, 1));
                SetUInt32(i, MT_DEFAULT_STRIDE, (uint)width);
                return AddStream(o, i);
            }
            finally { Release(o); Release(i); }
        }

        uint AddAudio()
        {
            IntPtr o = IntPtr.Zero, i = IntPtr.Zero;
            try
            {
                Check(MFCreateMediaType(out o), "MFCreateMediaType");
                SetGuid(o, MT_MAJOR_TYPE, MediaType_Audio);
                SetGuid(o, MT_SUBTYPE, AudioFormat_AAC);
                SetUInt32(o, MT_AUDIO_BITS_PER_SAMPLE, 16);
                SetUInt32(o, MT_AUDIO_SAMPLES_PER_SECOND, 48000);
                SetUInt32(o, MT_AUDIO_NUM_CHANNELS, 2);
                SetUInt32(o, MT_AUDIO_AVG_BYTES_PER_SECOND, 24000);   // 192 kbps
                SetUInt32(o, MT_AAC_PAYLOAD_TYPE, 0);
                SetUInt32(o, MT_AAC_PROFILE_LEVEL, 0x29);

                Check(MFCreateMediaType(out i), "MFCreateMediaType");
                SetGuid(i, MT_MAJOR_TYPE, MediaType_Audio);
                SetGuid(i, MT_SUBTYPE, AudioFormat_PCM);
                SetUInt32(i, MT_AUDIO_BITS_PER_SAMPLE, 16);
                SetUInt32(i, MT_AUDIO_SAMPLES_PER_SECOND, 48000);
                SetUInt32(i, MT_AUDIO_NUM_CHANNELS, 2);
                SetUInt32(i, MT_AUDIO_BLOCK_ALIGNMENT, 4);
                SetUInt32(i, MT_AUDIO_AVG_BYTES_PER_SECOND, 192000);
                return AddStream(o, i);
            }
            finally { Release(o); Release(i); }
        }

        /// 길이 len 의 버퍼를 잡아 fill 로 채우고 stream 에 쓴다. 시간 단위는 100ns.
        public void Write(uint stream, int len, long time, long duration, SpanFiller fill)
        {
            IntPtr buffer = IntPtr.Zero, sample = IntPtr.Zero;
            try
            {
                Check(MFCreateMemoryBuffer((uint)len, out buffer), "MFCreateMemoryBuffer");
                byte* p;
                uint max, cur;
                Check(((delegate* unmanaged[Stdcall]<IntPtr, byte**, uint*, uint*, int>)Fn(buffer, 3))(buffer, &p, &max, &cur), "Lock");
                try { fill(new Span<byte>(p, len)); }
                finally { ((delegate* unmanaged[Stdcall]<IntPtr, int>)Fn(buffer, 4))(buffer); }
                Check(((delegate* unmanaged[Stdcall]<IntPtr, uint, int>)Fn(buffer, 6))(buffer, (uint)len), "SetCurrentLength");
                Check(MFCreateSample(out sample), "MFCreateSample");
                Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int>)Fn(sample, 42))(sample, buffer), "AddBuffer");
                Check(((delegate* unmanaged[Stdcall]<IntPtr, long, int>)Fn(sample, 36))(sample, time), "SetSampleTime");
                Check(((delegate* unmanaged[Stdcall]<IntPtr, long, int>)Fn(sample, 38))(sample, duration), "SetSampleDuration");
                Check(((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr, int>)Fn(writer, 6))(writer, stream, sample), "WriteSample");
            }
            finally { Release(sample); Release(buffer); }
        }

        public int FrameBytes => w * h * 3 / 2;

        /// 파일을 마무리한다. 실패하면 예외.
        public void Finish()
        {
            if (finished || writer == IntPtr.Zero) return;
            finished = true;
            Check(((delegate* unmanaged[Stdcall]<IntPtr, int>)Fn(writer, 11))(writer), "Finalize");
        }

        public void Dispose()
        {
            Release(writer);
            writer = IntPtr.Zero;
        }
    }

    public delegate void SpanFiller(Span<byte> dst);
}
