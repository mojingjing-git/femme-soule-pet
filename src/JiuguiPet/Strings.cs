using System.Globalization;

namespace JiuguiPet;

/// <summary>
/// Automatic UI localization: uses Chinese on Chinese Windows installations (zh-*),
/// and English on all non-Chinese operating systems. Supports optional --lang=en / --lang=zh override.
/// </summary>
internal static class L10n
{
    private static bool _isChinese = DetectChinese();

    private static bool DetectChinese()
    {
        return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("zh", StringComparison.OrdinalIgnoreCase);
    }

    public static void InitFromArgs(string[] args)
    {
        foreach (string a in args)
        {
            if (a.Equals("--lang=en", StringComparison.OrdinalIgnoreCase)) _isChinese = false;
            else if (a.Equals("--lang=zh", StringComparison.OrdinalIgnoreCase)) _isChinese = true;
        }
    }

    public static bool IsChinese => _isChinese;

    public static string T(string zh, string en) => _isChinese ? zh : en;
}
