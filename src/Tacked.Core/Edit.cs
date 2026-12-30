// 3·4단계 표시(편집)와 핀의 계산. 값은 맥 Editor.swift·Capture.swift·Pin.swift 와 같다.
// 크기 상수는 맥의 '점' 단위다. 그림 픽셀로 쓸 때는 화면 배율(scale)을 곱한다.
namespace Tacked.Core;

public enum Tool { Rect, Arrow, Text, Mosaic, Number, Highlight }

/// 0~1 sRGB 색.
public readonly record struct Rgb(double R, double G, double B)
{
    public double Luma => 0.299 * R + 0.587 * G + 0.114 * B;
    public byte R8 => To8(R);
    public byte G8 => To8(G);
    public byte B8 => To8(B);
    static byte To8(double v) => (byte)Math.Round(Math.Clamp(v, 0, 1) * 255);
}

/// 실수 사각형(WPF 단위나 그림 픽셀).
public readonly record struct Box(double X, double Y, double W, double H)
{
    public double Right => X + W;
    public double Bottom => Y + H;
}

public readonly record struct ArrowShape(double EndX, double EndY, double LeftX, double LeftY, double RightX, double RightY, double Head);

public static class EditMath
{
    /// 툴바 차례이자 키 1~6.
    public static readonly Tool[] Tools = [Tool.Rect, Tool.Arrow, Tool.Text, Tool.Mosaic, Tool.Number, Tool.Highlight];

    /// 빨강, 노랑, 초록, 파랑, 검정.
    public static readonly Rgb[] Colors =
    [
        new(1.00, 0.23, 0.19), new(1.00, 0.80, 0.00), new(0.20, 0.78, 0.35), new(0.00, 0.48, 1.00), new(0.10, 0.10, 0.10),
    ];

    public const double RectLine = 3, RectRadius = 2;
    public const double ArrowLine = 4, ArrowWing = 0.45;
    public const double TextSize = 20, TextShadowBlur = 2, TextShadowAlpha = 0.45;
    public const double NumberSize = 28, NumberRing = 2, NumberText = 15;
    public const double HighlightLine = 18, HighlightAlpha = 0.45;

    public static Tool? ToolForKey(char c) => c is >= '1' and <= '6' ? Tools[c - '1'] : null;

    /// 어두운 글자에는 흰 그림자, 밝은 글자에는 검은 그림자.
    public static bool LightShadow(Rgb c) => c.Luma < 0.4;

    /// 번호 안 숫자: 밝은 원에는 검정, 아니면 흰색.
    public static bool DarkNumber(Rgb c) => c.Luma > 0.75;

    /// 너무 작은 표시는 버린다(맥과 같다: 사각형·모자이크는 가로·세로 모두 3 미만, 화살표는 길이 6 미만). scale 은 픽셀/점.
    public static bool TooSmall(Tool t, double x1, double y1, double x2, double y2, double scale)
    {
        double w = Math.Abs(x2 - x1) / scale, h = Math.Abs(y2 - y1) / scale;
        return t switch
        {
            Tool.Rect or Tool.Mosaic => w < 3 && h < 3,
            Tool.Arrow => Math.Sqrt(w * w + h * h) < 6,
            _ => false,
        };
    }

    /// 화살표: 선은 머리 길이의 0.8 만큼 앞에서 끝나고, 머리는 ±0.45 rad 날개의 채운 삼각형. 길이 1 이하는 그리지 않는다.
    public static ArrowShape? Arrow(double ax, double ay, double bx, double by, double scale)
    {
        double dx = bx - ax, dy = by - ay, len = Math.Sqrt(dx * dx + dy * dy);
        if (len <= scale) return null;
        double head = Math.Min(20, Math.Max(10, len / scale * 0.4)) * scale;
        double a = Math.Atan2(dy, dx);
        return new ArrowShape(
            bx - Math.Cos(a) * head * 0.8, by - Math.Sin(a) * head * 0.8,
            bx - head * Math.Cos(a - ArrowWing), by - head * Math.Sin(a - ArrowWing),
            bx - head * Math.Cos(a + ArrowWing), by - head * Math.Sin(a + ArrowWing),
            head);
    }

