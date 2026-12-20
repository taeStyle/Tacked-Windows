// Tacked가 단축키와 트레이 메뉴로 하는 일. 맥 Shortcut.swift 의 Action 과 같다.
namespace Tacked.Core;

public enum ActionKind { Capture, Record, FullScreen, Delayed, Ocr }

public static class Actions
{
    /// 설정 창의 단축키 목록 차례(맥과 같다).
    public static readonly ActionKind[] All = [ActionKind.Capture, ActionKind.Record, ActionKind.FullScreen, ActionKind.Delayed, ActionKind.Ocr];

    /// 트레이 메뉴 차례. 글자 추출 다음에 줄을 긋는다.
    public static readonly ActionKind[] MenuOrder = [ActionKind.Capture, ActionKind.FullScreen, ActionKind.Delayed, ActionKind.Ocr, ActionKind.Record];

    public static string Name(ActionKind a) => a switch
    {
        ActionKind.Capture => L.T("영역·창 캡처", "Capture Area or Window"),
        ActionKind.Record => L.T("영역 녹화 시작·정지", "Start or Stop Recording"),
        ActionKind.FullScreen => L.T("화면 전체 캡처", "Capture Full Screen"),
        ActionKind.Delayed => L.T("지연 캡처", "Delayed Capture"),
        _ => L.T("글자 추출", "Extract Text"),
    };

    /// 기본 단축키. 캡처 Ctrl+Alt+A, 녹화 Ctrl+Alt+W(맥 ⌥A, ⌥W 와 같은 글자). 나머지는 설정에서 정한다.
    /// Windows 가 쓰는 PrtScn, Win+Shift+S, Win+Alt+R, Win+G, Win+Shift+R 은 피했다.
    public static Shortcut? Standard(ActionKind a) => a switch
    {
        ActionKind.Capture => new Shortcut(0x41, Shortcut.Control | Shortcut.Alt),
        ActionKind.Record => new Shortcut(0x57, Shortcut.Control | Shortcut.Alt),
        _ => null,
    };
}
