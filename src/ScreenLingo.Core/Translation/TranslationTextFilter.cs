using ScreenLingo.Core.Models;

namespace ScreenLingo.Core.Translation;

/// <summary>
/// Filters out OCR blocks that should not be overlaid (pure numbers, timestamps, symbols, or already in target language).
/// </summary>
public static class TranslationTextFilter
{
    public static bool ShouldTranslate(string? text, string targetLanguageCode)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        string trimmed = text.Trim();
        int letterCount = 0;
        int cjkCount = 0;
        int kanaCount = 0;
        int hangulCount = 0;
        int latinCount = 0;

        foreach (char c in trimmed)
        {
            if (char.IsLetter(c))
            {
                letterCount++;
                if (c is >= '\u4E00' and <= '\u9FFF' or >= '\u3400' and <= '\u4DBF')
                {
                    cjkCount++;
                }
                else if (c is >= '\u3040' and <= '\u30FF')
                {
                    kanaCount++;
                }
                else if (c is >= '\uAC00' and <= '\uD7AF')
                {
                    hangulCount++;
                }
                else if ((c is >= 'A' and <= 'Z') || (c is >= 'a' and <= 'z'))
                {
                    latinCount++;
                }
            }
        }

        // Skip pure digits, timestamps (12:34), dimensions (1920x1080), symbols, single ASCII punctuation/letter noise.
        if (letterCount == 0)
        {
            return false;
        }

        if (letterCount == 1 && latinCount == 1 && trimmed.Length <= 2)
        {
            return false;
        }

        var target = LanguageCatalog.ResolveTarget(targetLanguageCode);
        if (target.Code is "zh-Hans" or "zh-Hant")
        {
            // Already predominantly Chinese (and no Japanese kana or meaningful non-Chinese words).
            if (cjkCount > 0 && kanaCount == 0 && hangulCount == 0 && latinCount == 0)
            {
                return false;
            }
        }
        else if (target.Code == "en")
        {
            // Already purely Latin/English with no CJK/Kana/Hangul.
            if (latinCount == letterCount)
            {
                return false;
            }
        }

        return true;
    }
}