    /// 툴바 자리(y 는 아래로 커진다): 영역 아래 8, 넘치면 영역 위 8, 그것도 안 되면 영역 안쪽 아래 10.
    /// 가로는 영역 오른쪽 끝에 맞추고 화면 안(4 여백)으로 당긴다.
    public static (double X, double Y) ToolbarOrigin(double w, double h, Box r, Box b)
    {
        double y = r.Bottom + 8;
        if (y + h > b.Bottom - 4)
        {
            y = r.Y - h - 8;
            if (y < b.Y + 4) y = Math.Min(r.Bottom, b.Bottom) - h - 10;
        }
        double x = Math.Clamp(r.Right - w, b.X + 4, Math.Max(b.X + 4, b.Right - w - 4));
        return (x, y);
    }

    /// 저장 안내 자리: 툴바 아래 8, 넘치면 툴바 위 8. 툴바의 저장 단추를 가리지 않는다.
    public static (double X, double Y) NoticeOrigin(double w, double h, Box toolbar, Box b)
    {
        double y = toolbar.Bottom + 8;
        if (y + h > b.Bottom - 4) y = toolbar.Y - h - 8;
        double x = Math.Clamp(toolbar.Right - w, b.X + 4, Math.Max(b.X + 4, b.Right - w - 4));
        return (x, y);
    }

    /// 녹화 조작판 자리: 영역 아래 가운데(12), 안 되면 위, 그것도 안 되면 영역 안쪽 아래.
    public static (double X, double Y) PanelOrigin(double w, double h, Box r, Box b)
    {
        double y = r.Bottom + 12;
        if (y + h > b.Bottom - 4)
        {
            y = r.Y - h - 12;
            if (y < b.Y + 4) y = Math.Min(r.Bottom, b.Bottom) - h - 12;
        }
        double x = Math.Clamp(r.X + (r.W - w) / 2, b.X + 4, Math.Max(b.X + 4, b.Right - w - 4));
        return (x, y);
    }

    /// 모자이크 칸 크기(픽셀): max(8, 9 × 배율).
    public static int MosaicBlock(double scale) => Math.Max(8, (int)Math.Round(9 * scale));

    /// BGRA 그림을 칸마다 평균색으로 칠한다(모자이크용으로 그림 전체를 미리 만든다).
    public static void Pixelate(Span<byte> bgra, int w, int h, int stride, int block)
    {
        for (int by = 0; by < h; by += block)
        for (int bx = 0; bx < w; bx += block)
        {
            int ex = Math.Min(bx + block, w), ey = Math.Min(by + block, h);
            long b = 0, g = 0, r = 0, a = 0, n = 0;
            for (int y = by; y < ey; y++)
            for (int x = bx; x < ex; x++)
            {
                int i = y * stride + x * 4;
                b += bgra[i]; g += bgra[i + 1]; r += bgra[i + 2]; a += bgra[i + 3]; n++;
            }
            byte B = (byte)(b / n), G = (byte)(g / n), R = (byte)(r / n), A = (byte)(a / n);
            for (int y = by; y < ey; y++)
            for (int x = bx; x < ex; x++)
            {
                int i = y * stride + x * 4;
                bgra[i] = B; bgra[i + 1] = G; bgra[i + 2] = R; bgra[i + 3] = A;
            }
        }
    }
}

public static class PinMath
{
    public const double MinZoom = 0.2, MaxZoom = 4;

    /// 휠 한 칸(120)에 10%씩. 맥은 줄 단위 4%지만 Windows 휠 한 칸은 맥보다 크게 느껴지게 맞췄다.
    public static double Zoom(double z, int wheelDelta) =>
        Math.Clamp(z * (1 + wheelDelta / 120.0 * 0.1), MinZoom, MaxZoom);

    public static readonly int[] Opacities = [100, 75, 50, 25];
}

