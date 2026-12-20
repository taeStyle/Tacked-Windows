// 화면 언어. 기본은 Windows 언어를 따라가고(한국어 Windows면 한국어, 그 밖에는 영어), 설정에서 직접 고를 수도 있다.
using System.Globalization;

namespace Tacked.Core;

public enum LangChoice { Auto, Ko, En }

public static class L
{
    /// 시험할 때 언어를 고정한다.
    public static LangChoice? Forced { get; set; }
    /// 설정에서 고른 언어. 앱이 설정을 읽은 뒤 채운다.
    public static LangChoice Choice { get; set; } = LangChoice.Auto;

    public static bool Korean => (Forced ?? Choice) switch
    {
        LangChoice.Ko => true,
        LangChoice.En => false,
        _ => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ko",
    };

    /// 한국어와 영어 중 지금 언어에 맞는 쪽을 고른다.
    public static string T(string ko, string en) => Korean ? ko : en;

    /// 언어 고르는 칸에 보일 이름. 고른 언어와 상관없이 그 언어 이름으로 보인다.
    public static string Name(LangChoice c) => c switch
    {
        LangChoice.Auto => T("Windows 언어 따라가기", "Same as Windows"),
        LangChoice.En => "English",
        _ => "한국어",
    };
}
