using Tacked.Core;

// 언어를 고정하는 시험이 있어서 한 번에 하나씩 돌린다.
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace Tacked.Tests;

public class ShortcutTests
{
    const uint C = Shortcut.Control, A = Shortcut.Alt, S = Shortcut.Shift, W = Shortcut.Win;

    [Theory]
    [InlineData("Ctrl+Alt+A", 0x41, C | A)]
    [InlineData("Ctrl+Alt+W", 0x57, C | A)]
    [InlineData("ctrl+shift+F5", 0x74, C | S)]
    [InlineData("Control+Alt+Space", 0x20, C | A)]
    [InlineData("Alt+Shift+PrintScreen", 0x2C, A | S)]
    [InlineData("Win+Ctrl+1", 0x31, W | C)]
    [InlineData("Ctrl+Alt+Num5", 0x65, C | A)]
    [InlineData("Ctrl+Alt+;", 0xBA, C | A)]
    public void Parse_reads_text(string text, uint vk, uint mods) =>
        Assert.Equal(new Shortcut(vk, mods), Shortcut.Parse(text));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("A")]            // 보조 키 없음
    [InlineData("Shift+A")]      // Shift 만으로는 글자와 겹친다
    [InlineData("Ctrl+Alt+")]
    [InlineData("Ctrl+Alt+Foo")]
    [InlineData("Ctrl+Alt+Ctrl")]
    public void Parse_rejects_unusable(string? text) => Assert.Null(Shortcut.Parse(text));

    [Fact]
    public void Display_is_in_fixed_order_and_round_trips()
    {
        var s = new Shortcut(0x41, W | S | A | C);
        Assert.Equal("Ctrl+Alt+Shift+Win+A", s.Display);
        Assert.Equal(s, Shortcut.Parse(s.Display));
        Assert.Equal("Ctrl+Alt+A", Actions.Standard(ActionKind.Capture)!.ToString());
        Assert.Equal("Ctrl+Alt+W", Actions.Standard(ActionKind.Record)!.ToString());
    }

    [Fact]
    public void Every_named_key_round_trips()
    {
        for (uint vk = 1; vk < 256; vk++)
        {
            if (Shortcut.KeyName(vk) == null) continue;
            var s = new Shortcut(vk, C | A);
            Assert.Equal(s, Shortcut.Parse(s.Display));
        }
    }

    [Fact]
    public void Modifier_keys_are_not_usable()
    {
        foreach (uint vk in new uint[] { 0x10, 0x11, 0x12, 0x5B, 0xA0, 0xA4, 0x15, 0x19 })
        {
            Assert.True(Shortcut.IsModifierKey(vk));
            Assert.False(new Shortcut(vk, C | A).IsUsable);
        }
        Assert.False(Shortcut.IsModifierKey(0x41));
    }

    [Fact]
    public void Korean_input_keys_use_key_position_names()
    {
        // 한글 입력 중에도 키 자리 이름(A, W)으로 나와야 한다
        Assert.Equal("A", Shortcut.KeyName(0x41));
        Assert.Equal("W", Shortcut.KeyName(0x57));
        Assert.Null(Shortcut.KeyName(0x15)); // 한/영
    }

    [Fact]
    public void SystemUse_flags_windows_and_common_app_keys()
    {
        L.Forced = LangChoice.Ko;
        try
        {
            Assert.Equal("Windows 키 조합", new Shortcut(0x53, W | S).SystemUse);
            Assert.Equal("창 닫기", new Shortcut(0x73, A).SystemUse);        // Alt+F4
            Assert.Equal("복사", new Shortcut(0x43, C).SystemUse);           // Ctrl+C
            Assert.Equal("작업 관리자", new Shortcut(0x1B, C | S).SystemUse); // Ctrl+Shift+Esc
            Assert.NotNull(new Shortcut(0x2C, A).SystemUse);                 // Alt+PrintScreen
            // 기본 단축키는 걸리지 않는다
            Assert.Null(Actions.Standard(ActionKind.Capture)!.SystemUse);
            Assert.Null(Actions.Standard(ActionKind.Record)!.SystemUse);
            Assert.Null(new Shortcut(0x43, C | A).SystemUse);                // Ctrl+Alt+C
        }
        finally { L.Forced = null; }
    }
}