/// 편집 툴바·핀·글자 추출에 보이는 글.
public static class EditText
{
    public static string ToolName(Tool t) => t switch
    {
        Tool.Rect => L.T("사각형", "Rectangle"),
        Tool.Arrow => L.T("화살표", "Arrow"),
        Tool.Text => L.T("텍스트", "Text"),
        Tool.Mosaic => L.T("모자이크", "Pixelate"),
        Tool.Number => L.T("번호", "Number"),
        _ => L.T("형광펜", "Highlighter"),
    };

    public static string ToolTip(Tool t) => $"{ToolName(t)} ({Array.IndexOf(EditMath.Tools, t) + 1})";

    public static string ColorName(int i) => i switch
    {
        0 => L.T("빨강", "Red"),
        1 => L.T("노랑", "Yellow"),
        2 => L.T("초록", "Green"),
        3 => L.T("파랑", "Blue"),
        _ => L.T("검정", "Black"),
    };

    public static string Undo => L.T("되돌리기 (Ctrl+Z)", "Undo (Ctrl+Z)");
    public static string Pin => L.T("화면에 띄워 두기 (P)", "Pin to Screen (P)");
    public static string Ocr => L.T("텍스트 추출 (T)", "Extract Text (T)");
    public static string Close => L.T("닫기 (Esc)", "Close (Esc)");
    public static string Save => L.T("파일로 저장하고 복사 (Ctrl+S)", "Save to File and Copy (Ctrl+S)");
    public static string Copy => L.T("클립보드에 복사 (Enter)", "Copy to Clipboard (Enter)");

    // 처음 편집할 때 뜨는 저장 안내
    public static string NoticeTitle => L.T("편집한 뒤에는 저장 버튼을 눌러 주세요", "Press Save when you finish editing");
    public static string NoticeBody => L.T("지금 클립보드에는 편집 전 그림이 있어요. 메뉴의 저장(Ctrl+S)을 누르면 편집한 그림이 파일로 저장되고 클립보드에도 복사돼요.",
                                           "The clipboard has the picture without your edits. Save (Ctrl+S) in the toolbar saves the edited picture to a file and copies it too.");
    public static string NoticeHide => L.T("앞으로 보지 않기", "Don't show this again");
    public static string NoticeOk => L.T("확인", "OK");
}

public static class PinText
{
    public static string Tip => L.T("끌어서 옮기기 · 스크롤로 크기 · 두 번 누르거나 Esc 로 닫기 · 오른쪽 클릭: 메뉴",
                                    "Drag to move · Scroll to resize · Double-click or Esc to close · Right-click: menu");
    public static string Copy => L.T("복사", "Copy");
    public static string Save => L.T("파일로 저장", "Save to File");
    public static string Ocr => L.T("텍스트 추출", "Extract Text");
    public static string Opacity => L.T("투명도", "Opacity");
    public static string ActualSize => L.T("원래 크기", "Actual Size");
    public static string Close => L.T("닫기", "Close");
    public static string CloseAll => L.T("핀 모두 닫기", "Close All Pins");
    public static string CloseAllCount(int n) => L.T($"핀 모두 닫기 ({n})", $"Close All Pins ({n})");
    public static string Copied => L.T("복사했어요", "Copied");
}

public static class OcrText
{
    public static string Reading => L.T("글자를 읽는 중…", "Reading text…");
    public static string NoText => L.T("글자를 찾지 못했어요", "No text found");
    public static string Copied(int n) => L.T($"글자 {n}자를 복사했어요", $"Copied {n} characters");
    public static string Failed => L.T("글자를 읽지 못했어요", "Couldn't read text");
    /// 한국어 글자 인식이 깔려 있지 않을 때 한 줄.
    public static string NoKorean => L.T("한국어 글자 인식이 없어 영어로 읽었어요 · 설정 > 시간 및 언어 > 언어 및 지역에서 한국어를 추가하면 한국어도 읽어요",
                                         "Korean OCR isn't installed, so this was read as English · Add Korean in Settings > Time & language > Language & region");
}
