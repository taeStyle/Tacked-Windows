// 트레이 알림과 짧은 표시에 쓰는 글. 키 이름 뒤에는 조사를 붙이지 않는다(키마다 받침이 달라서).
namespace Tacked.Core;

public static class Notices
{
    /// 단축키 등록에 실패했을 때 트레이 알림 본문. 실패한 것이 없으면 null.
    public static string? HotkeyFailed(IReadOnlyList<(ActionKind Action, Shortcut Key)> failed)
    {
        if (failed.Count == 0) return null;
        var ko = string.Join(", ", failed.Select(f => $"{Actions.Name(f.Action)}({f.Key.Display})"));
        var en = string.Join(", ", failed.Select(f => $"{f.Key.Display} ({Actions.Name(f.Action)})"));
        return L.T($"단축키를 등록하지 못했어요: {ko}. 다른 앱이 쓰고 있을 수 있어요. 눌러서 설정에서 다른 키를 골라 주세요.",
                   $"Couldn't register {en}. Another app may be using it. Click to pick a different key in Settings.");
    }

    public static string HotkeyFailedTitle => L.T("단축키를 쓸 수 없어요", "Shortcut unavailable");

    /// 처음 켰을 때 안내.
    public static string Welcome(Shortcut? capture, Shortcut? record)
    {
        var s = L.T("Tacked가 알림 영역에 있어요. 아이콘을 누르면 메뉴가 열려요.", "Tacked lives in the notification area. Click the icon to open the menu.");
        var parts = new List<string>();
        if (capture != null) parts.Add(L.T($"캡처 {capture.Display}", $"Capture {capture.Display}"));
        if (record != null) parts.Add(L.T($"녹화 {record.Display}", $"Record {record.Display}"));
        return parts.Count == 0 ? s : s + "\n" + string.Join(" · ", parts);
    }
}
