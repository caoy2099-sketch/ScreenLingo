namespace ScreenLingo.Core.Translation;

public static class TextChunker
{
    public const int MaxTextLength = 60_000;

    public static IReadOnlyList<string> Split(string text, int maxChunkLength)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (maxChunkLength < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(maxChunkLength), "分块长度必须是正整数。");
        }

        if (text.Length == 0)
        {
            return [];
        }

        var chunks = new List<string>();
        int start = 0;

        while (start < text.Length)
        {
            int end = Math.Min(start + maxChunkLength, text.Length);

            // Avoid splitting a UTF-16 surrogate pair.
            if (end < text.Length && end > start && char.IsHighSurrogate(text[end - 1]) && char.IsLowSurrogate(text[end]))
            {
                end -= 1;
            }

            if (end < text.Length)
            {
                int earliestBreak = start + (int)(maxChunkLength * 0.45);
                int candidate = FindBreakPoint(text, start, end, earliestBreak);
                if (candidate > start)
                {
                    end = candidate;
                }
            }

            if (end <= start)
            {
                end = Math.Min(start + maxChunkLength, text.Length);
            }

            chunks.Add(text[start..end]);
            start = end;
        }

        return chunks;
    }

    private static int FindBreakPoint(string text, int start, int end, int earliestBreak)
    {
        // Prefer newline, then sentence punctuation, then whitespace.
        int newline = text.LastIndexOf('\n', end - 1, end - start);
        if (newline >= earliestBreak)
        {
            return newline + 1;
        }

        for (int i = end - 1; i >= earliestBreak; i--)
        {
            if (text[i] is '.' or '!' or '?' or ';' or '。' or '！' or '？' or '；')
            {
                return i + 1;
            }
        }

        for (int i = end - 1; i >= earliestBreak; i--)
        {
            if (char.IsWhiteSpace(text[i]))
            {
                return i + 1;
            }
        }

        return -1;
    }
}
