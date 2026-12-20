// 단축키. 키 자리(가상 키 코드)와 RegisterHotKey 의 보조 키 값을 담는다. Dranslate Windows판에서 가져왔다.
// 설정 파일에는 "Ctrl+Alt+A" 같은 글로 적는다.
namespace Tacked.Core;

public sealed record Shortcut(uint Vk, uint Mods)
{
    public const uint Alt = 0x1, Control = 0x2, Shift = 0x4, Win = 0x8;

    /// <summary>화면에 보일 키 이름. 예: "A"</summary>
    public string Key => KeyName(Vk) ?? $"0x{Vk:X2}";

    /// <summary>예: "Ctrl+Alt+A". 설정 파일에도 이 글로 적는다.</summary>
    public string Display
    {
        get
        {
            var s = "";
            if ((Mods & Control) != 0) s += "Ctrl+";
            if ((Mods & Alt) != 0) s += "Alt+";
            if ((Mods & Shift) != 0) s += "Shift+";
            if ((Mods & Win) != 0) s += "Win+";
            return s + Key;
        }
    }

    public override string ToString() => Display;

    /// <summary>Ctrl, Alt, Win 가운데 하나는 있어야 한다. Shift 만으로는 글자를 칠 때 겹친다.</summary>
    public bool IsUsable => (Mods & (Control | Alt | Win)) != 0 && KeyName(Vk) != null && !IsModifierKey(Vk);

    /// <summary>Windows 나 흔한 앱이 이미 쓰는 조합이면 그 쓰임새를 알려 준다.</summary>
    public string? SystemUse
    {
        get
        {
            if ((Mods & Win) != 0) return L.T("Windows 키 조합", "Windows key shortcuts");
            const uint c = Control, a = Alt, s = Shift;
            (uint M, string K, string Ko, string En)[] taken =
            [
                (c | a, "Delete", "보안 화면", "Security screen"), (c | s, "Esc", "작업 관리자", "Task Manager"),
                (a, "Tab", "창 바꾸기", "Switch windows"), (a, "F4", "창 닫기", "Close window"),
                (a, "Esc", "창 바꾸기", "Switch windows"), (c, "Esc", "시작 메뉴", "Start menu"),
                (a, "Space", "창 메뉴", "Window menu"), (a | s, "Tab", "창 바꾸기", "Switch windows"),
                (c | a, "Tab", "창 바꾸기", "Switch windows"), (a, "PrintScreen", "창 찍기", "Capture window"),
                (c, "C", "복사", "Copy"), (c, "V", "붙여 넣기", "Paste"), (c, "X", "잘라내기", "Cut"),
                (c, "Z", "실행 취소", "Undo"), (c, "Y", "다시 실행", "Redo"), (c, "A", "모두 선택", "Select All"),
                (c, "S", "저장", "Save"), (c, "F", "찾기", "Find"), (c, "P", "인쇄", "Print"),
                (c, "W", "창 닫기", "Close"), (c, "N", "새로 만들기", "New"), (c, "O", "열기", "Open"),
                (c, "T", "새 탭", "New tab"), (c, "Tab", "탭 바꾸기", "Switch tabs"),
            ];
            foreach (var t in taken)
                if (t.M == Mods && t.K == Key) return L.T(t.Ko, t.En);
            return null;
        }
    }

    /// <summary>"Ctrl+Alt+A" 같은 글을 단축키로 바꾼다. 읽을 수 없거나 쓸 수 없는 조합이면 null.</summary>
    public static Shortcut? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var rest = text.Trim();
        uint mods = 0;
        while (true)
        {
            var before = rest;
            foreach (var (name, bit) in new[] { ("Ctrl+", Control), ("Control+", Control), ("Alt+", Alt), ("Shift+", Shift), ("Win+", Win) })
                if (rest.StartsWith(name, StringComparison.OrdinalIgnoreCase) && rest.Length > name.Length)
                {
                    mods |= bit;
                    rest = rest[name.Length..];
                }
            if (rest == before) break;
        }
        for (uint vk = 1; vk < 256; vk++)
            if (string.Equals(KeyName(vk), rest, StringComparison.OrdinalIgnoreCase))
            {
                var s = new Shortcut(vk, mods);
                return s.IsUsable ? s : null;
            }
        return null;
    }

    /// <summary>
    /// 가상 키 코드의 이름. 한글 입력 상태에서도 같은 이름이 나오도록 글자가 아니라 키 자리로 정한다.
    /// 보조 키만이거나 단축키로 쓸 수 없는 키면 null.
    /// </summary>
    public static string? KeyName(uint vk) => vk switch
    {
        >= 0x41 and <= 0x5A => ((char)vk).ToString(),       // A-Z
        >= 0x30 and <= 0x39 => ((char)vk).ToString(),       // 0-9
        >= 0x60 and <= 0x69 => "Num" + (vk - 0x60),         // 숫자판 0-9
        >= 0x70 and <= 0x87 => "F" + (vk - 0x6F),           // F1-F24
        0x20 => "Space", 0x09 => "Tab", 0x1B => "Esc", 0x0D => "Enter", 0x08 => "Backspace",
        0x2E => "Delete", 0x2D => "Insert", 0x24 => "Home", 0x23 => "End", 0x21 => "PageUp", 0x22 => "PageDown",
        0x25 => "Left", 0x26 => "Up", 0x27 => "Right", 0x28 => "Down", 0x2C => "PrintScreen", 0x13 => "Pause",
        0xBA => ";", 0xBB => "=", 0xBC => ",", 0xBD => "-", 0xBE => ".", 0xBF => "/", 0xC0 => "`",
        0xDB => "[", 0xDC => "\\", 0xDD => "]", 0xDE => "'",
        0x6A => "Num*", 0x6B => "Num+", 0x6D => "Num-", 0x6E => "Num.", 0x6F => "Num/",
        _ => null,
    };

    /// <summary>Ctrl, Alt, Shift, Win, 한/영, 한자 같은 보조 키. 단축키를 받을 때 이것만 누른 것은 건너뛴다.</summary>
    public static bool IsModifierKey(uint vk) => vk is 0x10 or 0x11 or 0x12 or 0x5B or 0x5C
        or 0xA0 or 0xA1 or 0xA2 or 0xA3 or 0xA4 or 0xA5 or 0x15 or 0x19;
}
