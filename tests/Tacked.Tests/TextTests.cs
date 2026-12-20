using Tacked.Core;

namespace Tacked.Tests;

public class TextTests
{
    static T With<T>(LangChoice lang, Func<T> f)
    {
        L.Forced = lang;
        try { return f(); } finally { L.Forced = null; }
    }

    [Fact]
    public void Language_choice_wins_over_windows()
    {
        var old = L.Choice;
        try
        {
            L.Choice = LangChoice.Ko;
            Assert.True(L.Korean);
            Assert.Equal("가", L.T("가", "a"));
            L.Choice = LangChoice.En;
            Assert.False(L.Korean);
            Assert.Equal("a", L.T("가", "a"));
        }
        finally { L.Choice = old; }
    }

    [Fact]
    public void Language_names()
    {
        Assert.Equal("Windows 언어 따라가기", With(LangChoice.Ko, () => L.Name(LangChoice.Auto)));
        Assert.Equal("Same as Windows", With(LangChoice.En, () => L.Name(LangChoice.Auto)));
        // 언어 이름은 지금 언어와 상관없이 그 언어로 보인다
        Assert.Equal("한국어", With(LangChoice.En, () => L.Name(LangChoice.Ko)));
        Assert.Equal("English", With(LangChoice.Ko, () => L.Name(LangChoice.En)));
    }

    [Fact]
    public void Every_action_has_both_names()
    {
        foreach (var a in Actions.All)
        {
            Assert.False(string.IsNullOrWhiteSpace(With(LangChoice.Ko, () => Actions.Name(a))));
            Assert.False(string.IsNullOrWhiteSpace(With(LangChoice.En, () => Actions.Name(a))));
        }
        Assert.Equal(Actions.All.Order(), Actions.MenuOrder.Order());
    }

    [Fact]
    public void Hotkey_failure_notice()
    {
        var w = Actions.Standard(ActionKind.Record)!;
        Assert.Null(Notices.HotkeyFailed([]));
        Assert.Equal("단축키를 등록하지 못했어요: 영역 녹화 시작·정지(Ctrl+Alt+W). 다른 앱이 쓰고 있을 수 있어요. 눌러서 설정에서 다른 키를 골라 주세요.",
            With(LangChoice.Ko, () => Notices.HotkeyFailed([(ActionKind.Record, w)])));
        Assert.Equal("Couldn't register Ctrl+Alt+W (Start or Stop Recording). Another app may be using it. Click to pick a different key in Settings.",
            With(LangChoice.En, () => Notices.HotkeyFailed([(ActionKind.Record, w)])));

        var both = With(LangChoice.Ko, () => Notices.HotkeyFailed([(ActionKind.Capture, Actions.Standard(ActionKind.Capture)!), (ActionKind.Record, w)]))!;
        Assert.Contains("영역·창 캡처(Ctrl+Alt+A), 영역 녹화 시작·정지(Ctrl+Alt+W)", both);
        Assert.Equal("단축키를 쓸 수 없어요", With(LangChoice.Ko, () => Notices.HotkeyFailedTitle));
    }

    [Fact]
    public void Welcome_lists_set_shortcuts_only()
    {
        var a = Actions.Standard(ActionKind.Capture);
        var w = Actions.Standard(ActionKind.Record);
        Assert.EndsWith("\n캡처 Ctrl+Alt+A · 녹화 Ctrl+Alt+W", With(LangChoice.Ko, () => Notices.Welcome(a, w)));
        Assert.EndsWith("\nCapture Ctrl+Alt+A", With(LangChoice.En, () => Notices.Welcome(a, null)));
        Assert.DoesNotContain("\n", With(LangChoice.Ko, () => Notices.Welcome(null, null)));
    }
}
